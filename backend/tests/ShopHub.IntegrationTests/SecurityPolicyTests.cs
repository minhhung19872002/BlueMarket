using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Identity;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

// ATTT cấp độ 2 (QĐ 742/QĐ-BTTTT) — SPEC mục 6
[Collection(ApiCollection.Name)]
public class SecurityPolicyTests(ApiFactory factory)
{
    [Fact]
    public async Task Wrong_password_warns_tries_left_the_same_way_for_unknown_accounts()
    {
        var user = await factory.CreateUserAsync();
        var anon = factory.CreateClient();

        var first = await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = "SaiMatKhau9" });
        var second = await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = "SaiMatKhau9" });
        var unknown = await anon.PostAsJsonAsync("/api/auth/login", new { identifier = ApiFactory.NewPhone(), password = "SaiMatKhau9" });
        var otherUser = await factory.CreateUserAsync();
        var wrongFirst = await anon.PostAsJsonAsync("/api/auth/login", new { identifier = otherUser.Phone, password = "SaiMatKhau9" });

        (await first.ReadEnvelopeAsync()).Message.Should().Contain("còn 4 lần thử");
        (await second.ReadEnvelopeAsync()).Message.Should().Contain("còn 3 lần thử");
        (await unknown.ReadEnvelopeAsync()).Message.Should().Be((await wrongFirst.ReadEnvelopeAsync()).Message,
            "tài khoản không tồn tại nhận đúng câu trả lời như sai mật khẩu lần đầu");
        var audit = await factory.WithDbAsync(db => db.AuditLogs.AsNoTracking()
            .CountAsync(a => a.Action == SecurityAuditActions.LoginFailed && a.UserId == user.Id));
        audit.Should().Be(2, "mỗi lần đăng nhập sai được ghi nhật ký");
    }

    [Fact]
    public async Task After_three_failures_sign_in_needs_a_captcha_for_known_and_unknown_identifiers()
    {
        await using var withCaptcha = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<ICaptchaVerifier>();
            s.AddSingleton<ICaptchaVerifier, FakeCaptcha>();
        }));
        var user = await factory.CreateUserAsync();
        var anon = withCaptcha.CreateClient();
        foreach (var identifier in new[] { user.Phone, ApiFactory.NewPhone() })
        {
            HttpResponseMessage third = null!;
            for (var i = 0; i < 3; i++)
                third = await anon.PostAsJsonAsync("/api/auth/login", new { identifier, password = "SaiMatKhau9" });
            (await third.Content.ReadAsStringAsync()).Should().Contain("\"captchaRequired\":true", "lần sai thứ 3 báo form hiện captcha");

            var noCaptcha = await anon.PostAsJsonAsync("/api/auth/login", new { identifier, password = "SaiMatKhau9" });
            noCaptcha.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await noCaptcha.ReadEnvelopeAsync()).Message.Should().Contain("không phải là máy");
            var badCaptcha = await anon.PostAsJsonAsync("/api/auth/login", new { identifier, password = "SaiMatKhau9", captchaToken = "bad" });
            (await badCaptcha.ReadEnvelopeAsync()).Message.Should().Contain("captcha không thành công");
        }

        // The right password still needs the captcha, then signs in
        var withToken = await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = ApiFactory.DefaultPassword, captchaToken = FakeCaptcha.Valid });
        withToken.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_step_sign_in_needs_the_authenticator_code_once_turned_on()
    {
        var user = await factory.CreateUserAsync();
        var admin = await factory.CreateUserAsync(Permissions.UserLock);
        var anon = factory.CreateClient();

        var badPassword = await user.Client.PostAsJsonAsync("/api/account/two-factor/setup", new { password = "SaiMatKhau9" });
        badPassword.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var setup = (await (await user.Client.PostAsJsonAsync("/api/account/two-factor/setup", new { password = ApiFactory.DefaultPassword }))
            .ReadEnvelopeAsync()).Data;
        var secret = setup.GetProperty("secret").GetString()!;
        setup.GetProperty("otpAuthUri").GetString().Should().StartWith("otpauth://totp/");

        // Not on until a code confirms the app holds the secret
        (await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = ApiFactory.DefaultPassword }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await user.Client.PostAsJsonAsync("/api/account/two-factor/enable", new { code = "000000" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var step = Totp.StepAt(DateTimeOffset.UtcNow);
        (await user.Client.PostAsJsonAsync("/api/account/two-factor/enable", new { code = Totp.Code(secret, step) }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // The password alone now yields a ticket, not a session
        var first = await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = ApiFactory.DefaultPassword });
        first.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var challenge = (await first.ReadEnvelopeAsync()).Data;
        challenge.GetProperty("twoFactorRequired").GetBoolean().Should().BeTrue();
        var ticket = challenge.GetProperty("twoFactorTicket").GetString()!;

        var wrong = await anon.PostAsJsonAsync("/api/auth/login-2fa", new { ticket, code = "000000" });
        (await wrong.ReadEnvelopeAsync()).Message.Should().Contain("còn 4 lần thử");
        var reused = await anon.PostAsJsonAsync("/api/auth/login-2fa", new { ticket, code = Totp.Code(secret, step) });
        reused.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "mã của bước đã dùng để bật không dùng lại được");
        var ok = await anon.PostAsJsonAsync("/api/auth/login-2fa", new { ticket, code = Totp.Code(secret, step + 1) });
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ok.ReadEnvelopeAsync()).Data.GetProperty("accessToken").GetString().Should().NotBeNullOrEmpty();
        (await anon.PostAsJsonAsync("/api/auth/login-2fa", new { ticket, code = Totp.Code(secret, step + 1) }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized, "ticket chỉ dùng một lần");

        // Lost phone: an administrator turns it off, the password alone works again
        (await admin.Client.PostAsJsonAsync($"/api/admin/users/{user.Id}/two-factor/reset", new { reason = "Mất điện thoại" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await anon.PostAsJsonAsync("/api/auth/login", new { identifier = user.Phone, password = ApiFactory.DefaultPassword }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var audit = await factory.WithDbAsync(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.UserId == user.Id && (a.Action == SecurityAuditActions.TwoFactorEnabled || a.Action == SecurityAuditActions.TwoFactorDisabled))
            .CountAsync());
        audit.Should().Be(2);
    }

    private sealed class FakeCaptcha : ICaptchaVerifier
    {
        public const string Valid = "captcha-ok";
        public string Provider => "turnstile";
        public string? SiteKey => "test-site-key";
        public bool Enabled => true;
        public Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct) => Task.FromResult(token == Valid);
    }

    [Fact]
    public async Task New_password_follows_the_rules_and_may_not_repeat_a_recent_one()
    {
        var user = await factory.CreateUserAsync();

        var weak = await user.Client.PutAsJsonAsync("/api/account/password",
            new { currentPassword = ApiFactory.DefaultPassword, newPassword = "khonghoa123" });
        var changed = await user.Client.PutAsJsonAsync("/api/account/password",
            new { currentPassword = ApiFactory.DefaultPassword, newPassword = "MatKhauMoi789" });
        var back = await user.Client.PutAsJsonAsync("/api/account/password",
            new { currentPassword = "MatKhauMoi789", newPassword = ApiFactory.DefaultPassword });

        weak.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        back.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await back.Content.ReadAsStringAsync()).Should().Contain("không được trùng");
    }

    [Fact]
    public async Task Expired_staff_password_only_allows_changing_it_then_unlocks()
    {
        var staff = await factory.CreateUserAsync(Permissions.UserView);
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == staff.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordChangedAt, DateTimeOffset.UtcNow.AddDays(-120))));

        var expired = await factory.LoginAsync(staff.Phone, ApiFactory.DefaultPassword);
        var client = factory.Authorized(expired.AccessToken);
        var blocked = await client.GetAsync("/api/admin/users");
        var change = await client.PutAsJsonAsync("/api/account/password",
            new { currentPassword = ApiFactory.DefaultPassword, newPassword = "DoiMoi2027x" });
        var renewed = await factory.LoginAsync(staff.Phone, "DoiMoi2027x");
        var allowed = await factory.Authorized(renewed.AccessToken).GetAsync("/api/admin/users");

        expired.User.MustChangePassword.Should().BeTrue();
        blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        change.StatusCode.Should().Be(HttpStatusCode.OK);
        renewed.User.MustChangePassword.Should().BeFalse();
        allowed.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Per_user_grant_and_deny_change_the_effective_permissions()
    {
        var manager = await factory.CreateUserAsync(Permissions.UserView, Permissions.UserAssignRole);
        var target = await factory.CreateUserAsync(Permissions.OrderView);

        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{target.Id}/permissions",
            new { granted = new[] { Permissions.UserView }, denied = new[] { Permissions.OrderView } })).EnsureSuccessStatusCode();
        var relogin = await factory.LoginAsync(target.Phone, ApiFactory.DefaultPassword);
        var client = factory.Authorized(relogin.AccessToken);
        var users = await client.GetAsync("/api/admin/users");
        var orders = await client.GetAsync("/api/admin/orders");
        var self = await manager.Client.PutAsJsonAsync($"/api/admin/users/{manager.Id}/permissions",
            new { granted = new[] { Permissions.RoleManage }, denied = Array.Empty<string>() });
        var wildcard = await manager.Client.PutAsJsonAsync($"/api/admin/users/{target.Id}/permissions",
            new { granted = new[] { Permissions.All }, denied = Array.Empty<string>() });

        users.StatusCode.Should().Be(HttpStatusCode.OK, "quyền cấp thêm có hiệu lực");
        orders.StatusCode.Should().Be(HttpStatusCode.Forbidden, "quyền loại trừ thắng quyền của vai trò");
        self.StatusCode.Should().Be(HttpStatusCode.Conflict);
        wildcard.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Admin_ip_whitelist_blocks_other_addresses_and_refuses_to_lock_out_its_author()
    {
        var admin = await factory.CreateUserAsync(Permissions.SecurityManage, Permissions.UserView);
        var buyer = await factory.CreateUserAsync();

        // The test server has no client address: any list that does not include it would lock the author out
        var refused = await admin.Client.PostAsJsonAsync("/api/admin/security/ip-rules", new { cidr = "203.0.113.0/24", note = "VP TLĐ" });

        var allowList = factory.Services.GetRequiredService<IAdminIpAllowList>();
        await factory.WithDbAsync(async db =>
        {
            db.AdminIpRules.Add(new AdminIpRule("198.51.100.0/24", "thử"));
            await db.SaveChangesAsync();
        });
        allowList.Invalidate();
        try
        {
            var blocked = await admin.Client.GetAsync("/api/admin/users");
            var buyerSide = await buyer.Client.GetAsync("/api/account/me");

            blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await blocked.ReadEnvelopeAsync()).Message.Should().Contain("không được phép truy cập phân hệ quản trị");
            buyerSide.StatusCode.Should().Be(HttpStatusCode.OK, "chỉ phân hệ quản trị bị giới hạn địa chỉ");
        }
        finally
        {
            await factory.WithDbAsync(db => db.AdminIpRules.IgnoreQueryFilters().ExecuteDeleteAsync());
            allowList.Invalidate();
        }

        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await refused.ReadEnvelopeAsync()).Message.Should().Contain("chặn chính địa chỉ bạn đang dùng");
        (await admin.Client.GetAsync("/api/admin/users")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Me_reports_password_expiry_and_idle_timeout()
    {
        var staff = await factory.CreateUserAsync(Permissions.UserView);
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == staff.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordChangedAt, DateTimeOffset.UtcNow.AddDays(-85))));

        var me = (await (await staff.Client.GetAsync("/api/account/me")).ReadEnvelopeAsync()).Data;

        var expiry = me.GetProperty("passwordExpiry");
        expiry.GetProperty("daysLeft").GetInt32().Should().BeInRange(4, 5);
        expiry.GetProperty("shouldWarn").GetBoolean().Should().BeTrue();
        me.GetProperty("idleTimeoutMinutes").GetInt32().Should().Be(30);
    }
}
