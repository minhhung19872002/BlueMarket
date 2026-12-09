using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Members;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Members;

/// <summary>
/// SPEC 8 import: rows are checked in memory (formats, union, divisions, duplicates in the file), then each batch of
/// 5.000 goes in with binary COPY into a session temp table where duplicates against the database are marked in one
/// statement each, and the rest is merged into iam.users + iam.member_profiles with INSERT … SELECT. Progress is written
/// after every batch so the admin page shows it live.
/// </summary>
public sealed class MemberImporter(ShopHubDbContext db, MemberImportReader reader, IOutbox outbox, ISystemParameters parameters, IClock clock, IDataEncryptor encryptor,
    ILogger<MemberImporter> logger) : IMemberImporter
{
    public const int Batch = 5_000;
    private const string Stage = "member_import_stage";

    public async Task RunAsync(Guid jobId, CancellationToken ct)
    {
        var job = await db.ImportJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null || !job.Start(clock.UtcNow)) return;
        await db.SaveChangesAsync(ct);
        var started = DateTime.UtcNow;
        try
        {
            await ImportAsync(job, ct);
            logger.LogInformation("Member import {JobId}: {Ok}/{Total} rows in {Seconds:0.0}s", jobId, job.Succeeded, job.Total, (DateTime.UtcNow - started).TotalSeconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Member import {JobId} failed", jobId);
            db.ChangeTracker.Clear();
            job = await db.ImportJobs.FirstAsync(j => j.Id == jobId, CancellationToken.None);
            job.Fail(ex is BusinessRuleException ? ex.Message : "Lỗi hệ thống khi import, vui lòng thử lại hoặc liên hệ quản trị.", clock.UtcNow);
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private async Task ImportAsync(ImportJob job, CancellationToken ct)
    {
        var rows = reader.Rows(job.Input!, job.FileName);
        if (rows.Count == 0) throw new BusinessRuleException("Tệp không có dòng dữ liệu nào.");
        if (rows.Count > MemberImportColumns.MaxRows) throw new BusinessRuleException($"Tối đa {MemberImportColumns.MaxRows:N0} dòng mỗi lần.");
        var texts = rows.ToDictionary(r => r.Row, MemberImportReader.RowText);

        var unions = await db.UnionOrganizations.AsNoTracking().Where(u => u.IsActive)
            .Select(u => new { u.Code, u.Id, u.ProvinceCode }).ToListAsync(ct);
        var divisions = await db.AdminDivisions.AsNoTracking().Where(d => d.IsActive && d.Level != AdminDivisionLevel.District)
            .Select(d => new { d.Code, d.Level, d.ParentCode }).ToListAsync(ct);
        var lookups = new MemberImportReader.Lookups(
            unions.ToDictionary(u => u.Code.ToUpperInvariant(), u => (u.Id, u.ProvinceCode)),
            divisions.Where(d => d.Level == AdminDivisionLevel.Province).Select(d => d.Code).ToHashSet(),
            divisions.Where(d => d.Level == AdminDivisionLevel.Ward).ToDictionary(d => d.Code, d => d.ParentCode));
        var (valid, errors) = reader.Validate(rows, lookups);

        int processed = errors.Count, succeeded = 0, failed = errors.Count;
        await ProgressAsync(job.Id, rows.Count, processed, succeeded, failed, ct);

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await WriteErrorsAsync(connection, job.Id, errors, ct);
            await ExecAsync(connection, $"""
                CREATE TEMP TABLE IF NOT EXISTS {Stage} (
                  row_no int, user_id uuid, profile_id uuid, full_name text, phone text, email text, gender text, dob_cipher text, union_id uuid,
                  province text, ward text, member_code text, ethnicity text, id_cipher text, id_hash text, error text)
                """, ct);
            var platform = job.SendInvites ? await parameters.GetStringAsync(ParameterKeys.SitePlatformName, ct) : "";
            var site = job.SendInvites ? (await parameters.GetStringAsync(ParameterKeys.SitePublicUrl, ct)).TrimEnd('/') : "";

            foreach (var chunk in valid.Chunk(Batch))
            {
                var now = clock.UtcNow;
                List<(int Row, string Error)> rejected;
                List<string> createdPhones;
                await using (var tx = await connection.BeginTransactionAsync(ct))
                {
                    await ExecAsync(connection, $"TRUNCATE {Stage}", ct, tx);
                    await using (var copy = await connection.BeginBinaryImportAsync(
                                     $"COPY {Stage} (row_no, user_id, profile_id, full_name, phone, email, gender, dob_cipher, union_id, province, ward, member_code, ethnicity, id_cipher, id_hash) FROM STDIN (FORMAT BINARY)", ct))
                    {
                        foreach (var r in chunk)
                        {
                            await copy.StartRowAsync(ct);
                            await copy.WriteAsync(r.Row, NpgsqlDbType.Integer, ct);
                            await copy.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid, ct);
                            await copy.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid, ct);
                            await copy.WriteAsync(r.FullName, NpgsqlDbType.Text, ct);
                            await copy.WriteAsync(r.Phone, NpgsqlDbType.Text, ct);
                            await WriteNullable(copy, r.Email, ct);
                            await WriteNullable(copy, r.Gender?.ToString(), ct);
                            // NĐ 13/2023: the birth date reaches the database encrypted only (BirthDateCipher)
                            await WriteNullable(copy, r.DateOfBirth is { } dob ? BirthDateCipher.Protect(encryptor, dob) : null, ct);
                            await copy.WriteAsync(r.UnionId, NpgsqlDbType.Uuid, ct);
                            await WriteNullable(copy, r.ProvinceCode, ct);
                            await WriteNullable(copy, r.WardCode, ct);
                            await WriteNullable(copy, r.MemberCode, ct);
                            await WriteNullable(copy, r.Ethnicity, ct);
                            await WriteNullable(copy, r.IdCardCipher, ct);
                            await WriteNullable(copy, r.IdCardHash, ct);
                        }
                        await copy.CompleteAsync(ct);
                    }

                    // Duplicates against the accounts already in the database (indexes on phone, email, CCCD hash, member code)
                    await ExecAsync(connection, $"""
                        UPDATE {Stage} s SET error = 'Số điện thoại đã có tài khoản'
                          WHERE EXISTS (SELECT 1 FROM iam.users u WHERE u.phone = s.phone AND u.deleted_at IS NULL);
                        UPDATE {Stage} s SET error = concat_ws('; ', error, 'Email đã có tài khoản')
                          WHERE s.email IS NOT NULL AND EXISTS (SELECT 1 FROM iam.users u WHERE u.email = s.email AND u.deleted_at IS NULL);
                        UPDATE {Stage} s SET error = concat_ws('; ', error, 'CCCD đã có tài khoản')
                          WHERE s.id_hash IS NOT NULL AND EXISTS (SELECT 1 FROM iam.member_profiles m WHERE m.id_card_hash = s.id_hash AND m.deleted_at IS NULL);
                        UPDATE {Stage} s SET error = concat_ws('; ', error, 'Mã đoàn viên đã có')
                          WHERE s.member_code IS NOT NULL AND EXISTS (SELECT 1 FROM iam.member_profiles m WHERE m.member_code = s.member_code AND m.deleted_at IS NULL);
                        """, ct, tx);

                    // Merge; a row taken meanwhile by a sign-up (unique index) is skipped, not fatal
                    await using (var merge = new NpgsqlCommand($"""
                        WITH ins AS (
                          INSERT INTO iam.users (id, full_name, phone, email, gender, date_of_birth_cipher, status, password_hash, failed_login_count,
                                                 must_change_password, totp_last_step, created_at, created_by)
                          SELECT user_id, full_name, phone, email, gender, dob_cipher, 'PendingActivation', '', 0, false, 0, @now, @by
                          FROM {Stage} WHERE error IS NULL
                          ON CONFLICT DO NOTHING
                          RETURNING id)
                        INSERT INTO iam.member_profiles (id, user_id, member_code, union_organization_id, province_code, ward_code, id_card_cipher,
                                                         id_card_hash, ethnicity, is_eligible, is_union_officer, source, verification, created_at, created_by)
                        SELECT s.profile_id, s.user_id, s.member_code, s.union_id, s.province, s.ward, s.id_cipher, s.id_hash, s.ethnicity, true, false,
                               'Imported', 'Unverified', @now, @by
                        FROM {Stage} s JOIN ins ON ins.id = s.user_id;
                        UPDATE {Stage} s SET error = 'Trùng với tài khoản vừa được tạo'
                          WHERE s.error IS NULL AND NOT EXISTS (SELECT 1 FROM iam.users u WHERE u.id = s.user_id);
                        """, connection, tx))
                    {
                        merge.Parameters.AddWithValue("now", now);
                        merge.Parameters.AddWithValue("by", job.CreatedBy is { } by ? by : DBNull.Value);
                        await merge.ExecuteNonQueryAsync(ct);
                    }

                    rejected = [];
                    createdPhones = [];
                    await using (var read = new NpgsqlCommand($"SELECT row_no, error, phone FROM {Stage}", connection, tx))
                    await using (var result = await read.ExecuteReaderAsync(ct))
                        while (await result.ReadAsync(ct))
                        {
                            if (result.IsDBNull(1)) createdPhones.Add(result.GetString(2));
                            else rejected.Add((result.GetInt32(0), result.GetString(1)));
                        }
                    await WriteErrorsAsync(connection, job.Id, rejected.Select(e => new MemberImportRowError(e.Row, e.Error, texts[e.Row])).ToList(), ct);
                    await tx.CommitAsync(ct);
                }

                if (job.SendInvites && createdPhones.Count > 0)
                {
                    // SMS mời kích hoạt, through the outbox (quota and delivery report like every SMS)
                    foreach (var phone in createdPhones)
                        outbox.Enqueue(OutboxTypes.NotifySms, new SmsPayload(phone,
                            $"{platform}: tai khoan doan vien cua ban da duoc tao. Kich hoat tai {site}/kich-hoat", Domain.SystemConfig.SmsPurposes.Notification));
                    await db.SaveChangesAsync(ct);
                    db.ChangeTracker.Clear();
                }

                processed += chunk.Length;
                succeeded += createdPhones.Count;
                failed += rejected.Count;
                await ProgressAsync(job.Id, rows.Count, processed, succeeded, failed, ct);
            }
            await ExecAsync(connection, $"DROP TABLE IF EXISTS {Stage}", ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        db.ChangeTracker.Clear();
        var done = await db.ImportJobs.FirstAsync(j => j.Id == job.Id, ct);
        done.Progress(rows.Count, rows.Count, succeeded, failed);
        done.Complete(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        job.Progress(rows.Count, rows.Count, succeeded, failed);
    }

    private Task ProgressAsync(Guid jobId, int total, int processed, int succeeded, int failed, CancellationToken ct) =>
        db.ImportJobs.Where(j => j.Id == jobId).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Total, total).SetProperty(j => j.Processed, processed)
            .SetProperty(j => j.Succeeded, succeeded).SetProperty(j => j.Failed, failed), ct);

    private static async Task WriteErrorsAsync(NpgsqlConnection connection, Guid jobId, IReadOnlyList<MemberImportRowError> errors, CancellationToken ct)
    {
        if (errors.Count == 0) return;
        await using var copy = await connection.BeginBinaryImportAsync(
            "COPY iam.import_job_errors (id, job_id, row_number, message, row_text) FROM STDIN (FORMAT BINARY)", ct);
        foreach (var e in errors)
        {
            await copy.StartRowAsync(ct);
            await copy.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid, ct);
            await copy.WriteAsync(jobId, NpgsqlDbType.Uuid, ct);
            await copy.WriteAsync(e.Row, NpgsqlDbType.Integer, ct);
            await copy.WriteAsync(e.Message.Length > 500 ? e.Message[..500] : e.Message, NpgsqlDbType.Text, ct);
            await copy.WriteAsync(e.RowText.Length > 1000 ? e.RowText[..1000] : e.RowText, NpgsqlDbType.Text, ct);
        }
        await copy.CompleteAsync(ct);
    }

    private static async Task WriteNullable(NpgsqlBinaryImporter copy, string? value, CancellationToken ct)
    {
        if (value is null) await copy.WriteNullAsync(ct);
        else await copy.WriteAsync(value, NpgsqlDbType.Text, ct);
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql, CancellationToken ct, NpgsqlTransaction? tx = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        await command.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>Hangfire entry of an import job.</summary>
public sealed class MemberImportJob(IMemberImporter importer)
{
    // The job records its own failure: Hangfire must not run it again
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 3600)]
    public Task RunAsync(Guid jobId) => importer.RunAsync(jobId, CancellationToken.None);
}

public sealed class HangfireImportJobQueue(IBackgroundJobClient jobs) : IImportJobQueue
{
    public void Enqueue(Guid jobId) => jobs.Enqueue<MemberImportJob>(j => j.RunAsync(jobId));
}
