using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC04: the operator creates a shop with its owner account, adds branches, sees its staff and finds it by tax code.</summary>
[Collection(ApiCollection.Name)]
public class ShopAdminTests(ApiFactory factory)
{
    private static object Address(string street) =>
        new { contactName = "Chị Lan", phone = "0912345678", provinceCode = "01", wardCode = "00004", street };

    [Fact]
    public async Task Created_shop_is_approved_and_its_new_owner_gets_a_temporary_password_by_email()
    {
        var admin = await factory.CreateUserAsync(Permissions.ShopReview, Permissions.ShopView);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var email = $"chu{marker}@dn.vn";
        var taxCode = $"01{Random.Shared.Next(10_000_000, 99_999_999)}";

        var created = await admin.Client.PostAsJsonAsync("/api/admin/shops", new
        {
            name = $"Đặc sản Tết {marker}", type = "Business", ownerFullName = "Trần Thị Chủ", ownerEmail = email,
            legalName = $"Công ty TNHH Đặc Sản {marker}", taxCode, warehouse = Address("12 Hàng Bạc"),
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = (await created.ReadEnvelopeAsync()).Data;
        result.GetProperty("newAccount").GetBoolean().Should().BeTrue();
        var temporary = result.GetProperty("temporaryPassword").GetString()!;
        var shopId = Guid.Parse(result.Str("shopId"));
        var ownerId = Guid.Parse(result.Str("ownerId"));

        var shop = await factory.WithDbAsync(db => db.Shops.SingleAsync(s => s.Id == shopId));
        shop.Status.Should().Be(ShopStatus.Active);
        shop.OwnerId.Should().Be(ownerId);
        await factory.DispatchOutboxAsync();
        factory.Emails.Sent.Should().Contain(m => m.To == email && m.Html.Contains(temporary));
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { identifier = email, password = temporary });
        (await login.ReadEnvelopeAsync()).Data.GetProperty("user").GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();

        // Same tax code or name again → refused
        (await admin.Client.PostAsJsonAsync("/api/admin/shops", new
        {
            name = $"Shop khác {marker}", type = "Business", ownerFullName = "A", ownerEmail = $"x{marker}@dn.vn",
            legalName = "B", taxCode, warehouse = Address("1 Phố"),
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Found by tax code; branches and staff listed
        var rows = (await (await admin.Client.GetAsync($"/api/admin/shops?q={taxCode}")).ReadEnvelopeAsync()).Data.GetProperty("items");
        rows.EnumerateArray().Select(r => r.Str("id")).Should().Equal(shopId.ToString());
        rows[0].Str("taxCode").Should().Be(taxCode);
        rows[0].Str("provinceCode").Should().Be("01");

        (await admin.Client.PostAsJsonAsync($"/api/admin/shops/{shopId}/branches", new { name = "Chi nhánh Cầu Giấy", address = Address("5 Xuân Thuỷ") }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var branches = (await (await admin.Client.GetAsync($"/api/admin/shops/{shopId}/branches")).ReadEnvelopeAsync()).Data.EnumerateArray().ToList();
        branches.Select(b => b.Str("name")).Should().Equal("Cửa hàng chính", "Chi nhánh Cầu Giấy");
        branches[1].GetProperty("isPickupDefault").GetBoolean().Should().BeFalse();

        var staff = (await (await admin.Client.GetAsync($"/api/admin/shops/{shopId}/staff")).ReadEnvelopeAsync()).Data.EnumerateArray().Single();
        staff.Str("userId").Should().Be(ownerId.ToString());
        staff.Str("role").Should().Be("Owner");

        var viewer = await factory.CreateUserAsync(Permissions.ShopView);
        (await viewer.Client.PostAsJsonAsync("/api/admin/shops", new { name = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task An_existing_account_becomes_the_owner_without_its_password_being_touched()
    {
        var admin = await factory.CreateUserAsync(Permissions.ShopReview);
        var existing = await factory.CreateUserAsync();
        var marker = Guid.NewGuid().ToString("N")[..8];
        var result = (await (await admin.Client.PostAsJsonAsync("/api/admin/shops", new
        {
            name = $"Hộ kinh doanh {marker}", type = "Personal", ownerFullName = "Ai đó", ownerPhone = existing.Phone,
            legalName = "Hộ kinh doanh Ai Đó", warehouse = Address("3 Phố Huế"),
        })).ReadEnvelopeAsync()).Data;
        result.GetProperty("newAccount").GetBoolean().Should().BeFalse();
        result.Str("ownerId").Should().Be(existing.Id.ToString());
        (await factory.LoginAsync(existing.Phone, ApiFactory.DefaultPassword)).Should().NotBeNull();
        (await (await existing.Client.GetAsync("/api/seller/shops")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Should().Contain(s => s.Str("id") == result.Str("shopId"));
    }
}
