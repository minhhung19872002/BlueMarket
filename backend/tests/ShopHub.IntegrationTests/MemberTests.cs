using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC40: đơn vị công đoàn khi đăng ký, kích hoạt tài khoản đã import, xác minh đoàn viên, bản ghi đồng ý DLCN; UC39 đăng nhập bằng mã đoàn viên.</summary>
[Collection(ApiCollection.Name)]
public class MemberTests(ApiFactory factory)
{
    private HttpClient Anon => factory.CreateClient();

    private async Task<(Guid Province, Guid Grassroots)> UnionTreeAsync(HttpClient admin)
    {
        var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var top = await admin.PostAsJsonAsync("/api/admin/union-organizations", new { code = $"TLD{tag}", name = $"Tổng Liên đoàn {tag}", level = "Confederation" });
        top.StatusCode.Should().Be(HttpStatusCode.OK);
        var topId = (await top.ReadEnvelopeAsync()).Data.GetGuid();
        var province = await admin.PostAsJsonAsync("/api/admin/union-organizations",
            new { code = $"LDHN{tag}", name = $"Liên đoàn Lao động Hà Nội {tag}", level = "Provincial", parentId = topId });
        var provinceId = (await province.ReadEnvelopeAsync()).Data.GetGuid();
        var unit = await admin.PostAsJsonAsync("/api/admin/union-organizations",
            new { code = $"CDCS{tag}", name = $"Công đoàn Công ty Điện lực {tag}", level = "Grassroots", parentId = provinceId });
        return (provinceId, (await unit.ReadEnvelopeAsync()).Data.GetGuid());
    }

