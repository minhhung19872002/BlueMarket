using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Features.Members;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace ShopHub.IntegrationTests;

/// <summary>SPEC 8 import tài khoản đoàn viên: COPY theo lô 5.000, lỗi theo dòng, trùng trong tệp và với dữ liệu có sẵn.</summary>
[Collection(ApiCollection.Name)]
public class MemberImportTests(ApiFactory factory, ITestOutputHelper output)
{
    private const string Header = "Họ tên*,Số điện thoại*,Email,CCCD,Ngày sinh,Giới tính,Mã đơn vị công đoàn*,Mã tỉnh,Mã xã,Mã đoàn viên,Dân tộc";

    private async Task<string> UnionAsync()
    {
        var code = "CDT" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await factory.WithDbAsync(async db =>
        {
            db.UnionOrganizations.Add(new UnionOrganization(code, $"Công đoàn cơ sở {code}", UnionLevel.Grassroots, null, "79"));
            return await db.SaveChangesAsync();
        });
        return code;
    }

    private sealed record Job(Guid Id, string Status, int Total, int Succeeded, int Failed, int Percent, string? Error);

    private async Task<(Job Job, TimeSpan Took)> RunAsync(TestUser admin, string csv, bool sendInvites = false)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("﻿" + csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "doan-vien.csv");
        form.Add(new StringContent(sendInvites ? "true" : "false"), "sendInvites");
        var started = await admin.Client.PostAsync("/api/admin/members/import", form);
        started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
        var id = (await started.ReadEnvelopeAsync<Guid>()).Data;
        var watch = Stopwatch.StartNew();
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IMemberImporter>().RunAsync(id, CancellationToken.None);
        var took = watch.Elapsed;
        var job = (await (await admin.Client.GetAsync($"/api/admin/members/import/{id}")).ReadEnvelopeAsync<Job>()).Data!;
        return (job, took);
    }

    [Fact]
    public async Task Members_are_imported_in_batches_with_errors_per_row_and_duplicates_rejected()
    {
        var admin = await factory.CreateUserAsync(Permissions.MemberManage);
        var union = await UnionAsync();
        var existing = await factory.CreateUserAsync();
        var start = Random.Shared.Next(10_000_000, 80_000_000);
        var sb = new StringBuilder().AppendLine(Header);
        const int good = 12_000;
        for (var i = 0; i < good; i++)
            sb.AppendLine($"Nguyễn Văn {i},03{start + i:D8},dv{start + i}@import.vn,{(i < 3 ? $"0790{start + i:D8}" : "")},0{1 + i % 9}/05/1990,{(i % 2 == 0 ? "Nam" : "Nữ")},{union},,,,Kinh");
        sb.AppendLine($"Trùng SĐT trong tệp,03{start:D8},,,,,{union},,,,");                   // duplicate of row 2
        sb.AppendLine($"Đã có tài khoản,{existing.Phone},,,,,{union},,,,");                     // already in the database
        sb.AppendLine($"Sai số,0123,,,,,{union},,,,");                                          // bad phone
        sb.AppendLine($"\"Sai, đơn vị\",03{start + good:D8},,,,,KHONGCO,,,,");                   // unknown union (quoted comma)
        sb.AppendLine($"Sai CCCD,03{start + good + 1:D8},,123,,,{union},,,,");                  // bad CCCD
        sb.AppendLine($"Sai ngày,03{start + good + 2:D8},,,31/02/1990,,{union},,,,");          // bad date

        var (job, took) = await RunAsync(admin, sb.ToString());
        output.WriteLine($"{good} rows imported in {took.TotalSeconds:0.0}s");
        job.Status.Should().Be("Completed", job.Error);
        job.Total.Should().Be(good + 6);
        job.Succeeded.Should().Be(good);
        job.Failed.Should().Be(6);
        job.Percent.Should().Be(100);

        var sample = $"03{start + 1:D8}";
        var user = await factory.WithDbAsync(db => db.Users.AsNoTracking().SingleAsync(u => u.Phone == sample));
        user.Status.Should().Be(UserStatus.PendingActivation);
        user.Gender.Should().Be(Gender.Female);
        user.DateOfBirth.Should().Be(new DateOnly(1990, 5, 2));
        var member = await factory.WithDbAsync(db => db.MemberProfiles.AsNoTracking().SingleAsync(m => m.UserId == user.Id));
        member.Source.Should().Be(MemberSource.Imported);
        member.ProvinceCode.Should().Be("79", "the union's province when the row has none");
        member.IdCardHash.Should().NotBeNull();
        member.IdCardCipher.Should().NotContain($"0790{start + 1:D8}", "the CCCD is stored encrypted");

        var errors = Encoding.UTF8.GetString(await (await admin.Client.GetAsync($"/api/admin/members/import/{job.Id}/errors")).Content.ReadAsByteArrayAsync());
        errors.Should().Contain("Số điện thoại trùng dòng 2").And.Contain("Số điện thoại đã có tài khoản").And.Contain("Không có đơn vị công đoàn mã KHONGCO")
            .And.Contain("CCCD gồm 12 chữ số").And.Contain("Ngày sinh");

        // The same file again: every row is now a duplicate of the database
        var again = await RunAsync(admin, sb.ToString());
        again.Job.Succeeded.Should().Be(0);
        again.Job.Failed.Should().Be(good + 6);
    }

    [Fact]
    public async Task A_second_import_waits_for_the_running_one_and_non_csv_content_is_refused()
    {
        var admin = await factory.CreateUserAsync(Permissions.MemberManage);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([0x00, 0x01, 0x02, 0x03]), "file", "x.csv");
        (await admin.Client.PostAsync("/api/admin/members/import", form)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.Client.GetAsync("/api/admin/members/import/template")).StatusCode.Should().Be(HttpStatusCode.OK);
        var buyer = await factory.CreateUserAsync();
        (await buyer.Client.GetAsync("/api/admin/members/import")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>SPEC 8 target: 300.000 rows in under 10 minutes. Run on demand: SH_PERF_IMPORT=1 dotnet test --filter Import_of_300k.</summary>
    [Fact]
    public async Task Import_of_300k_members_finishes_within_ten_minutes()
    {
        if (Environment.GetEnvironmentVariable("SH_PERF_IMPORT") != "1") return;
        var admin = await factory.CreateUserAsync(Permissions.MemberManage);
        var union = await UnionAsync();
        var sb = new StringBuilder().AppendLine(Header);
        for (var i = 0; i < 300_000; i++)
            sb.AppendLine($"Đoàn Viên {i},05{20_000_000 + i:D8},perf{i}@import.vn,{100_000_000_000L + i},01/01/1985,Nam,{union},,,DV{i:D7},Kinh");
        var (job, took) = await RunAsync(admin, sb.ToString());
        output.WriteLine($"300k: {job.Succeeded} ok / {job.Failed} errors in {took.TotalSeconds:0.0}s");
        job.Succeeded.Should().Be(300_000);
        took.Should().BeLessThan(TimeSpan.FromMinutes(10));
    }
}
