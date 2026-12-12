using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// HSMT 3.2.5 d (Phase 17 item 37): an OTP request refused as abuse is written to the security log (number masked, once
/// per number and reason in a short window); the SMS monitor of whoever may see it is told at once over SignalR, and the
/// monitor raises an alert when a threshold is crossed.
/// </summary>
[Collection(ApiCollection.Name)]
public class OtpAbuseMonitorTests(ApiFactory factory)
{
    private async Task<string> SetParameterAsync(string key, string value)
    {
        var old = await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).Select(p => p.Value).SingleAsync());
        await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, value)));
        factory.Services.GetRequiredService<ISystemParameters>().Invalidate(key);
        return old;
    }

    private async Task<HubConnection> ConnectAsync(TestUser user, ConcurrentQueue<JsonElement> events)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/realtime"), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(user.AccessToken);
            })
            .Build();
        hub.On<JsonElement>(RealtimeEvents.SmsChanged, e => events.Enqueue(e));
        await hub.StartAsync();
        return hub;
    }

    private Task<List<AuditLog>> AbuseLogsAsync() =>
        factory.WithDbAsync(db => db.AuditLogs.AsNoTracking().Where(a => a.Action == SecurityAuditActions.OtpAbuse).ToListAsync());

    /// <summary>Fills the hour's OTP allowance of the number (codes 10 minutes old, past the resend wait).</summary>
    private async Task<string> ExhaustHourlyLimitAsync()
    {
        var phone = ApiFactory.NewPhone();
        var target = Application.Identity.Identifiers.NormalisePhone(phone)!;
        var perHour = int.Parse(await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.AuthOtpMaxPerHour)
            .Select(p => p.Value).SingleAsync()));
        var at = DateTimeOffset.UtcNow.AddMinutes(-10);
        await factory.WithDbAsync(async db =>
        {
            for (var i = 0; i < perHour; i++)
                db.OtpCodes.Add(new OtpCode(target, OtpPurpose.Register, new string('a', 64), null, at.AddSeconds(-i), at.AddMinutes(5)));
            return await db.SaveChangesAsync();
        });
        return target;
    }

    [Fact]
    public async Task A_refused_otp_burst_is_logged_masked_pushed_to_the_sms_monitor_and_raises_the_alert()
    {
        var monitor = await factory.CreateUserAsync(Permissions.SmsStats);
        var buyer = await factory.CreateUserAsync();
        var monitorEvents = new ConcurrentQueue<JsonElement>();
        var buyerEvents = new ConcurrentQueue<JsonElement>();
        await using var monitorHub = await ConnectAsync(monitor, monitorEvents);
        await using var buyerHub = await ConnectAsync(buyer, buyerEvents);
        var oldThreshold = await SetParameterAsync(ParameterKeys.SmsAlertOtpAbusePerHour, "1");
        try
        {
            var target = await ExhaustHourlyLimitAsync();
            var anon = factory.CreateClient();
            for (var i = 0; i < 3; i++)
                (await anon.PostAsJsonAsync("/api/auth/otp/send", new { target, purpose = "Register" }))
                    .StatusCode.Should().Be(HttpStatusCode.Conflict);

            // One security-log line for the burst, the number masked
            var logs = (await AbuseLogsAsync()).Where(a => a.NewValue!.Contains(Application.Identity.Identifiers.MaskPhone(target))).ToList();
            logs.Should().ContainSingle();
            logs[0].NewValue.Should().Contain("OTP_HOURLY_LIMIT").And.NotContain(target);

            // The monitor is told at once (throttled), the buyer's connection is not
            (await Eventually.TrueAsync(() => monitorEvents.Any(e => e.GetProperty("abuse").GetBoolean()), TimeSpan.FromSeconds(15)))
                .Should().BeTrue("the SMS monitor is told of the abuse");
            buyerEvents.Should().BeEmpty();

            var data = (await (await monitor.Client.GetAsync("/api/admin/sms/monitor")).ReadEnvelopeAsync()).Data;
            data.GetProperty("alerts").EnumerateArray().Select(a => a.GetProperty("code").GetString()).Should().Contain("OTP_ABUSE");
            data.GetProperty("recentAbuse").EnumerateArray()
                .Should().Contain(a => a.GetProperty("target").GetString() == Application.Identity.Identifiers.MaskPhone(target)
                    && a.GetProperty("reason").GetString() == "OTP_HOURLY_LIMIT");
        }
        finally
        {
            await SetParameterAsync(ParameterKeys.SmsAlertOtpAbusePerHour, oldThreshold);
        }
    }

    [Fact]
    public async Task Waiting_out_the_resend_delay_is_not_abuse()
    {
        var phone = ApiFactory.NewPhone();
        var target = Application.Identity.Identifiers.NormalisePhone(phone)!;
        var anon = factory.CreateClient();
        (await anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await anon.PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await AbuseLogsAsync()).Should().NotContain(a => a.NewValue!.Contains(Application.Identity.Identifiers.MaskPhone(target)));
    }
}
