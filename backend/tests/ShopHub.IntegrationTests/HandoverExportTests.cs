using System.IO.Compression;
using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Security;
using ShopHub.Infrastructure.Ops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Spec 11 xuất dữ liệu bàn giao: CSV per table without credentials, SCHEMA.md, the dump; audited download.</summary>
[Collection(ApiCollection.Name)]
public class HandoverExportTests(ApiFactory factory)
{
    [Fact]
    public async Task Export_holds_every_business_table_without_credentials_and_the_download_is_audited()
    {
        var plain = await factory.ClientWithPermissionsAsync(Permissions.ReportView);
        (await plain.GetAsync("/api/admin/handover")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        string name;
        using (var scope = factory.Services.CreateScope())
            name = await scope.ServiceProvider.GetRequiredService<HandoverExportService>().RunAsync(CancellationToken.None);

        var admin = await factory.ClientWithPermissionsAsync(Permissions.DataHandover);
        var list = (await (await admin.GetAsync("/api/admin/handover")).ReadEnvelopeAsync()).Data;
        list.EnumerateArray().Should().Contain(f => f.GetProperty("name").GetString() == name && f.GetProperty("ready").GetBoolean());

        var response = await admin.GetAsync($"/api/admin/handover/{name}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var zip = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        var names = zip.Entries.Select(e => e.FullName).ToList();
        names.Should().Contain(["SCHEMA.md", "database.dump", "data/iam.users.csv", "data/sales.orders.csv", "data/iam.member_profiles.csv"]);
        names.Should().NotContain(n => n.Contains("refresh_token") || n.Contains("outbox") || n.Contains("otp"));

        using var users = new StreamReader(zip.GetEntry("data/iam.users.csv")!.Open(), Encoding.UTF8);
        var header = await users.ReadLineAsync();
        header.Should().Contain("full_name").And.NotContain("password");
        using var schema = new StreamReader(zip.GetEntry("SCHEMA.md")!.Open());
        (await schema.ReadToEndAsync()).Should().Contain("## iam.users");

        (await admin.GetAsync("/api/admin/handover/..%2Fsecrets.zip")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await factory.WithDbAsync(async db =>
            (await db.AuditLogs.AnyAsync(a => a.Entity == "handover" && a.Action == "DOWNLOAD" && a.EntityId == name)).Should().BeTrue());
    }
}
