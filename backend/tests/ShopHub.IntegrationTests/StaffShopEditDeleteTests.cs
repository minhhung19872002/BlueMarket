using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC03 / UC04 "Sửa" và "Xoá": staff accounts and shops, soft delete refused once business exists.</summary>
[Collection(ApiCollection.Name)]
public class StaffShopEditDeleteTests(ApiFactory factory)
{
    [Fact]
    public async Task Staff_account_is_edited_then_soft_deleted_and_can_no_longer_sign_in()
    {
        var manager = await factory.CreateUserAsync(Permissions.UserAssignRole, Permissions.UserView);
        var staff = await factory.CreateUserAsync(Permissions.OrderView);
        var other = await factory.CreateUserAsync();
        var email = $"nv{Guid.NewGuid():N}"[..14] + "@tld.vn";

        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{staff.Id}/staff", new
        {
            fullName = "Lê Thị Sửa", phone = staff.Phone, email, department = "Ban Tổ chức", position = "Trưởng nhóm",
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Id == staff.Id));
        edited.FullName.Should().Be("Lê Thị Sửa");
        edited.Email.Should().Be(email);
        (await factory.WithDbAsync(db => db.StaffProfiles.SingleAsync(p => p.UserId == staff.Id))).Department.Should().Be("Ban Tổ chức");

        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{staff.Id}/staff", new { fullName = "X", phone = other.Phone }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "SĐT đã thuộc tài khoản khác");
        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{other.Id}/staff", new { fullName = "Người mua", phone = other.Phone }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "người mua không phải nhân viên");
        (await manager.Client.DeleteAsync($"/api/admin/users/{manager.Id}")).StatusCode.Should().Be(HttpStatusCode.Conflict, "không tự xoá");

        (await manager.Client.DeleteAsync($"/api/admin/users/{staff.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var deleted = await factory.WithDbAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == staff.Id));
        deleted.Status.Should().Be(UserStatus.Deleted);
        deleted.DeletedAt.Should().NotBeNull();
        deleted.FullName.Should().Be("Lê Thị Sửa", "tên giữ lại cho nhật ký thao tác");
        (await factory.WithDbAsync(db => db.UserRoles.AnyAsync(r => r.UserId == staff.Id))).Should().BeFalse();
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { identifier = staff.Phone, password = ApiFactory.DefaultPassword }))
            .IsSuccessStatusCode.Should().BeFalse();
        (await staff.Client.GetAsync("/api/account/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == staff.Id && a.Action == SecurityAuditActions.StaffDeleted)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task A_full_access_account_is_managed_only_by_full_access()
    {
        var manager = await factory.CreateUserAsync(Permissions.UserAssignRole);
        var root = await factory.CreateUserAsync(Permissions.All);
        (await manager.Client.DeleteAsync($"/api/admin/users/{root.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{root.Id}/staff", new { fullName = "X", phone = root.Phone }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Shop_is_edited_and_deleted_while_it_never_traded()
    {
        var admin = await factory.CreateUserAsync(Permissions.ShopReview, Permissions.ShopLock, Permissions.ShopView);
        var store = await factory.CreateStoreAsync("01", products: [new("Đèn Tết", "Đèn Bàn", 99_000, 20, "Việt Nam")]);
        var taxCode = $"01{Random.Shared.Next(10_000_000, 99_999_999)}";
        var name = $"Đặc sản sửa {store.Marker}";

        (await admin.Client.PutAsJsonAsync($"/api/admin/shops/{store.ShopId}", new
        {
            name, description = "Mô tả mới", legalName = "Công ty TNHH Sửa", taxCode,
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var shop = await factory.WithDbAsync(db => db.Shops.SingleAsync(s => s.Id == store.ShopId));
        shop.Name.Should().Be(name);
        shop.Description.Should().Be("Mô tả mới");
        (await factory.WithDbAsync(db => db.ShopKycs.SingleAsync(k => k.ShopId == store.ShopId))).TaxCode.Should().Be(taxCode);

        var other = await factory.CreateStoreAsync("01");
        (await admin.Client.PutAsJsonAsync($"/api/admin/shops/{other.ShopId}", new { name = $"Khác {other.Marker}", legalName = "B", taxCode }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "MST đã của cửa hàng khác");

        (await admin.Client.DeleteAsync($"/api/admin/shops/{store.ShopId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.Client.GetAsync($"/api/admin/shops/{store.ShopId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var productId = store.Products["Đèn Tết"];
        (await factory.WithDbAsync(db => db.Products.IgnoreQueryFilters().SingleAsync(p => p.Id == productId))).Status.Should().Be(ProductStatus.Deleted);
        (await factory.WithDbAsync(db => db.ShopStaff.AnyAsync(s => s.ShopId == store.ShopId))).Should().BeFalse();
        (await factory.WithDbAsync(db => db.Users.AnyAsync(u => u.Id == store.OwnerId))).Should().BeTrue("tài khoản chủ shop vẫn giữ");
    }

    [Fact]
    public async Task A_shop_with_books_cannot_be_deleted_and_the_permission_is_checked()
    {
        var admin = await factory.CreateUserAsync(Permissions.ShopLock);
        var store = await factory.CreateStoreAsync("01");
        await factory.WithDbAsync(async db =>
        {
            db.CashVouchers.Add(new ShopHub.Domain.Books.CashVoucher(store.ShopId, ShopHub.Domain.Books.CashVoucherKind.Receipt, $"PT{store.Marker}"));
            await db.SaveChangesAsync();
        });
        var refused = await admin.Client.DeleteAsync($"/api/admin/shops/{store.ShopId}");
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("phiếu kho / phiếu thu chi");

        var viewer = await factory.CreateUserAsync(Permissions.ShopView);
        (await viewer.Client.DeleteAsync($"/api/admin/shops/{store.ShopId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await viewer.Client.PutAsJsonAsync($"/api/admin/shops/{store.ShopId}", new { name = "abc", legalName = "x" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
