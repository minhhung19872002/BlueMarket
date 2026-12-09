using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using ShopHub.Application.Abstractions;

namespace ShopHub.Infrastructure.Persistence;

/// <summary>
/// NĐ 13/2023 (Phase 15 A3): a person's birth date is sensitive personal data, so <c>iam.users.date_of_birth_cipher</c>
/// holds it encrypted (AES-256-GCM, same data key as the CCCD) — "yyyy-MM-dd" inside. EF reads and writes it through
/// <see cref="Converter"/>, so the domain still sees a <see cref="DateOnly"/>; the bulk member import encrypts with
/// <see cref="Protect"/>. Nothing queries by birth date, so nothing needs the plain value in SQL.
/// </summary>
public static class BirthDateCipher
{
    private const string Format = "yyyy-MM-dd";

    public static string Protect(IDataEncryptor encryptor, DateOnly date) => encryptor.Encrypt(date.ToString(Format, CultureInfo.InvariantCulture));

    public static DateOnly Unprotect(IDataEncryptor encryptor, string cipher) =>
        DateOnly.ParseExact(encryptor.Decrypt(cipher), Format, CultureInfo.InvariantCulture);

    /// <summary>
    /// The model is built once per process; the encryptor comes from the application's services. Design-time tools
    /// (migrations) have none and never convert a value, so a missing encryptor only fails if a value is really read or written.
    /// </summary>
    public static ValueConverter<DateOnly?, string?> Converter(IDataEncryptor? encryptor)
    {
        var holder = new Holder(encryptor);
        return new ValueConverter<DateOnly?, string?>(
            d => d == null ? null : Protect(holder.Required, d.Value),
            c => c == null ? null : Unprotect(holder.Required, c));
    }

    private sealed class Holder(IDataEncryptor? encryptor)
    {
        public IDataEncryptor Required => encryptor ?? throw new InvalidOperationException("No IDataEncryptor registered: cannot read or write an encrypted birth date.");
    }
}

/// <summary>
/// One-off move of the birth dates written before encryption (plain <c>date_of_birth</c>) into the encrypted column, in
/// batches, at start-up (under the start-up lock). Idempotent: rows already moved have no plain value left. The plain
/// column itself is dropped by a later migration once every environment has run this (Q46).
/// </summary>
// TODO-CONFIRM: Q46 — when may the plain iam.users.date_of_birth column (and this backfill) be dropped?
public sealed class BirthDateBackfill(ShopHubDbContext db, IDataEncryptor encryptor, ILogger<BirthDateBackfill> logger)
{
    private const int Batch = 5_000;

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(ct);
        var moved = 0;
        try
        {
            while (true)
            {
                var ids = new List<Guid>();
                var ciphers = new List<string>();
                await using (var read = new NpgsqlCommand(
                                 $"SELECT id, date_of_birth FROM iam.users WHERE date_of_birth IS NOT NULL LIMIT {Batch}", connection))
                await using (var reader = await read.ExecuteReaderAsync(ct))
                {
                    while (await reader.ReadAsync(ct))
                    {
                        ids.Add(reader.GetGuid(0));
                        ciphers.Add(BirthDateCipher.Protect(encryptor, reader.GetFieldValue<DateOnly>(1)));
                    }
                }
                if (ids.Count == 0) break;
                await using (var write = new NpgsqlCommand("""
                                 UPDATE iam.users u SET date_of_birth_cipher = v.c, date_of_birth = NULL
                                 FROM unnest(@ids, @ciphers) AS v(id, c) WHERE u.id = v.id
                                 """, connection))
                {
                    write.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() });
                    write.Parameters.Add(new NpgsqlParameter("ciphers", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = ciphers.ToArray() });
                    await write.ExecuteNonQueryAsync(ct);
                }
                moved += ids.Count;
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        if (moved > 0) logger.LogInformation("Encrypted {Count} birth date(s) written before NĐ 13 column encryption", moved);
        return moved;
    }
}
