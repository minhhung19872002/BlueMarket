using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC10: the shop's customers / suppliers — codes, search without accents, addresses, Excel import and export.</summary>
[Collection(ApiCollection.Name)]
public class PartnerTests(ApiFactory factory)
{
    private async Task<(TestUser User, string Path)> SellerAsync()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Kẹo", "Đèn Bàn", 20_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
        });
        return (user, $"/api/seller/shops/{store.ShopId}/partners");
    }

    [Fact]
    public async Task Partners_get_codes_addresses_and_are_found_without_accents()
    {
        var (user, path) = await SellerAsync();
        var res = await user.Client.PostAsJsonAsync(path, new
        {
            name = "Công ty Bánh kẹo Hải Hà", type = "Supplier", taxCode = "0101444379", phone = "+84912000111", email = "KD@HaiHa.vn",
            contactName = "Chị Đào", groupName = "Bánh kẹo", debtLimit = 50_000_000L,
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var supplier = (await res.ReadEnvelopeAsync<Guid>()).Data;
        var customer = (await (await user.Client.PostAsJsonAsync(path, new { name = "Nguyễn Thị Lan", type = "Customer" })).ReadEnvelopeAsync<Guid>()).Data;

        var detail = (await (await user.Client.GetAsync($"{path}/{supplier}")).ReadEnvelopeAsync()).Data;
        detail.Str("code").Should().Be("NCC000001");
        detail.Str("phone").Should().Be("0912000111");
        detail.Str("email").Should().Be("kd@haiha.vn");
        (await (await user.Client.GetAsync($"{path}/{customer}")).ReadEnvelopeAsync()).Data.Str("code").Should().Be("KH000001");

        // Bad tax code; a code already taken
        (await user.Client.PostAsJsonAsync(path, new { name = "X", type = "Customer", taxCode = "123" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await user.Client.PostAsJsonAsync(path, new { code = "kh000001", name = "Y", type = "Customer" })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Search without accents, type filter (Both counts as either)
        var found = (await (await user.Client.GetAsync($"{path}?keyword=banh keo hai ha")).ReadEnvelopeAsync()).Data.GetProperty("items");
        found.EnumerateArray().Select(r => r.Str("id")).Should().Equal(supplier.ToString());
        var customers = (await (await user.Client.GetAsync($"{path}?type=Customer")).ReadEnvelopeAsync()).Data.GetProperty("items");
        customers.EnumerateArray().Select(r => r.Str("id")).Should().Equal(customer.ToString());

        // Addresses: first is default, the default moves on delete
        var addresses = $"{path}/{customer}/addresses";
        var home = (await (await user.Client.PostAsJsonAsync(addresses, new { label = "Nhà", provinceCode = "01", wardCode = "00004", street = "1 Hàng Bài" }))
            .ReadEnvelopeAsync<Guid>()).Data;
        var work = (await (await user.Client.PostAsJsonAsync(addresses, new { label = "Công ty", provinceCode = "01", wardCode = "00004", street = "5 Lý Thường Kiệt" }))
            .ReadEnvelopeAsync<Guid>()).Data;
        (await user.Client.PostAsJsonAsync(addresses, new { provinceCode = "79", wardCode = "00004", street = "Sai tỉnh" })).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await user.Client.PostAsync($"{addresses}/{work}/default", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await user.Client.DeleteAsync($"{addresses}/{work}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var left = (await (await user.Client.GetAsync($"{path}/{customer}")).ReadEnvelopeAsync()).Data.GetProperty("addresses").EnumerateArray().ToList();
        left.Should().ContainSingle(a => a.Str("id") == home.ToString() && a.GetProperty("isDefault").GetBoolean());

        // Status and delete in bulk
        (await user.Client.PostAsJsonAsync($"{path}/status", new { ids = new[] { supplier }, isActive = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await (await user.Client.GetAsync($"{path}?isActive=false")).ReadEnvelopeAsync()).Data.GetProperty("totalCount").GetInt32().Should().Be(1);
        (await user.Client.PostAsJsonAsync($"{path}/delete", new { ids = new[] { supplier } })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await (await user.Client.GetAsync(path)).ReadEnvelopeAsync()).Data.GetProperty("totalCount").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Import_saves_valid_rows_reports_the_others_and_export_returns_a_sheet()
    {
        var (user, path) = await SellerAsync();
        var template = await user.Client.GetAsync($"{path}/template");
        template.StatusCode.Should().Be(HttpStatusCode.OK);
        using var book = new XLWorkbook(await template.Content.ReadAsStreamAsync());
        var sheet = book.Worksheets.First();
        var headers = sheet.Row(1).CellsUsed().ToDictionary(c => c.GetString(), c => c.Address.ColumnNumber);
        void Put(int row, string column, string value) => sheet.Cell(row, headers[column]).Value = value;
        Put(3, "Tên*", "Đại lý Minh An"); Put(3, "Loại*", "Khách hàng"); Put(3, "Mã tỉnh", "01"); Put(3, "Mã xã/phường", "00004"); Put(3, "Địa chỉ chi tiết", "9 Tràng Tiền");
        Put(4, "Mã", "NCC-GAO"); Put(4, "Tên*", "HTX Gạo Sóc Trăng"); Put(4, "Loại*", "Nhà cung cấp"); Put(4, "Hạn mức công nợ", "20.000.000");
        Put(5, "Tên*", "Thiếu loại");
        Put(6, "Tên*", "Sai MST"); Put(6, "Loại*", "Cả hai"); Put(6, "Mã số thuế", "abc");
        using var ms = new MemoryStream();
        book.SaveAs(ms);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(ms.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "doi-tac.xlsx");
        var res = await user.Client.PostAsync($"{path}/import", form);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var result = (await res.ReadEnvelopeAsync()).Data;
        result.GetProperty("created").GetInt32().Should().Be(2);
        result.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("row").GetInt32()).Distinct().Should().BeEquivalentTo([5, 6]);

        var rice = await factory.WithDbAsync(db => db.Partners.Include(p => p.Addresses).IgnoreQueryFilters()
            .SingleAsync(p => p.Code == "NCC-GAO" && p.Name == "HTX Gạo Sóc Trăng"));
        rice.DebtLimit.Should().Be(20_000_000);
        var agent = await factory.WithDbAsync(db => db.Partners.Include(p => p.Addresses).SingleAsync(p => p.Id != rice.Id && p.ShopId == rice.ShopId));
        agent.Addresses.Should().ContainSingle(a => a.Street == "9 Tràng Tiền" && a.IsDefault);

        var export = await user.Client.GetAsync($"{path}/export?type=Supplier");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        using var exported = new XLWorkbook(await export.Content.ReadAsStreamAsync());
        exported.Worksheets.First().CellsUsed().Select(c => c.GetString()).Should().Contain("NCC-GAO").And.NotContain("Đại lý Minh An");
    }
}
