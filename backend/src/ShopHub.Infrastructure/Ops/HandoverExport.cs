using System.IO.Compression;
using System.Text;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Ops;

public record HandoverFileDto(string Name, long SizeBytes, DateTimeOffset CreatedAt, bool Ready);

/// <summary>
/// Spec 11 xuất dữ liệu bàn giao (HSMT 3.1, end of contract): one ZIP holding every business table as CSV (UTF-8, header
/// row), SCHEMA.md describing each table's columns and row count, and the restorable database dump (pg_dump custom
/// format → pg_restore). Credentials never leave in the CSV files: password / secret / token / OTP / hash columns and
/// the session, OTP and outbox tables are left out (they stay in the dump, which only the owner restores).
/// </summary>
public sealed class HandoverExportService(ShopHubDbContext db, IDatabaseDumper dumper, ShopHubSettings settings, IClock clock, ILogger<HandoverExportService> logger)
{
    public const string Prefix = "chotet-handover-";

    // Not business data, or secrets: never in the CSV files
    private static readonly string[] SkippedSchemas = ["pg_catalog", "information_schema", "hangfire", "public"];
    private static readonly string[] SkippedTableParts = ["refresh_token", "otp", "outbox", "__ef", "data_protection", "login_attempt", "session"];
    private static readonly string[] SkippedColumnParts = ["password", "secret", "token", "otp", "_hash", "cipher_key", "api_key"];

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

    public async Task<string> RunAsync(CancellationToken ct)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var name = $"{Prefix}{VietnamTime.ToLocal(clock.UtcNow):yyyyMMdd-HHmmss}.zip";
        var path = Path.Combine(Directory, name);
        var dump = Path.Combine(Directory, $"{name}.dump.tmp");
        try
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(ct);
            await using (var file = File.Create(path + ".partial"))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                var schema = new StringBuilder($"# Mô tả dữ liệu bàn giao — Chợ Tết Công đoàn 2027\n\nXuất lúc {VietnamTime.ToLocal(clock.UtcNow):dd/MM/yyyy HH:mm:ss} (giờ Việt Nam).\n\n");
                schema.Append("- `data/<schema>.<bảng>.csv`: dữ liệu từng bảng, UTF-8 có BOM, dòng đầu là tên cột, dấu phẩy phân cách.\n");
                schema.Append("- `database.dump`: bản sao lưu đầy đủ (PostgreSQL custom format), khôi phục bằng `pg_restore -d <db> database.dump`.\n");
                schema.Append("- Cột mật khẩu / khoá bí mật / mã OTP / token và bảng phiên đăng nhập không có trong CSV. Số CCCD lưu dạng mã hoá (AES-256) như trong CSDL.\n\n");
                // TODO-CONFIRM: TLĐ có cần CCCD giải mã trong gói bàn giao không (Q32)

                foreach (var (tableSchema, table) in await TablesAsync(connection, ct))
                {
                    var columns = await ColumnsAsync(connection, tableSchema, table, ct);
                    var kept = columns.Where(c => !SkippedColumnParts.Any(p => c.Name.Contains(p, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (kept.Count == 0) continue;
                    long rows;
                    await using (var count = new NpgsqlCommand($"SELECT COUNT(*) FROM \"{tableSchema}\".\"{table}\"", connection))
                        rows = (long)(await count.ExecuteScalarAsync(ct))!;
                    schema.Append($"## {tableSchema}.{table} ({rows:N0} dòng)\n\n| Cột | Kiểu | Bắt buộc |\n|---|---|---|\n");
                    foreach (var c in kept) schema.Append($"| {c.Name} | {c.Type} | {(c.Nullable ? "" : "có")} |\n");
                    schema.Append('\n');

                    var entry = zip.CreateEntry($"data/{tableSchema}.{table}.csv", CompressionLevel.Optimal);
                    await using var output = entry.Open();
                    await output.WriteAsync(Encoding.UTF8.GetPreamble(), ct);
                    await using var writer = new StreamWriter(output, new UTF8Encoding(false));
                    var select = string.Join(", ", kept.Select(c => $"\"{c.Name}\""));
                    using var reader = await connection.BeginTextExportAsync($"COPY (SELECT {select} FROM \"{tableSchema}\".\"{table}\") TO STDOUT WITH (FORMAT csv, HEADER true)", ct);
                    var buffer = new char[64 * 1024];
                    int read;
                    while ((read = await reader.ReadAsync(buffer, ct)) > 0) await writer.WriteAsync(buffer.AsMemory(0, read), ct);
                }

                var doc = zip.CreateEntry("SCHEMA.md");
                await using (var docStream = doc.Open())
                await using (var docWriter = new StreamWriter(docStream, new UTF8Encoding(false)))
                    await docWriter.WriteAsync(schema.ToString());

                await dumper.DumpAsync(dump, ct);
                await dumper.VerifyAsync(dump, ct);
                zip.CreateEntryFromFile(dump, "database.dump", CompressionLevel.Fastest);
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

/// <summary>Hangfire entry: one export at a time; a failure is logged, the partial file removed.</summary>
public sealed class HandoverExportJob(HandoverExportService service)
{
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 7200)]
    public Task RunAsync() => service.RunAsync(CancellationToken.None);
}