    private async Task<string> TicketAsync(string phone, string purpose)
    {
        (await Anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose })).EnsureSuccessStatusCode();
        var code = await factory.LatestOtpAsync(phone);
        var verify = await Anon.PostAsJsonAsync("/api/auth/otp/verify", new { target = phone, purpose, code });
        verify.EnsureSuccessStatusCode();
        return (await verify.ReadEnvelopeAsync()).Data.Str("ticket");
    }

    [Fact]
    public async Task Self_registration_records_the_union_unit_consent_and_waits_for_verification()
    {
        var admin = await factory.ClientWithPermissionsAsync(Permissions.MemberManage);
        var (provinceUnit, unit) = await UnionTreeAsync(admin);
        var phone = ApiFactory.NewPhone();
        var memberCode = $"DV{phone[^6..]}";

        // Public picker: children of a node, and search without accents
        var children = await Anon.GetAsync($"/api/union-organizations?parentId={provinceUnit}");
        (await children.ReadEnvelopeAsync()).Data.EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).Should().Contain(unit);
        var search = await Anon.GetAsync($"/api/union-organizations?q=cong ty dien luc");
        (await search.ReadEnvelopeAsync()).Data.EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).Should().Contain(unit);

        var ticket = await TicketAsync(phone, "Register");
        var register = await Anon.PostAsJsonAsync("/api/auth/register", new
        {
            target = phone, ticket, password = "Matkhau123", fullName = "Trần Đoàn Viên", acceptTerms = true,
            member = new { unionOrganizationId = unit, memberCode },
        });
        register.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await register.ReadEnvelopeAsync()).Data.Str("accessToken");
        var me = factory.Authorized(token);

        var membership = (await (await me.GetAsync("/api/account/union-membership")).ReadEnvelopeAsync()).Data;
        membership.Str("verification").Should().Be("Unverified");
        membership.Str("memberCode").Should().Be(memberCode);
        membership.Str("unionPath").Should().Contain("Hà Nội").And.Contain("Điện lực");

        var userId = await factory.WithDbAsync(db => db.Users.Where(u => u.Phone == phone).Select(u => u.Id).SingleAsync());
        (await factory.WithDbAsync(db => db.ConsentRecords.CountAsync(c => c.UserId == userId && c.Purpose == "REGISTER"))).Should().Be(1);

        // UC39: the mã đoàn viên signs in like a username
        (await Anon.PostAsJsonAsync("/api/auth/login", new { identifier = memberCode.ToLowerInvariant(), password = "Matkhau123" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // QTHT verifies; the list masks the phone number
        var list = (await (await admin.GetAsync($"/api/admin/members?unionOrganizationId={unit}&verification=Unverified")).ReadEnvelopeAsync()).Data;
        var row = list.GetProperty("items").EnumerateArray().Single();
        row.Str("phoneMasked").Should().Contain("***");
        var reject = await admin.PostAsJsonAsync("/api/admin/members/verify", new { userIds = new[] { userId }, approve = false });
        reject.StatusCode.Should().Be(HttpStatusCode.BadRequest, "từ chối phải có lý do");
        (await admin.PostAsJsonAsync("/api/admin/members/verify", new { userIds = new[] { userId }, approve = true })).EnsureSuccessStatusCode();
        (await (await me.GetAsync("/api/account/union-membership")).ReadEnvelopeAsync()).Data.Str("verification").Should().Be("Verified");

        // A member code is unique
        var other = await factory.CreateUserAsync();
        var taken = await other.Client.PutAsJsonAsync("/api/account/union-membership", new { unionOrganizationId = unit, memberCode });
        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // A unit with members cannot be deleted; one with children neither
        (await admin.DeleteAsync($"/api/admin/union-organizations/{unit}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.DeleteAsync($"/api/admin/union-organizations/{provinceUnit}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Anon.GetAsync("/api/admin/members")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_imported_member_activates_with_an_sms_code_instead_of_registering()
    {
        var phone = ApiFactory.NewPhone();
        await factory.WithDbAsync(async db =>
        {
            var user = User.Import(phone, null, "Lê Thị Nhập", Gender.Female, new DateOnly(1990, 1, 2));
            db.Users.Add(user);
            db.MemberProfiles.Add(new MemberProfile(user.Id, MemberSource.Imported));
            await db.SaveChangesAsync();
            return user.Id;
        });

        // Cannot sign in yet, and registering the number points to activation
        var login = await Anon.PostAsJsonAsync("/api/auth/login", new { identifier = phone, password = "Matkhau123" });
        login.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await login.ReadEnvelopeAsync()).Message.Should().Contain("chưa được kích hoạt");
        var register = await Anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register" });
        register.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await register.ReadEnvelopeAsync()).Message.Should().Contain("kích hoạt");

        var ticket = await TicketAsync(phone, "Activate");
        var noConsent = await Anon.PostAsJsonAsync("/api/auth/activate", new { phone, ticket, password = "Matkhau123", acceptTerms = false });
        noConsent.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var activate = await Anon.PostAsJsonAsync("/api/auth/activate", new { phone, ticket, password = "Matkhau123", acceptTerms = true });
        activate.StatusCode.Should().Be(HttpStatusCode.OK);

        (await Anon.PostAsJsonAsync("/api/auth/login", new { identifier = phone, password = "Matkhau123" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var again = await Anon.PostAsJsonAsync("/api/auth/activate", new { phone, ticket, password = "Matkhau123", acceptTerms = true });
        again.StatusCode.Should().Be(HttpStatusCode.Conflict, "đã kích hoạt rồi");
        var user = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Phone == phone));
        user.Status.Should().Be(UserStatus.Active);
        (await factory.WithDbAsync(db => db.ConsentRecords.CountAsync(c => c.UserId == user.Id && c.Purpose == "ACTIVATE"))).Should().Be(1);
    }

    [Fact]
    public async Task Activation_code_is_only_sent_to_accounts_waiting_for_activation()
    {
        var active = await factory.CreateUserAsync();
        (await Anon.PostAsJsonAsync("/api/auth/otp/send", new { target = active.Phone, purpose = "Activate" })).EnsureSuccessStatusCode();
        await factory.DispatchOutboxAsync();
        (await factory.WithDbAsync(db => db.SimulatedSms.CountAsync(s => s.To == active.Phone))).Should().Be(0,
            "cùng một câu trả lời nhưng không gửi mã cho tài khoản đã hoạt động");
    }
}
