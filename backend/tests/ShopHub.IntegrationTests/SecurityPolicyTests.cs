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
using ShopHub.Application.SystemConfig;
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
    public async Task Sending_an_otp_needs_a_captcha_when_the_policy_asks_for_it()
    {
        // 0 = every OTP request goes through the captcha (7.2); the in-process test client has no IP to count by
        await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.SecurityOtpCaptchaAfter)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, "0")));
        try
        {
            await using var withCaptcha = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            {
                s.RemoveAll<ICaptchaVerifier>();
                s.AddSingleton<ICaptchaVerifier, FakeCaptcha>();
            }));
            var anon = withCaptcha.CreateClient();
            var phone = ApiFactory.NewPhone();

            var bare = await anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register" });
            bare.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await bare.Content.ReadAsStringAsync()).Should().Contain("\"captchaRequired\":true");
            (await anon.PostAsJsonAsync("/api/auth/forgot-password", new { target = phone })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var solved = await anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register", captchaToken = FakeCaptcha.Valid });
            solved.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.SecurityOtpCaptchaAfter)
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, "10")));
        }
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

    [Fact]
    public async Task Audit_entries_are_kept_at_least_twelve_months()
    {
        var now = DateTimeOffset.UtcNow;
        var marker = $"RT_{Guid.NewGuid():N}"[..20];
        var key = ShopHub.Application.SystemConfig.ParameterKeys.SecurityAuditRetentionMonths;
        var parameters = factory.Services.GetRequiredService<ISystemParameters>();
        await factory.WithDbAsync(db =>
        {
            db.AuditLogs.Add(new AuditLog(null, null, null, marker, "Test", null, null, null, now.AddMonths(-30)));
            db.AuditLogs.Add(new AuditLog(null, null, null, marker, "Test", null, null, null, now.AddMonths(-9)));
            return db.SaveChangesAsync();
        });
        var old = await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).Select(p => p.Value).SingleAsync());
        try
        {
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, "6")));
            parameters.Invalidate(key);
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ShopHub.Infrastructure.Jobs.AuditRetentionJob>().RunAsync(CancellationToken.None);
            var left = await factory.WithDbAsync(db => db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == marker));
            left.Should().Be(1, "cấu hình 6 tháng bị nâng lên mức tối thiểu 12 tháng: bản ghi 9 tháng trước còn, 30 tháng trước bị xoá");
        }
        finally
        {
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, old)));
            parameters.Invalidate(key);
        }
    }

    [Fact]
    public async Task Api_v1_is_an_alias_of_the_api()
    {
        var user = await factory.CreateUserAsync();
        (await user.Client.GetAsync("/api/v1/account/me")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.CreateClient().GetAsync("/api/v1/account/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await user.Client.GetAsync("/api/v1/admin/users")).StatusCode.Should().Be(HttpStatusCode.Forbidden, "quyền quản trị áp dụng như đường dẫn gốc");
    }

    [Fact]
    public async Task Staff_account_gets_a_temporary_password_by_email_and_must_change_it()
    {
        var manager = await factory.CreateUserAsync(Permissions.UserAssignRole, Permissions.UserView);
        var operatorRole = await factory.WithDbAsync(db => db.Roles.Where(r => r.Code == RoleCatalog.TldOperator).Select(r => r.Id).SingleAsync());
        var email = $"nv{Guid.NewGuid():N}"[..14] + "@tld.vn";

        var created = await manager.Client.PostAsJsonAsync("/api/admin/users/staff", new
        {
            fullName = "Nguyễn Văn Vận Hành", email, department = "Ban CSKH", position = "Chuyên viên", roleIds = new[] { operatorRole },
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = (await created.ReadEnvelopeAsync()).Data;
        var temporary = result.GetProperty("temporaryPassword").GetString()!;
        result.GetProperty("sentTo").GetString().Should().Be(email);
        await factory.DispatchOutboxAsync();
        factory.Emails.Sent.Should().Contain(m => m.To == email && m.Html.Contains(temporary));

        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { identifier = email, password = temporary });
        login.StatusCode.Should().Be(HttpStatusCode.OK, await login.Content.ReadAsStringAsync());
        (await login.ReadEnvelopeAsync()).Data.GetProperty("user").GetProperty("mustChangePassword").GetBoolean().Should().BeTrue();
        var listed = (await (await manager.Client.GetAsync($"/api/admin/users?q={email}")).ReadEnvelopeAsync()).Data.GetProperty("items")[0];
        listed.GetProperty("department").GetString().Should().Be("Ban CSKH");
        listed.GetProperty("position").GetString().Should().Be("Chuyên viên");

        (await manager.Client.PostAsJsonAsync("/api/admin/users/staff", new { fullName = "Trùng", email, roleIds = new[] { operatorRole } }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Roles_cannot_be_self_assigned_and_full_access_needs_full_access()
    {
        var manager = await factory.CreateUserAsync(Permissions.UserAssignRole);
        var target = await factory.CreateUserAsync();
        var superAdmin = await factory.WithDbAsync(db => db.Roles.Where(r => r.Code == RoleCatalog.SuperAdmin).Select(r => r.Id).SingleAsync());
        var tldAdmin = await factory.WithDbAsync(db => db.Roles.Where(r => r.Code == RoleCatalog.TldAdmin).Select(r => r.Id).SingleAsync());

        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{manager.Id}/roles", new { roleIds = new[] { tldAdmin } }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "không tự gán vai trò cho mình");
        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{target.Id}/roles", new { roleIds = new[] { superAdmin } }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden, "vai trò toàn quyền chỉ do Quản trị cao nhất gán");
        (await manager.Client.PutAsJsonAsync($"/api/admin/users/{target.Id}/roles", new { roleIds = new[] { tldAdmin } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed class FakeCaptcha : ICaptchaVerifier
    {
        public const string Valid = "captcha-ok";
        public Task<CaptchaConfig> GetConfigAsync(CancellationToken ct = default) => Task.FromResult(new CaptchaConfig("turnstile", "test-site-key"));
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

    // Phase 17 item 33: the buyer's web changes an expired password and goes on in the same session (refresh, no new sign-in)
    [Fact]
    public async Task Expired_member_password_is_gated_and_after_the_change_a_refresh_frees_the_same_session()
    {
        var key = ParameterKeys.SecurityPasswordMaxAgeDaysMember;
        var parameters = factory.Services.GetRequiredService<ISystemParameters>();
        var old = await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).Select(p => p.Value).SingleAsync());
        try
        {
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, "90")));
            parameters.Invalidate(key);
            var member = await factory.CreateUserAsync();
            await factory.WithDbAsync(db => db.Users.Where(u => u.Id == member.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordChangedAt, DateTimeOffset.UtcNow.AddDays(-120))));

            var expired = await factory.LoginAsync(member.Phone, ApiFactory.DefaultPassword);
            var client = factory.Authorized(expired.AccessToken);
            var blocked = await client.GetAsync("/api/orders");
            var me = await client.GetAsync("/api/account/me");
            var change = await client.PutAsJsonAsync("/api/account/password",
                new { currentPassword = ApiFactory.DefaultPassword, newPassword = "DoiMoi2027y" });
            var refreshed = await factory.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = expired.RefreshToken });
            var session = (await refreshed.ReadEnvelopeAsync<LoginData>()).Data!;
            var allowed = await factory.Authorized(session.AccessToken).GetAsync("/api/orders");

            expired.User.MustChangePassword.Should().BeTrue();
            blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            me.StatusCode.Should().Be(HttpStatusCode.OK, "the gate screen reads /account/me to say why");
            (await me.Content.ReadAsStringAsync()).Should().Contain("\"passwordExpiry\":{");
            change.StatusCode.Should().Be(HttpStatusCode.OK);
            refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
            session.User.MustChangePassword.Should().BeFalse();
            allowed.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, old)));
            parameters.Invalidate(key);
        }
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

    // Phase 17 item 34: the policy screen names the two settings in the words of HSMT 3.2.3 mục 1.3 c) and d)
    [Fact]
    public async Task Password_age_settings_are_named_as_in_the_tender_1_3c_and_1_3d()
    {
        var admin = await factory.CreateUserAsync(Permissions.SystemParameterView);
        var list = (await (await admin.Client.GetAsync("/api/admin/system-parameters")).ReadEnvelopeAsync()).Data;
        string NameOf(string key) => list.EnumerateArray().Single(p => p.GetProperty("key").GetString() == key).GetProperty("name").GetString()!;

        NameOf(ParameterKeys.SecurityPasswordExpiryWarnDays).Should().StartWith("Thời gian yêu cầu thay đổi mật khẩu");
        NameOf(ParameterKeys.SecurityPasswordMaxAgeDaysStaff).Should().StartWith("Thời gian mật khẩu hợp lệ");
        NameOf(ParameterKeys.SecurityPasswordMaxAgeDaysMember).Should().StartWith("Thời gian mật khẩu hợp lệ");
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
