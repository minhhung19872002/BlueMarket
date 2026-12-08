using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Spec 11: TLĐ reports on members, Công đoàn gift vouchers and proxy orders.</summary>
[Collection(ApiCollection.Name)]
public class UnionReportTests(ApiFactory factory)
{
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).ToString("yyyy-MM-dd");

    private static async Task<JsonElement> RowAsync(HttpClient admin, string kind, string label)
    {
        var data = (await (await admin.GetAsync($"/api/admin/reports/{kind}?from={Today}&to={Today}")).ReadEnvelopeAsync()).Data;
        return data.GetProperty("table").GetProperty("rows").EnumerateArray().FirstOrDefault(r => r[0].GetString() == label);
    }

    private static long Col(JsonElement row, int i) => row.ValueKind == JsonValueKind.Undefined ? 0 : row[i].GetInt64();

    [Fact]
    public async Task Members_by_province_count_imported_activated_and_self_registered_accounts()
    {
        var admin = await factory.ClientWithPermissionsAsync(Permissions.ReportView);
        string province = "";
        await factory.WithDbAsync(async db => province = (await db.AdminDivisions.SingleAsync(d => d.Code == "01")).Name);
        var before = await RowAsync(admin, "MembersByProvince", province);

        await factory.WithDbAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            var waiting = User.Import(ApiFactory.NewPhone(), null, "Đoàn Viên Chờ", null, null);
            var active = User.Import(ApiFactory.NewPhone(), null, "Đoàn Viên Đã Kích Hoạt", null, null);
            active.Activate("hash", null, now);
            var self = User.Register(ApiFactory.NewPhone(), null, "hash", "Đoàn Viên Tự Đăng Ký", now);
            db.Users.AddRange(waiting, active, self);
            foreach (var (user, source) in new[] { (waiting, MemberSource.Imported), (active, MemberSource.Imported), (self, MemberSource.SelfRegistered) })
            {
                var profile = new MemberProfile(user.Id, source);
                profile.SetUnion(null, "01", null);
                db.MemberProfiles.Add(profile);
            }
            await db.SaveChangesAsync();
        });

        var after = await RowAsync(admin, "MembersByProvince", province);
        (Col(after, 1) - Col(before, 1)).Should().Be(2, "hai tài khoản import");
        (Col(after, 2) - Col(before, 2)).Should().Be(1, "một tài khoản đã kích hoạt");
        (Col(after, 4) - Col(before, 4)).Should().Be(1, "một tài khoản tự đăng ký");
    }

    [Theory]
    [InlineData("MembersByUnion")]
    [InlineData("MembersByTime")]
    [InlineData("GiftVouchersByProvince")]
    [InlineData("ProxyOrders")]
    public async Task Every_union_report_renders_and_exports(string kind)
    {
        var admin = await factory.ClientWithPermissionsAsync(Permissions.ReportView);
        var report = await admin.GetAsync($"/api/admin/reports/{kind}?from={Today}&to={Today}");
        report.StatusCode.Should().Be(HttpStatusCode.OK);
        (await report.ReadEnvelopeAsync()).Data.GetProperty("table").GetProperty("totals").GetArrayLength().Should().BeGreaterThan(2);
        foreach (var format in new[] { "Xlsx", "Pdf" })
            (await admin.GetAsync($"/api/admin/reports/{kind}/export?from={Today}&to={Today}&format={format}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
