using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>SPEC_MOBILE: app config, activation preview (M06), consent (M03), delete by OTP (M12), push token removal, store-review OTP.</summary>
[Collection(ApiCollection.Name)]
public class MobileSupportTests(ApiFactory factory)
{
    private HttpClient Anon => factory.CreateClient();

    private async Task SetParameterAsync(string key, string value)
    {
        await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, value)));
        factory.Services.GetRequiredService<ISystemParameters>().Invalidate();
    }

    private async Task<string> ParameterAsync(string key) =>
        await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).Select(p => p.Value).SingleAsync());

    [Fact]
    public async Task App_config_is_public_and_carries_versions_timeout_rules_and_features()
    {
        var response = await Anon.GetAsync("/api/app/config");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await response.ReadEnvelopeAsync()).Data;
        data.Str("minVersion").Should().MatchRegex(@"^\d+\.\d+");
        data.GetProperty("idleTimeoutMinutes").GetInt32().Should().BeGreaterThan(0);
        data.GetProperty("passwordRules").GetProperty("minLength").GetInt32().Should().BeGreaterThanOrEqualTo(8);
        data.GetProperty("features").EnumerateArray().Select(f => f.GetString()).Should().Contain("chat");
        data.GetProperty("homeBlocks").EnumerateArray().Select(f => f.GetString()).Should().StartWith("banners");
        (await Anon.GetAsync("/api/v1/app/config")).StatusCode.Should().Be(HttpStatusCode.OK, "/api/v1 là bí danh của /api");
    }

    [Fact]
    public async Task Activation_preview_shows_a_masked_name_without_spending_the_ticket()
    {
        var phone = ApiFactory.NewPhone();
        await factory.WithDbAsync(async db =>
        {
            var user = User.Import(phone, null, "Nguyễn Văn Bình An", Gender.Male, new DateOnly(1988, 3, 4));
            db.Users.Add(user);
            db.MemberProfiles.Add(new MemberProfile(user.Id, MemberSource.Imported));
            await db.SaveChangesAsync();
            return user.Id;
        });
        (await Anon.PostAsJsonAsync("/api/auth/activate/preview", new { phone, ticket = "khong-hop-le" }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await Anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Activate" })).EnsureSuccessStatusCode();
        var code = await factory.LatestOtpAsync(phone);
        var verify = await Anon.PostAsJsonAsync("/api/auth/otp/verify", new { target = phone, purpose = "Activate", code });
        var ticket = (await verify.ReadEnvelopeAsync()).Data.Str("ticket");

        var preview = await Anon.PostAsJsonAsync("/api/auth/activate/preview", new { phone, ticket });
        preview.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await preview.ReadEnvelopeAsync()).Data;
        data.Str("maskedName").Should().Be("Nguyễn V*** B*** A");
        data.Str("maskedPhone").Should().Contain("***");

        (await Anon.PostAsJsonAsync("/api/auth/activate", new { phone, ticket, password = "Matkhau123", acceptTerms = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK, "xem trước không tiêu vé");
    }

    [Fact]
    public async Task A_new_policy_version_must_be_accepted_again()
    {
        var phone = ApiFactory.NewPhone();
        var login = await factory.RegisterAsync(phone);
        var client = factory.Authorized(login.AccessToken);
        (await (await client.GetAsync("/api/account/consents")).ReadEnvelopeAsync()).Data.GetProperty("accepted").GetBoolean().Should().BeTrue();

        var old = await ParameterAsync(ParameterKeys.AccountPrivacyPolicyVersion);
        await SetParameterAsync(ParameterKeys.AccountPrivacyPolicyVersion, "2099.9");
        try
        {
            (await (await client.GetAsync("/api/account/consents")).ReadEnvelopeAsync()).Data.GetProperty("accepted").GetBoolean().Should().BeFalse();
            var accept = await client.PostAsJsonAsync("/api/account/consents", new { });
            accept.StatusCode.Should().Be(HttpStatusCode.OK);
            (await accept.ReadEnvelopeAsync()).Data.GetProperty("accepted").GetBoolean().Should().BeTrue();
            (await client.PostAsJsonAsync("/api/account/consents", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await factory.WithDbAsync(db => db.ConsentRecords.CountAsync(c => c.UserId == login.User.Id && c.PolicyVersion == "2099.9")))
                .Should().Be(1, "đồng ý lại lần hai không ghi thêm bản ghi");
        }
        finally
        {
            await SetParameterAsync(ParameterKeys.AccountPrivacyPolicyVersion, old);
        }
    }

    [Fact]
    public async Task The_account_is_deleted_with_an_sms_code_instead_of_the_password()
    {
        // A fresh account (registering would leave this number in its OTP resend cooldown)
        var member = await factory.CreateUserAsync();
        var (phone, client) = (member.Phone, member.Client);

        (await client.PostAsJsonAsync("/api/account/delete", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync("/api/account/delete/otp", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        var code = await factory.LatestOtpAsync(phone);
        var wrong = code == "000000" ? "111111" : "000000";
        (await client.PostAsJsonAsync("/api/account/delete", new { code = wrong })).IsSuccessStatusCode.Should().BeFalse();
        (await client.PostAsJsonAsync("/api/account/delete", new { code })).StatusCode.Should().Be(HttpStatusCode.OK);

        var user = await factory.WithDbAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == member.Id));
        user.Status.Should().Be(UserStatus.Deleted);
        (await client.GetAsync("/api/account/me")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_shop_page_opens_by_id_as_well_as_by_slug()
    {
        var store = await factory.CreateStoreAsync("01");
        var slug = await factory.WithDbAsync(db => db.Shops.Where(x => x.Id == store.ShopId).Select(x => x.Slug).SingleAsync());
        (await Anon.GetAsync($"/api/shops/{slug}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var byId = await Anon.GetAsync($"/api/shops/{store.ShopId}");
        byId.StatusCode.Should().Be(HttpStatusCode.OK);
        (await byId.ReadEnvelopeAsync()).Data.GetProperty("shop").Str("slug").Should().Be(slug);
    }

    [Fact]
    public async Task Sign_out_removes_only_the_callers_push_token()
    {
        var a = await factory.CreateUserAsync();
        var b = await factory.CreateUserAsync();
        var token = $"fcm-{Guid.NewGuid():N}";
        (await a.Client.PostAsJsonAsync("/api/notifications/devices", new { platform = "android", token })).EnsureSuccessStatusCode();

        (await b.Client.PostAsJsonAsync("/api/notifications/devices/remove", new { token })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Token == token))).Should().BeTrue("người khác không gỡ được");
        (await a.Client.PostAsJsonAsync("/api/notifications/devices/remove", new { token })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Token == token))).Should().BeFalse();
    }

    [Fact]
    public async Task A_store_review_number_gets_the_fixed_code_and_no_sms()
    {
        var phone = ApiFactory.NewPhone();
        var security = await factory.ClientWithPermissionsAsync(Permissions.SecurityManage);
        (await security.PutAsJsonAsync($"/api/admin/security/secrets/{SecretKeys.StoreReviewOtp}", new { value = "246810" })).EnsureSuccessStatusCode();
        await SetParameterAsync(ParameterKeys.AuthStoreReviewPhones, $"0999000000, {phone}");
        try
        {
            (await Anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register" })).EnsureSuccessStatusCode();
            await factory.DispatchOutboxAsync();
            (await factory.WithDbAsync(db => db.SimulatedSms.AnyAsync(s => s.To == phone))).Should().BeFalse("không gửi SMS cho số duyệt app");
            (await Anon.PostAsJsonAsync("/api/auth/otp/verify", new { target = phone, purpose = "Register", code = "246810" }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await SetParameterAsync(ParameterKeys.AuthStoreReviewPhones, "");
            await security.DeleteAsync($"/api/admin/security/secrets/{SecretKeys.StoreReviewOtp}");
        }
    }
}
