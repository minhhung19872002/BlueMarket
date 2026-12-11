using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using ShopHub.Application.Common;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.Domain.SystemConfig;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>SPEC 7.2: nhật ký SMS, giám sát, hạn mức OTP, webhook báo cáo trạng thái tin.</summary>
[Collection(ApiCollection.Name)]
public class SmsMonitorTests(ApiFactory factory)
{
    [Fact]
    public async Task Every_sms_is_logged_with_the_code_masked_and_shows_in_the_monitor()
    {
        var phone = ApiFactory.NewPhone();
        await factory.RegisterAsync(phone);
        var code = await factory.LatestOtpAsync(phone);

        var admin = await factory.ClientWithPermissionsAsync(Permissions.SmsMonitor, Permissions.SmsStats);
        var list = (await (await admin.GetAsync($"/api/admin/sms/messages?phone={phone}")).ReadEnvelopeAsync()).Data;
        var item = list.GetProperty("items").EnumerateArray().Single();
        item.Str("purpose").Should().Be("OTP.Register");
        item.Str("purposeLabel").Should().Be("OTP đăng ký");
        item.Str("status").Should().Be("Delivered", "nhà cung cấp giả lập coi như đã tới máy");
        item.Str("content").Should().NotContain(code).And.Contain("******");
        item.Str("phoneMasked").Should().NotBe(phone);
        item.GetProperty("sendLatencyMs").GetInt32().Should().BeGreaterThanOrEqualTo(0);

        var monitor = (await (await admin.GetAsync("/api/admin/sms/monitor")).ReadEnvelopeAsync()).Data;
        monitor.GetProperty("total").GetInt32().Should().BeGreaterThan(0);
        monitor.GetProperty("packageQuota").GetInt64().Should().Be(600_000);
        monitor.GetProperty("byPurpose").EnumerateArray().Select(p => p.Str("purpose")).Should().Contain("OTP.Register");
        monitor.GetProperty("days").GetArrayLength().Should().Be(30);

        // Without the permission
        var plain = await factory.ClientWithPermissionsAsync();
        (await plain.GetAsync("/api/admin/sms/monitor")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // A retried outbox message updates the same row instead of adding one
        var rows = await factory.WithDbAsync(db => db.SmsMessages.CountAsync(s => s.Phone == phone));
        rows.Should().Be(1);
    }

    [Fact]
    public async Task Otp_daily_limit_per_phone()
    {
        var phone = ApiFactory.NewPhone();
        var now = DateTimeOffset.UtcNow;
        // The day is the Vietnamese calendar day: "two hours ago" is yesterday between 00:00 and 02:00 there, so the codes go at the
        // start of today — outside the hourly window unless today is younger than an hour and a quarter
        var dayStart = VietnamTime.StartOf(VietnamTime.Today(now));
        var outsideHour = now - dayStart > TimeSpan.FromMinutes(75);
        await factory.WithDbAsync(db =>
        {
            for (var i = 0; i < 10; i++)
            {
                var at = dayStart.AddMinutes(1 + i);
                db.OtpCodes.Add(new OtpCode(phone, OtpPurpose.Register, new string('a', 64), null, at, at));
            }
            return db.SaveChangesAsync();
        });
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register" });
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        if (outsideHour) (await response.Content.ReadAsStringAsync()).Should().Contain("quá nhiều mã trong ngày");
    }

    [Fact]
    public async Task Delivery_report_webhook_needs_the_token_and_updates_the_message()
    {
        var anon = factory.CreateClient();
        var id = Guid.NewGuid();
        await factory.WithDbAsync(db =>
        {
            var sms = new SmsMessage(id, "esms", ApiFactory.NewPhone(), SmsPurposes.Otp("Login"), "Ma OTP 123456", DateTimeOffset.UtcNow.AddSeconds(-3));
            sms.MarkSent("ESMS-" + id.ToString("N")[..8], delivered: false, DateTimeOffset.UtcNow.AddSeconds(-2));
            db.SmsMessages.Add(sms);
            return db.SaveChangesAsync();
        });
        var report = new { SMSID = "ESMS-" + id.ToString("N")[..8], SendStatus = 5 };

        // No token configured: the webhook does not exist
        (await anon.PostAsJsonAsync("/api/sms/callback/esms?token=x", report)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var security = await factory.ClientWithPermissionsAsync(Permissions.SecurityManage);
        (await security.PutAsJsonAsync($"/api/admin/security/secrets/{SecretKeys.SmsCallbackToken}", new { value = "cb-token-123456" }))
            .EnsureSuccessStatusCode();
        try
        {
            (await anon.PostAsJsonAsync("/api/sms/callback/esms?token=wrong", report)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var ok = await anon.PostAsync("/api/sms/callback/esms?token=cb-token-123456",
                new StringContent(System.Text.Json.JsonSerializer.Serialize(report), Encoding.UTF8, "application/json"));
            ok.StatusCode.Should().Be(HttpStatusCode.OK);
            (await ok.Content.ReadAsStringAsync()).Should().Contain("\"applied\":1");
            var stored = await factory.WithDbAsync(db => db.SmsMessages.AsNoTracking().SingleAsync(s => s.Id == id));
            stored.Status.Should().Be(SmsStatus.Delivered);
            stored.DeliveryLatencyMs.Should().BeGreaterThan(0);
            stored.Content.Should().Be("Ma OTP ******");

            // A late failure report never undoes a delivered message; a form-encoded report by client id works too
            var late = await anon.PostAsync("/api/sms/callback/esms?token=cb-token-123456",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = id.ToString("N"), ["status"] = "failed" }));
            late.StatusCode.Should().Be(HttpStatusCode.OK);
            (await factory.WithDbAsync(db => db.SmsMessages.AsNoTracking().SingleAsync(s => s.Id == id))).Status.Should().Be(SmsStatus.Delivered);
        }
        finally
        {
            await security.DeleteAsync($"/api/admin/security/secrets/{SecretKeys.SmsCallbackToken}");
        }
    }
}
