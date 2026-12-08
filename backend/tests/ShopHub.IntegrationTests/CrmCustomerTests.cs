using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC60 khách hàng, UC61 trạng thái, UC62 hạng khách hàng (CRM).</summary>
[Collection(ApiCollection.Name)]
public class CrmCustomerTests(ApiFactory factory)
{
    private Task<TestUser> CrmAsync() => factory.CreateUserAsync(Permissions.CrmCustomerView, Permissions.CrmCustomerManage);

    private async Task<TestUser> MemberAsync()
    {
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.MemberProfiles.Add(new MemberProfile(user.Id, MemberSource.SelfRegistered));
            return await db.SaveChangesAsync();
        });
        return user;
    }

    private static string Code() => "T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    [Fact]
    public async Task Statuses_are_managed_and_a_used_status_cannot_be_deleted()
    {
        var crm = await CrmAsync();
        var code = Code();
        var res = await crm.Client.PostAsJsonAsync("/api/admin/crm/statuses", new { code, name = "Khách VIP thử", color = "magenta", description = "", sortOrder = 9, isActive = true });
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var id = (await res.ReadEnvelopeAsync<Guid>()).Data;
        (await crm.Client.PostAsJsonAsync("/api/admin/crm/statuses", new { code, name = "Trùng", color = "blue", sortOrder = 1, isActive = true }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await crm.Client.PostAsJsonAsync("/api/admin/crm/statuses", new { code = Code(), name = "Màu lạ", color = "#ff0000", sortOrder = 1, isActive = true }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Search without accents
        var found = (await (await crm.Client.GetAsync("/api/admin/crm/statuses?q=khach vip thu")).ReadEnvelopeAsync()).Data;
        found.GetProperty("items").EnumerateArray().Select(x => x.Str("code")).Should().Contain(code);

        // Put a member in the status → cannot delete it
        var member = await MemberAsync();
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/customers/{member.Id}", new { statusId = id, note = "Gọi lại sau Tết", tags = new[] { "vip", "vip", "tet" } }))
            .EnsureSuccessStatusCode();
        (await crm.Client.DeleteAsync($"/api/admin/crm/statuses/{id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var listRes = await crm.Client.GetAsync($"/api/admin/crm/customers?statusId={id}");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK, await listRes.Content.ReadAsStringAsync());
        var list = (await listRes.ReadEnvelopeAsync()).Data;
        list.GetProperty("totalCount").GetInt32().Should().Be(1);
        var row = list.GetProperty("items")[0];
        row.Str("statusName").Should().Be("Khách VIP thử");
        row.Str("phoneMasked").Should().NotBe(member.Phone);

        var detail = (await (await crm.Client.GetAsync($"/api/admin/crm/customers/{member.Id}")).ReadEnvelopeAsync()).Data;
        detail.Str("phone").Should().Be(member.Phone);
        detail.Str("note").Should().Be("Gọi lại sau Tết");
        detail.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Should().Equal("vip", "tet");

        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/customers/{member.Id}", new { statusId = (Guid?)null })).EnsureSuccessStatusCode();
        (await crm.Client.DeleteAsync($"/api/admin/crm/statuses/{id}")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Customers_are_created_imported_and_ranked_into_tiers()
    {
        var crm = await CrmAsync();
        var phone = ApiFactory.NewPhone();
        var created = await crm.Client.PostAsJsonAsync("/api/admin/crm/customers", new { fullName = "Trần Thị Mai", phone, email = (string?)null });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var userId = (await created.ReadEnvelopeAsync<Guid>()).Data;
        var user = await factory.WithDbAsync(db => db.Users.AsNoTracking().SingleAsync(u => u.Id == userId));
        user.Status.Should().Be(UserStatus.PendingActivation);
        (await crm.Client.PostAsJsonAsync("/api/admin/crm/customers", new { fullName = "Trùng", phone }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Import: one new, one existing (updated), one invalid
        var existing = await MemberAsync();
        var newPhone = ApiFactory.NewPhone();
        var template = await crm.Client.GetAsync("/api/admin/crm/customers/template");
        template.EnsureSuccessStatusCode();
        using var book = new XLWorkbook(await template.Content.ReadAsStreamAsync());
        var sheet = book.Worksheets.First();
        var headers = sheet.Row(1).CellsUsed().ToDictionary(c => c.GetString(), c => c.Address.ColumnNumber);
        void Put(int row, string column, string value) => sheet.Cell(row, headers[column]).Value = value;
        Put(3, "Họ tên*", "Lê Văn Hùng"); Put(3, "Số điện thoại*", newPhone); Put(3, "Mã trạng thái", "MOI"); Put(3, "Thẻ", "nhap-excel");
        Put(4, "Họ tên*", "Có sẵn"); Put(4, "Số điện thoại*", existing.Phone); Put(4, "Ghi chú", "Đã gọi");
        Put(5, "Họ tên*", "Sai số"); Put(5, "Số điện thoại*", "12345");
        using var ms = new MemoryStream();
        book.SaveAs(ms);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(ms.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "khach-hang.xlsx");
        var import = await crm.Client.PostAsync("/api/admin/crm/customers/import", form);
        import.StatusCode.Should().Be(HttpStatusCode.OK, await import.Content.ReadAsStringAsync());
        var result = (await import.ReadEnvelopeAsync()).Data;
        result.GetProperty("created").GetInt32().Should().Be(1);
        result.GetProperty("updated").GetInt32().Should().Be(1);
        result.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("row").GetInt32()).Should().Equal(5);
        var imported = (await (await crm.Client.GetAsync($"/api/admin/crm/customers?q={newPhone}")).ReadEnvelopeAsync()).Data.GetProperty("items")[0];
        imported.Str("statusName").Should().Be("Mới");

        // A tier everybody with a profile reaches; the nightly ranking puts the imported customers in it
        var crmTier = Code();
        var tier = await crm.Client.PostAsJsonAsync("/api/admin/crm/tiers", new
        {
            code = crmTier, name = "Hạng thử", minSpend = 0, minOrders = 0, benefits = "Quà", iconUrl = (string?)null, color = "lime", sortOrder = 0, isActive = true,
        });
        tier.StatusCode.Should().Be(HttpStatusCode.OK, await tier.Content.ReadAsStringAsync());
        var tierId = (await tier.ReadEnvelopeAsync<Guid>()).Data;
        try
        {
            var rank = await crm.Client.PostAsync("/api/admin/crm/customers/rank", null);
            rank.StatusCode.Should().Be(HttpStatusCode.OK, await rank.Content.ReadAsStringAsync());
            var ranked = (await (await crm.Client.GetAsync($"/api/admin/crm/customers?tierId={tierId}&q={existing.Phone}")).ReadEnvelopeAsync()).Data;
            ranked.GetProperty("items")[0].Str("tierName").Should().Be("Hạng thử");
            var tiers = (await (await crm.Client.GetAsync($"/api/admin/crm/tiers?q={crmTier}")).ReadEnvelopeAsync()).Data.GetProperty("items")[0];
            tiers.GetProperty("customerCount").GetInt32().Should().BeGreaterThan(0);

            var export = await crm.Client.GetAsync($"/api/admin/crm/customers/export?tierId={tierId}");
            export.EnsureSuccessStatusCode();
            using var exported = new XLWorkbook(await export.Content.ReadAsStreamAsync());
            exported.Worksheets.First().CellsUsed().Select(c => c.GetString()).Should().Contain("Lê Văn Hùng");
        }
        finally
        {
            (await crm.Client.DeleteAsync($"/api/admin/crm/tiers/{tierId}")).EnsureSuccessStatusCode();
        }
        var after = await factory.WithDbAsync(db => db.CustomerProfiles.AsNoTracking().CountAsync(p => p.TierId == tierId));
        after.Should().Be(0);
    }

    [Fact]
    public async Task Customer_pages_need_the_crm_permission_and_unknown_customers_are_not_found()
    {
        var plain = await factory.CreateUserAsync(Permissions.OrderView);
        (await plain.Client.GetAsync("/api/admin/crm/customers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var viewer = await factory.CreateUserAsync(Permissions.CrmCustomerView);
        (await viewer.Client.PostAsJsonAsync("/api/admin/crm/statuses", new { code = Code(), name = "x", color = "blue", sortOrder = 0, isActive = true }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        // A user who is not a member is not a CRM customer
        (await viewer.Client.GetAsync($"/api/admin/crm/customers/{plain.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await viewer.Client.GetAsync($"/api/admin/crm/customers/{plain.Id}/orders")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
