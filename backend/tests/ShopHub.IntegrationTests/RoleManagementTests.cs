using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Phase 17 item 1–2: UC02 "Sửa", "Xoá" and "Tìm kiếm" of a role (nhóm quyền), end to end.</summary>
[Collection(ApiCollection.Name)]
public class RoleManagementTests(ApiFactory factory)
{
    private static string NewCode() => $"KT_{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    private static async Task<string> CreateRoleAsync(TestUser manager, string code, string name, string description, params string[] permissions)
    {
        var res = await manager.Client.PostAsJsonAsync("/api/admin/roles", new { code, name, description, permissions });
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync()).Data.GetString()!;
    }

    [Fact]
    public async Task Editing_a_role_changes_what_its_holders_new_tokens_allow()
    {
        var manager = await factory.CreateUserAsync(Permissions.RoleManage, Permissions.RoleView, Permissions.UserAssignRole);
        var holder = await factory.CreateUserAsync();
        var code = NewCode();
        var roleId = await CreateRoleAsync(manager, code, "Tra cứu tài khoản", "", Permissions.UserView);
        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{holder.Id}/roles", new { roleIds = new[] { roleId } })).EnsureSuccessStatusCode();

        var before = await factory.LoginAsync(holder.Phone, ApiFactory.DefaultPassword);
        (await factory.Authorized(before.AccessToken).GetAsync("/api/admin/roles")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Sửa: rename, and the role now also lets its holders see roles but no longer users
        var put = await manager.Client.PutAsJsonAsync($"/api/admin/roles/{roleId}",
            new { code, name = "Xem vai trò", description = "Đã sửa", permissions = new[] { Permissions.RoleView } });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());

        var after = await factory.LoginAsync(holder.Phone, ApiFactory.DefaultPassword);
        (await factory.Authorized(after.AccessToken).GetAsync("/api/admin/roles")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.Authorized(after.AccessToken).GetAsync("/api/admin/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var saved = await factory.WithDbAsync(db => db.Roles.Include(r => r.Permissions).SingleAsync(r => r.Code == code));
        saved.Name.Should().Be("Xem vai trò");
        saved.Description.Should().Be("Đã sửa");
        saved.Permissions.Select(p => p.PermissionCode).Should().BeEquivalentTo([Permissions.RoleView]);
    }

    [Fact]
    public async Task A_system_role_or_one_still_held_cannot_be_deleted_an_empty_one_can()
    {
        var manager = await factory.CreateUserAsync(Permissions.RoleManage, Permissions.RoleView, Permissions.UserAssignRole);
        var holder = await factory.CreateUserAsync();
        var system = await factory.WithDbAsync(db => db.Roles.Where(r => r.IsSystem).Select(r => r.Id).FirstAsync());
        var held = await CreateRoleAsync(manager, NewCode(), "Đang dùng", "", Permissions.UserView);
        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{holder.Id}/roles", new { roleIds = new[] { held } })).EnsureSuccessStatusCode();
        var empty = await CreateRoleAsync(manager, NewCode(), "Bỏ không", "", Permissions.UserView);

        var systemRes = await manager.Client.DeleteAsync($"/api/admin/roles/{system}");
        var heldRes = await manager.Client.DeleteAsync($"/api/admin/roles/{held}");
        var emptyRes = await manager.Client.DeleteAsync($"/api/admin/roles/{empty}");

        systemRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await systemRes.Content.ReadAsStringAsync()).Should().Contain("SYSTEM_ROLE");
        heldRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await heldRes.Content.ReadAsStringAsync()).Should().Contain("ROLE_IN_USE");
        emptyRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var left = await factory.WithDbAsync(db => db.Roles.Where(r => r.Id == system || r.Id == Guid.Parse(held) || r.Id == Guid.Parse(empty))
            .Select(r => r.Id.ToString()).ToListAsync());
        left.Should().BeEquivalentTo([system.ToString(), held]);
    }

    [Fact]
    public async Task Role_search_runs_on_the_server_without_diacritics()
    {
        var manager = await factory.CreateUserAsync(Permissions.RoleManage, Permissions.RoleView);
        var marker = Guid.NewGuid().ToString("N")[..6];
        var byName = await CreateRoleAsync(manager, NewCode(), $"Kiểm duyệt đơn {marker}", "");
        var byDescription = await CreateRoleAsync(manager, NewCode(), $"Nhóm {marker}", "Được duyệt phiếu chi");
        await CreateRoleAsync(manager, NewCode(), $"Khác {marker}", "Không liên quan");

        async Task<List<string>> Find(string q) =>
            (await (await manager.Client.GetAsync($"/api/admin/roles?q={Uri.EscapeDataString(q)}")).ReadEnvelopeAsync()).Data
                .EnumerateArray().Select(r => r.Str("id")).ToList();

        (await Find($"kiem duyet don {marker}")).Should().BeEquivalentTo([byName]);
        (await Find("DUOC DUYET PHIEU")).Should().Contain(byDescription).And.NotContain(byName);
        (await Find("kt_")).Should().HaveCountGreaterThanOrEqualTo(3, "mã vai trò cũng tìm được");
    }
}
