using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// ATTT 2.1 on the server (Phase 17 item 35): a session that has sent no request for SECURITY.IDLE_TIMEOUT_MINUTES is
/// closed — its access token and its refresh token stop working — even when the page that would have counted the idle
/// time is gone (closed tab, killed app). A refresh is not activity; a biometric unlock on the phone re-authenticates.
/// </summary>
[Collection(ApiCollection.Name)]
public class SessionIdleTimeoutTests(ApiFactory factory)
{
    private Task AgeSessionAsync(Guid userId, TimeSpan idle) =>
        factory.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.LastActivityAt, DateTimeOffset.UtcNow - idle)));

    private Task<HttpResponseMessage> RefreshAsync(string token, bool reauthenticated = false) =>
        factory.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = token, reauthenticated });

    [Fact]
    public async Task A_session_idle_past_the_policy_is_closed_for_the_refresh_and_the_access_token()
    {
        var user = await factory.CreateUserAsync();
        await AgeSessionAsync(user.Id, TimeSpan.FromMinutes(31));

        var refresh = await RefreshAsync(user.RefreshToken);
        var access = await user.Client.GetAsync("/api/account/me");

        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var body = await refresh.Content.ReadAsStringAsync();
        body.Should().Contain("không thao tác").And.Contain("\"reason\":\"SESSION_IDLE_TIMEOUT\"");
        access.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.WithDbAsync(db => db.RefreshTokens.AnyAsync(t => t.UserId == user.Id && t.RevokeReason == RevokeReasons.IdleTimeout)))
            .Should().BeTrue();
        (await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == user.Id && a.Action == SecurityAuditActions.SessionIdleTimeout)))
            .Should().BeTrue("ATTT 3.1: the closed session is in the security log");
    }

    [Fact]
    public async Task A_request_counts_as_activity_and_a_refresh_does_not()
    {
        var user = await factory.CreateUserAsync();
        await AgeSessionAsync(user.Id, TimeSpan.FromMinutes(20));

        // The refresh alone keeps the old activity time
        var first = (await (await RefreshAsync(user.RefreshToken)).ReadEnvelopeAsync<LoginData>()).Data!;
        var afterRefresh = await factory.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .Select(t => t.LastActivityAt).SingleAsync());
        afterRefresh.Should().BeCloseTo(DateTimeOffset.UtcNow.AddMinutes(-20), TimeSpan.FromMinutes(1));

        // A request with the new access token moves it to now
        (await factory.Authorized(first.AccessToken).GetAsync("/api/account/me")).StatusCode.Should().Be(HttpStatusCode.OK);
        var afterRequest = await factory.WithDbAsync(db => db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .Select(t => t.LastActivityAt).SingleAsync());
        afterRequest.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        (await RefreshAsync(first.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_biometric_unlock_re_authenticates_an_idle_session_and_is_logged()
    {
        var user = await factory.CreateUserAsync();
        await AgeSessionAsync(user.Id, TimeSpan.FromHours(3));

        var unlocked = await RefreshAsync(user.RefreshToken, reauthenticated: true);

        unlocked.StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.UserId == user.Id && a.Action == SecurityAuditActions.SessionReauthenticated)))
            .Should().BeTrue();
    }

    [Fact]
    public async Task No_idle_limit_when_the_policy_is_zero()
    {
        var key = ParameterKeys.SecurityIdleTimeoutMinutes;
        var parameters = factory.Services.GetRequiredService<ISystemParameters>();
        var old = await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).Select(p => p.Value).SingleAsync());
        try
        {
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, "0")));
            parameters.Invalidate(key);
            var user = await factory.CreateUserAsync();
            await AgeSessionAsync(user.Id, TimeSpan.FromDays(2));

            (await RefreshAsync(user.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, old)));
            parameters.Invalidate(key);
        }
    }
}
