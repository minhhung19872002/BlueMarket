using System.Text;
using Hangfire;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Media;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Ops;

public record HandoverFileDto(string Name, long SizeBytes, DateTimeOffset CreatedAt, bool Ready);

/// <summary>
/// Spec 11 xuất dữ liệu bàn giao (HSMT 3.1, end of contract; Phase 17 item 42): one ZIP, every entry encrypted AES-256 with
/// the handover password the administrator types (opens in 7-Zip / WinRAR), holding every business table as CSV (UTF-8,
/// header row) with the encrypted columns decrypted (CCCD, ngày sinh, số tài khoản), SCHEMA.md describing each table's
/// columns and row count, every stored file (MinIO: images, KYC documents, chat photos, return evidence) under
/// media/&lt;bucket&gt;/, and the restorable database dump (pg_dump custom format → pg_restore). Credentials never leave in
/// the CSV files: password / secret / token / OTP / hash columns and the session, OTP and outbox tables are left out.
/// </summary>
public sealed class HandoverExportService(ShopHubDbContext db, IDatabaseDumper dumper, ShopHubSettings settings, IClock clock,
    IDataEncryptor encryptor, MinioObjectStorage storage, ILogger<HandoverExportService> logger)
{
    public const string Prefix = "chotet-handover-";
    public const int MinPasswordLength = 12;

    // Not business data, or secrets: never in the CSV files
    private static readonly string[] SkippedSchemas = ["pg_catalog", "information_schema", "hangfire", "public"];
    private static readonly string[] SkippedTableParts = ["refresh_token", "otp", "outbox", "__ef", "data_protection", "login_attempt", "session"];
    private static readonly string[] SkippedColumnParts = ["password", "secret", "token", "otp", "_hash", "cipher_key", "api_key"];
    // Columns the application encrypts (AES-256-GCM, IDataEncryptor): written decrypted, named without the suffix
    private static readonly string[] EncryptedSuffixes = ["_cipher", "_encrypted"];

    public string Directory => Path.Combine(settings.BackupDirectory, "handover");

    public IReadOnlyList<HandoverFileDto> Files() =>
        System.IO.Directory.Exists(Directory)
            ? new DirectoryInfo(Directory).GetFiles($"{Prefix}*").Where(f => f.Name.EndsWith(".zip") || f.Name.EndsWith(".zip.partial")).OrderByDescending(f => f.Name, StringComparer.Ordinal)
                .Select(f => new HandoverFileDto(f.Name.Replace(".partial", ""), f.Length, new DateTimeOffset(f.CreationTimeUtc, TimeSpan.Zero), !f.Name.EndsWith(".partial")))
                .ToList()
            : [];

    /// <summary>The full path of a finished export; null when the name is not one of them (no path tricks).</summary>
    public string? PathOf(string name) =>
        Files().Any(f => f.Ready && f.Name == name) ? Path.Combine(Directory, name) : null;

    private static string? EncryptedSuffix(string column) =>
        EncryptedSuffixes.FirstOrDefault(s => column.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    public async Task<string> RunAsync(string password, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            throw new Domain.Common.BusinessRuleException($"Mật khẩu bàn giao tối thiểu {MinPasswordLength} ký tự.");
        System.IO.Directory.CreateDirectory(Directory);
        var name = $"{Prefix}{VietnamTime.ToLocal(clock.UtcNow):yyyyMMdd-HHmmss}.zip";
        var path = Path.Combine(Directory, name);
        var dump = Path.Combine(Directory, $"{name}.dump.tmp");
        try
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(ct);
            await using (var file = File.Create(path + ".partial"))
            using (var zip = new ZipOutputStream(file) { Password = password, IsStreamOwner = false })
            {
                zip.SetLevel(6);
                var schema = new StringBuilder($"# Mô tả dữ liệu bàn giao — Chợ Tết Công đoàn 2027\n\nXuất lúc {VietnamTime.ToLocal(clock.UtcNow):dd/MM/yyyy HH:mm:ss} (giờ Việt Nam).\n\n");
                schema.Append("- Mọi tệp trong gói được mã hoá AES-256 bằng **mật khẩu bàn giao** (mở bằng 7-Zip / WinRAR; mật khẩu giao theo biên bản, không gửi kèm gói).\n");
                schema.Append("- `data/<schema>.<bảng>.csv`: dữ liệu từng bảng, UTF-8 có BOM, dòng đầu là tên cột, dấu phẩy phân cách.\n");
                schema.Append("- Cột mã hoá trong CSDL (CCCD, ngày sinh, số tài khoản ngân hàng) đã được **giải mã** trong CSV; tên cột bỏ hậu tố `_cipher` / `_encrypted`.\n");
                schema.Append("- `media/<bucket>/…`: mọi tệp lưu trên MinIO (ảnh sản phẩm, đánh giá, banner, hồ sơ pháp lý / định danh, ảnh chat, bằng chứng trả hàng); danh sách ở `media/INDEX.csv`.\n");
                schema.Append("- `database.dump`: bản sao lưu đầy đủ (PostgreSQL custom format), khôi phục bằng `pg_restore -d <db> database.dump`; các cột mã hoá trong bản này vẫn ở dạng mã (cần khoá `SH_DATA_KEY` để ứng dụng đọc).\n");
                schema.Append("- Cột mật khẩu / khoá bí mật / mã OTP / token / bản băm và bảng phiên đăng nhập không có trong CSV.\n\n");

                foreach (var (tableSchema, table) in await TablesAsync(connection, ct))
                {
                    var columns = await ColumnsAsync(connection, tableSchema, table, ct);
                    var kept = columns.Where(c => !SkippedColumnParts.Any(p => c.Name.Contains(p, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (kept.Count == 0) continue;
                    long rows;
                    await using (var count = new NpgsqlCommand($"SELECT COUNT(*) FROM \"{tableSchema}\".\"{table}\"", connection))
                        rows = (long)(await count.ExecuteScalarAsync(ct))!;
                    schema.Append($"## {tableSchema}.{table} ({rows:N0} dòng)\n\n| Cột | Kiểu | Bắt buộc |\n|---|---|---|\n");
                    foreach (var c in kept)
                        schema.Append(EncryptedSuffix(c.Name) is { } suffix
                            ? $"| {c.Name[..^suffix.Length]} | text (giải mã từ {c.Name}) | {(c.Nullable ? "" : "có")} |\n"
                            : $"| {c.Name} | {c.Type} | {(c.Nullable ? "" : "có")} |\n");
                    schema.Append('\n');

                    zip.PutNextEntry(Entry($"data/{tableSchema}.{table}.csv"));
                    if (kept.Any(c => EncryptedSuffix(c.Name) is not null)) await WriteDecryptedAsync(connection, zip, tableSchema, table, kept, ct);
                    else await WriteCopyAsync(connection, zip, tableSchema, table, kept, ct);
                    zip.CloseEntry();
                }

                var media = await WriteMediaAsync(zip, ct);
                schema.Append($"## Tệp lưu trữ (MinIO)\n\n{media.Files:N0} tệp, {media.Bytes / 1024d / 1024d:N1} MB.\n");

                zip.PutNextEntry(Entry("SCHEMA.md"));
                var doc = Encoding.UTF8.GetBytes(schema.ToString());
                await zip.WriteAsync(doc, ct);
                zip.CloseEntry();

                await dumper.DumpAsync(dump, ct);
                await dumper.VerifyAsync(dump, ct);
                zip.PutNextEntry(Entry("database.dump"));
                await using (var dumpFile = File.OpenRead(dump)) await dumpFile.CopyToAsync(zip, ct);
                zip.CloseEntry();
                zip.Finish();
            }
            File.Move(path + ".partial", path, overwrite: true);
            logger.LogInformation("Handover export {File} written ({Bytes} bytes)", name, new FileInfo(path).Length);
            return name;
        }
        catch
        {
            if (File.Exists(path + ".partial")) File.Delete(path + ".partial");
            throw;
        }
        finally
        {
            if (File.Exists(dump)) File.Delete(dump);
        }
    }

    private ZipEntry Entry(string name) => new(name) { AESKeySize = 256, DateTime = VietnamTime.ToLocal(clock.UtcNow).DateTime };

    private static async Task WriteCopyAsync(NpgsqlConnection connection, Stream zip, string tableSchema, string table, List<Column> kept, CancellationToken ct)
    {
        await zip.WriteAsync(Encoding.UTF8.GetPreamble(), ct);
        await using var writer = new StreamWriter(zip, new UTF8Encoding(false), 64 * 1024, leaveOpen: true);
        var select = string.Join(", ", kept.Select(c => $"\"{c.Name}\""));
        using var reader = await connection.BeginTextExportAsync($"COPY (SELECT {select} FROM \"{tableSchema}\".\"{table}\") TO STDOUT WITH (FORMAT csv, HEADER true)", ct);
        var buffer = new char[64 * 1024];
        int read;
        while ((read = await reader.ReadAsync(buffer, ct)) > 0) await writer.WriteAsync(buffer.AsMemory(0, read), ct);
    }

    /// <summary>Same CSV as COPY writes, the encrypted columns decrypted on the way (a value that cannot be decrypted is left empty and counted).</summary>
    private async Task WriteDecryptedAsync(NpgsqlConnection connection, Stream zip, string tableSchema, string table, List<Column> kept, CancellationToken ct)
    {
        await zip.WriteAsync(Encoding.UTF8.GetPreamble(), ct);
        await using var writer = new StreamWriter(zip, new UTF8Encoding(false), 64 * 1024, leaveOpen: true);
        var encrypted = kept.Select(c => EncryptedSuffix(c.Name) is not null).ToArray();
        await writer.WriteAsync(string.Join(',', kept.Select(c => Csv(EncryptedSuffix(c.Name) is { } s ? c.Name[..^s.Length] : c.Name))) + "\n");
        var select = string.Join(", ", kept.Select(c => $"\"{c.Name}\"::text"));
        await using var cmd = new NpgsqlCommand($"SELECT {select} FROM \"{tableSchema}\".\"{table}\"", connection) { CommandTimeout = 0 };
        await using var reader = await cmd.ExecuteReaderAsync(System.Data.CommandBehavior.SequentialAccess, ct);
        var failed = 0;
        var line = new StringBuilder();
        while (await reader.ReadAsync(ct))
        {
            line.Clear();
            for (var i = 0; i < kept.Count; i++)
            {
                if (i > 0) line.Append(',');
                if (await reader.IsDBNullAsync(i, ct)) continue;
                var value = reader.GetString(i);
                if (encrypted[i])
                {
                    try
                    {
                        value = encryptor.Decrypt(value);
                    }
                    catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException or ArgumentException)
                    {
                        failed++;
                        continue;
                    }
                }
                line.Append(Csv(value));
            }
            line.Append('\n');
            await writer.WriteAsync(line, ct);
        }
        if (failed > 0) logger.LogWarning("Handover export: {Count} values of {Schema}.{Table} could not be decrypted (left empty)", failed, tableSchema, table);
    }

    private static string Csv(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;

    /// <summary>Every stored object under media/&lt;bucket&gt;/&lt;key&gt;, and media/INDEX.csv listing them.</summary>
    private async Task<(int Files, long Bytes)> WriteMediaAsync(ZipOutputStream zip, CancellationToken ct)
    {
        var index = new StringBuilder("bucket,key,bytes\n");
        var files = 0;
        long bytes = 0;
        foreach (var bucket in MinioObjectStorage.Known)
        {
            await foreach (var (key, size) in storage.ListAsync(bucket, ct))
            {
                zip.PutNextEntry(Entry($"media/{bucket}/{key}"));
                await storage.ReadAsync(bucket, key, zip, ct);
                zip.CloseEntry();
                index.Append(Csv(bucket)).Append(',').Append(Csv(key)).Append(',').Append(size).Append('\n');
                files++;
                bytes += (long)size;
            }
        }
        zip.PutNextEntry(Entry("media/INDEX.csv"));
        await zip.WriteAsync(Encoding.UTF8.GetPreamble(), ct);
        await zip.WriteAsync(Encoding.UTF8.GetBytes(index.ToString()), ct);
        zip.CloseEntry();
        return (files, bytes);
    }

    private static async Task<List<(string Schema, string Table)>> TablesAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var list = new List<(string, string)>();
        await using var cmd = new NpgsqlCommand(
            "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type = 'BASE TABLE' ORDER BY table_schema, table_name", connection);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            string schema = reader.GetString(0), table = reader.GetString(1);
            if (SkippedSchemas.Contains(schema) || schema.StartsWith("pg_") || SkippedTableParts.Any(p => table.Contains(p, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add((schema, table));
        }
        return list;
    }

    private sealed record Column(string Name, string Type, bool Nullable);

    private static async Task<List<Column>> ColumnsAsync(NpgsqlConnection connection, string schema, string table, CancellationToken ct)
    {
        var list = new List<Column>();
        await using var cmd = new NpgsqlCommand(
            "SELECT column_name, data_type, is_nullable = 'YES' FROM information_schema.columns WHERE table_schema = @s AND table_name = @t ORDER BY ordinal_position", connection);
        cmd.Parameters.AddWithValue("s", schema);
        cmd.Parameters.AddWithValue("t", table);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) list.Add(new Column(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2)));
        return list;
    }
}

/// <summary>
/// Hangfire entry: one export at a time; a failure is logged, the partial file removed. The job's stored argument is the
/// handover password encrypted with the data key (IDataEncryptor) — never the password itself.
/// </summary>
public sealed class HandoverExportJob(HandoverExportService service, IDataEncryptor encryptor)
{
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 7200)]
    public Task RunAsync(string protectedPassword) => service.RunAsync(encryptor.Decrypt(protectedPassword), CancellationToken.None);
}
