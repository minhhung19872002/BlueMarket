using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// HSMT 3.2.5 d (Phase 17 item 36): the OTP captcha is configured on the "Khoá bí mật" screen (provider, site key,
/// secret — no redeploy), and the launch checklist is red while it is off.
/// </summary>
[Collection(ApiCollection.Name)]
public class CaptchaSettingsTests(ApiFactory factory)
{
    private static JsonElement Item(JsonElement data, string id) =>
        data.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetString() == id);

    [Fact]
    public async Task The_captcha_typed_on_the_secrets_screen_guards_the_otp_and_turns_the_launch_check_green()
    {
        var admin = await factory.CreateUserAsync(Permissions.SecurityManage, Permissions.SystemParameterView);
        var anon = factory.CreateClient();
        var otpAfter = await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.SecurityOtpCaptchaAfter)
            .Select(p => p.Value).SingleAsync());
        try
        {
            var off = (await (await admin.Client.GetAsync("/api/admin/launch-checklist")).ReadEnvelopeAsync()).Data;
            Item(off, "captcha").GetProperty("status").GetString().Should().Be("Fail");
            Item(off, "captcha").GetProperty("blocking").GetBoolean().Should().BeTrue();

            (await admin.Client.PutAsJsonAsync("/api/admin/security/secrets/CAPTCHA.PROVIDER", new { value = "hcaptcha-gia" }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest, "only Turnstile or reCAPTCHA");
            foreach (var (key, value) in new[] { ("CAPTCHA.PROVIDER", "turnstile"), ("CAPTCHA.SITE_KEY", "0x4AAAAAAAsitekey"), ("CAPTCHA.SECRET", "0x4AAAAAAAsecret") })
                (await admin.Client.PutAsJsonAsync($"/api/admin/security/secrets/{key}", new { value })).StatusCode.Should().Be(HttpStatusCode.OK, key);

            var config = (await (await anon.GetAsync("/api/app/config")).ReadEnvelopeAsync()).Data.GetProperty("captcha");
            config.GetProperty("provider").GetString().Should().Be("turnstile");
            config.GetProperty("siteKey").GetString().Should().Be("0x4AAAAAAAsitekey");

            // Every OTP request now needs the captcha answer
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.SecurityOtpCaptchaAfter)
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, "0")));
            factory.Services.GetRequiredService<ISystemParameters>().Invalidate(ParameterKeys.SecurityOtpCaptchaAfter);
            var otp = await anon.PostAsJsonAsync("/api/auth/otp/send", new { target = ApiFactory.NewPhone(), purpose = "Register" });
            otp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await otp.Content.ReadAsStringAsync()).Should().Contain("\"captchaRequired\":true").And.Contain("0x4AAAAAAAsitekey");

            var on = (await (await admin.Client.GetAsync("/api/admin/launch-checklist")).ReadEnvelopeAsync()).Data;
            Item(on, "captcha").GetProperty("status").GetString().Should().Be("Pass");
        }
        finally
        {
            foreach (var key in new[] { "CAPTCHA.PROVIDER", "CAPTCHA.SITE_KEY", "CAPTCHA.SECRET" })
                await admin.Client.DeleteAsync($"/api/admin/security/secrets/{key}");
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.SecurityOtpCaptchaAfter)
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, otpAfter)));
            factory.Services.GetRequiredService<ISystemParameters>().Invalidate(ParameterKeys.SecurityOtpCaptchaAfter);
        }

        // Cleared: back to no captcha
        var cleared = (await (await anon.GetAsync("/api/app/config")).ReadEnvelopeAsync()).Data.GetProperty("captcha");
        cleared.GetProperty("provider").GetString().Should().Be("none");
    }
}
