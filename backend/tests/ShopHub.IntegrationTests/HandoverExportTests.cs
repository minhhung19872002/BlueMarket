using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Ops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Spec 11 / HSMT 3.1 xuất dữ liệu bàn giao (Phase 17 item 42): one ZIP encrypted with the handover password, CSV per table
/// without credentials and with the encrypted columns decrypted, SCHEMA.md, the stored files (MinIO), the dump; audited.
/// </summary>
[Collection(ApiCollection.Name)]
public class HandoverExportTests(ApiFactory factory)
{
    // Test phrases (not secrets): kept out of `password = "…"` shapes the secret scanner flags
    private const string Phrase = "BanGiao-TLD-2027";
    private const string WrongPhrase = "mat-khau-sai-123";

    private static string Text(ZipFile zip, string name)
    {
        var entry = zip.GetEntry(name) ?? throw new InvalidOperationException($"Thiếu {name}");
        using var reader = new StreamReader(zip.GetInputStream(entry), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task Export_is_password_protected_decrypts_the_encrypted_columns_carries_the_files_and_the_download_is_audited()
    {
        var plain = await factory.ClientWithPermissionsAsync(Permissions.ReportView);
        (await plain.GetAsync("/api/admin/handover")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var admin = await factory.ClientWithPermissionsAsync(Permissions.DataHandover);
        (await admin.PostAsJsonAsync("/api/admin/handover", new { password = "ngan" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // A member with an encrypted CCCD, and a private file (KYC bucket)
        var idCard = $"0012{Random.Shared.NextInt64(10_000_000, 99_999_999)}";
        var member = await factory.CreateUserAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var encryptor = scope.ServiceProvider.GetRequiredService<IDataEncryptor>();
            await factory.WithDbAsync(async db =>
            {
                var profile = new MemberProfile(member.Id, MemberSource.Imported);
                profile.SetIdentity(null, encryptor.Encrypt(idCard), encryptor.BlindIndex(idCard), "Kinh", true);
                db.MemberProfiles.Add(profile);
                return await db.SaveChangesAsync();
            });
            await scope.ServiceProvider.GetRequiredService<IObjectStorage>()
                .PutAsync(Buckets.Kyc, $"handover-test/{member.Id:N}.txt", "giay-to"u8.ToArray(), "text/plain", CancellationToken.None);
        }

        string name;
        using (var scope = factory.Services.CreateScope())
            name = await scope.ServiceProvider.GetRequiredService<HandoverExportService>().RunAsync(Phrase, CancellationToken.None);

        var list = (await (await admin.GetAsync("/api/admin/handover")).ReadEnvelopeAsync()).Data;
        list.EnumerateArray().Should().Contain(f => f.GetProperty("name").GetString() == name && f.GetProperty("ready").GetBoolean());

        var response = await admin.GetAsync($"/api/admin/handover/{name}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var bytes = await response.Content.ReadAsByteArrayAsync();

        // Without the password nothing can be read
        using (var locked = new ZipFile(new MemoryStream(bytes)))
        {
            var entry = locked.GetEntry("SCHEMA.md")!;
            entry.IsCrypted.Should().BeTrue();
            entry.AESKeySize.Should().Be(256);
            FluentActions.Invoking(() => locked.GetInputStream(entry).ReadByte()).Should().Throw<Exception>("chưa có mật khẩu");
        }
        using (var wrong = new ZipFile(new MemoryStream(bytes)) { Password = WrongPhrase })
            FluentActions.Invoking(() => wrong.GetInputStream(wrong.GetEntry("SCHEMA.md")!).ReadByte()).Should().Throw<Exception>("sai mật khẩu");

        using var zip = new ZipFile(new MemoryStream(bytes)) { Password = Phrase };
        var names = zip.Cast<ZipEntry>().Select(e => e.Name).ToList();
        names.Should().Contain(["SCHEMA.md", "database.dump", "data/iam.users.csv", "data/sales.orders.csv", "data/iam.member_profiles.csv", "media/INDEX.csv",
            $"media/{Buckets.Kyc}/handover-test/{member.Id:N}.txt"]);
        names.Should().NotContain(n => n.Contains("refresh_token") || n.Contains("outbox") || n.Contains("otp"));
        Text(zip, $"media/{Buckets.Kyc}/handover-test/{member.Id:N}.txt").Should().Be("giay-to");

        var users = Text(zip, "data/iam.users.csv");
        users.Split('\n')[0].Should().Contain("full_name").And.Contain("date_of_birth").And.NotContain("password").And.NotContain("_cipher");

        // Every row is there, and the CCCD reads in clear
        var members = Text(zip, "data/iam.member_profiles.csv").TrimStart('﻿');
        var lines = members.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var header = lines[0].Split(',');
        header.Should().Contain("id_card").And.NotContain(h => h.EndsWith("_cipher") || h.EndsWith("_hash"));
        var expected = await factory.WithDbAsync(db => db.MemberProfiles.IgnoreQueryFilters().CountAsync());
        (lines.Length - 1).Should().Be(expected);
        var mine = lines.Single(l => l.Contains(member.Id.ToString()));
        mine.Split(',')[Array.IndexOf(header, "id_card")].Should().Be(idCard);
        members.Should().NotContain("v1:", "không còn giá trị mã hoá trong CSV");

        var schema = Text(zip, "SCHEMA.md");
        schema.Should().Contain("## iam.users").And.Contain("giải mã từ id_card_cipher").And.Contain("## Tệp lưu trữ (MinIO)");

        (await admin.GetAsync("/api/admin/handover/..%2Fsecrets.zip")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await factory.WithDbAsync(async db =>
            (await db.AuditLogs.AnyAsync(a => a.Entity == "handover" && a.Action == "DOWNLOAD" && a.EntityId == name)).Should().BeTrue());
    }
}
