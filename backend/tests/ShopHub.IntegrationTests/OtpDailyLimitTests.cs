using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Common;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Phase 16 B3: the OTP "per day" limit is the Vietnam calendar day, not a rolling 24 hours (L252).</summary>
[Collection(ApiCollection.Name)]
public class OtpDailyLimitTests(ApiFactory factory)
{
    [Fact]
    public async Task Codes_of_yesterday_do_not_count_against_todays_otp_limit()
    {
        var phone = ApiFactory.NewPhone();
        var target = Application.Identity.Identifiers.NormalisePhone(phone)!;
        var perDay = await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.AuthOtpMaxPerDay)
            .Select(p => p.Value).SingleAsync());
        var now = DateTimeOffset.UtcNow;
        // Yesterday in Vietnam, inside the last 24 hours and outside the last hour (so only the day limit can refuse)
        var yesterday = VietnamTime.ToLocal(now).Hour < 23 ? now.AddHours(-23) : VietnamTime.StartOf(VietnamTime.Today(now)).AddMinutes(-1);
        VietnamTime.Today(yesterday).Should().BeBefore(VietnamTime.Today(now));
        await factory.WithDbAsync(async db =>
        {
            for (var i = 0; i < int.Parse(perDay); i++)
                db.OtpCodes.Add(new OtpCode(target, OtpPurpose.Register, new string('a', 64), null, yesterday.AddSeconds(-i), yesterday.AddMinutes(5)));
            return await db.SaveChangesAsync();
        });

        var sent = await factory.CreateClient().PostAsJsonAsync("/api/auth/otp/send", new { target = phone, purpose = "Register" });
        sent.StatusCode.Should().Be(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
    }
}
