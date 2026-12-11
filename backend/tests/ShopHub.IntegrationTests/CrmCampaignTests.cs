using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC63 chiến dịch CRM và UC64 landing page.</summary>
[Collection(ApiCollection.Name)]
public class CrmCampaignTests(ApiFactory factory)
{
    private Task<TestUser> CrmAsync() =>
        factory.CreateUserAsync(Permissions.CrmCustomerView, Permissions.CrmCustomerManage, Permissions.MarketingManage);

    private static string Slug() => "lp-" + Guid.NewGuid().ToString("N")[..10];

    private static object Page(string slug, bool active) => new
    {
        name = "Landing Tết thử", slug, isActive = active,
        startAt = DateTimeOffset.UtcNow.AddHours(-1), endAt = DateTimeOffset.UtcNow.AddDays(10),
        blocks = Blocks,
    };

    private static readonly object[] Blocks =
    [
        new { type = "Text", title = "Chào Xuân", body = "Mua sắm Tết cùng Công đoàn" },
        new { type = "Image", imageUrl = "https://cdn.example.vn/tet.webp", link = "/flash-sale" },
        new { type = "Cta", title = "Mua ngay", link = "/voucher" },
    ];

    [Fact]
    public async Task A_landing_page_has_text_image_and_cta_blocks_counts_views_and_previews_before_it_is_switched_on()
    {
        var crm = await CrmAsync();
        var slug = Slug();
        (await crm.Client.PostAsJsonAsync("/api/admin/marketing/campaigns", new
        {
            name = "Sai", slug, isActive = true, startAt = DateTimeOffset.UtcNow, endAt = DateTimeOffset.UtcNow.AddDays(1),
            blocks = new object[] { new { type = "Cta", title = "Thiếu link" } },
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var saved = await crm.Client.PostAsJsonAsync("/api/admin/marketing/campaigns", Page(slug, active: false));
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var id = (await saved.ReadEnvelopeAsync<Guid>()).Data;
        var anonymous = factory.CreateClient();

        (await anonymous.GetAsync($"/api/campaigns/{slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var preview = (await (await anonymous.GetAsync($"/api/campaigns/{slug}?preview={id}")).ReadEnvelopeAsync()).Data;
        var blocks = preview.GetProperty("blocks").EnumerateArray().ToList();
        blocks.Select(b => b.Str("type")).Should().Equal("Text", "Image", "Cta");
        blocks[0].Str("body").Should().Be("Mua sắm Tết cùng Công đoàn");

        (await crm.Client.PostAsJsonAsync("/api/admin/marketing/campaigns", new
        {
            id, name = "Landing Tết thử", slug, isActive = true, startAt = DateTimeOffset.UtcNow.AddHours(-1), endAt = DateTimeOffset.UtcNow.AddDays(10),
            blocks = Blocks,
        })).EnsureSuccessStatusCode();
        (await anonymous.GetAsync($"/api/campaigns/{slug}")).EnsureSuccessStatusCode();
        (await anonymous.GetAsync($"/api/campaigns/{slug}")).EnsureSuccessStatusCode();
        var list = (await (await crm.Client.GetAsync("/api/admin/marketing/campaigns")).ReadEnvelopeAsync()).Data;
        list.EnumerateArray().Single(c => c.Str("id") == id.ToString()).GetProperty("viewCount").GetInt64().Should().Be(2, "previews are not counted");

        (await crm.Client.DeleteAsync($"/api/admin/marketing/campaigns/{id}")).EnsureSuccessStatusCode();
        (await anonymous.GetAsync($"/api/campaigns/{slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_campaign_aimed_at_a_tier_notifies_that_tiers_members_in_the_app_and_nobody_else()
    {
        // UC63 → UC62 (Phase 17 item 31): a tier no nightly ranking reaches; two members in it, one in no tier
        var crm = await CrmAsync();
        var tierId = await factory.WithDbAsync(async db =>
        {
            var t = new ShopHub.Domain.Crm.CustomerTier("T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), "Hạng chiến dịch",
                8_000_000_000_000 + Random.Shared.Next(1_000_000), 0, null, null, "blue", 0, true);
            db.CustomerTiers.Add(t);
            await db.SaveChangesAsync();
            return t.Id;
        });
        var members = new List<TestUser>();
        for (var i = 0; i < 3; i++)
        {
            var user = await factory.CreateUserAsync();
            var inTier = i < 2;
            await factory.WithDbAsync(async db =>
            {
                db.MemberProfiles.Add(new MemberProfile(user.Id, MemberSource.SelfRegistered));
                var p = new ShopHub.Domain.Crm.CustomerProfile(user.Id, ShopHub.Domain.Crm.CustomerSource.Manual, DateTimeOffset.UtcNow);
                if (inTier) p.Rank(0, 0, null, tierId, DateTimeOffset.UtcNow);
                db.CustomerProfiles.Add(p);
                return await db.SaveChangesAsync();
            });
            members.Add(user);
        }
        var audience = new { tierId };
        (await (await crm.Client.PostAsJsonAsync("/api/admin/crm/campaigns/audience-count", audience)).ReadEnvelopeAsync<int>()).Data.Should().Be(2);
        var body = new
        {
            name = $"Chiến dịch hạng {Guid.NewGuid():N}"[..30], goal = "Tri ân", startAt = DateTimeOffset.UtcNow.AddHours(-1), endAt = DateTimeOffset.UtcNow.AddDays(7),
            audience, channels = "InApp", title = "Ưu đãi riêng cho hạng của bạn", message = "Voucher hạng đã có trong kho", landingPageId = (Guid?)null,
        };
        var created = await crm.Client.PostAsJsonAsync("/api/admin/crm/campaigns", body);
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = (await created.ReadEnvelopeAsync<Guid>()).Data;
        (await crm.Client.PostAsJsonAsync($"/api/admin/crm/campaigns/{id}/send", new { at = (DateTimeOffset?)null })).EnsureSuccessStatusCode();
        await factory.DispatchOutboxAsync();
        await factory.DispatchOutboxAsync();

        // Each member reads their own bell: the tier's members have the campaign, the third has not
        foreach (var (m, expected) in members.Select((m, i) => (m, i < 2)))
        {
            var bell = (await (await m.Client.GetAsync("/api/notifications?page=1&pageSize=20")).ReadEnvelopeAsync()).Data.GetProperty("items");
            bell.EnumerateArray().Any(n => n.Str("title") == "Ưu đãi riêng cho hạng của bạn").Should().Be(expected);
        }
        var stats = (await (await crm.Client.GetAsync($"/api/admin/crm/campaigns/{id}")).ReadEnvelopeAsync()).Data.GetProperty("stats");
        stats.GetProperty("recipients").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task A_campaign_reaches_its_target_set_and_counts_opens_and_clicks()
    {
        var crm = await CrmAsync();
        // A fresh status is the target set: two members in it, one outside
        var code = "C" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var statusId = (await (await crm.Client.PostAsJsonAsync("/api/admin/crm/statuses", new { code, name = $"Nhóm {code}", color = "blue", sortOrder = 1, isActive = true }))
            .ReadEnvelopeAsync<Guid>()).Data;
        var members = new List<TestUser>();
        for (var i = 0; i < 3; i++)
        {
            var user = await factory.CreateUserAsync();
            await factory.WithDbAsync(async db =>
            {
                db.MemberProfiles.Add(new MemberProfile(user.Id, MemberSource.SelfRegistered));
                return await db.SaveChangesAsync();
            });
            members.Add(user);
        }
        foreach (var m in members.Take(2))
            (await crm.Client.PutAsJsonAsync($"/api/admin/crm/customers/{m.Id}", new { statusId, tags = Array.Empty<string>() })).EnsureSuccessStatusCode();

        var slug = Slug();
        var pageId = (await (await crm.Client.PostAsJsonAsync("/api/admin/marketing/campaigns", Page(slug, active: true))).ReadEnvelopeAsync<Guid>()).Data;
        var audience = new { statusId };
        (await (await crm.Client.PostAsJsonAsync("/api/admin/crm/campaigns/audience-count", audience)).ReadEnvelopeAsync<int>()).Data.Should().Be(2);

        var body = new
        {
            name = $"Chiến dịch {code}", goal = "Kích cầu Tết", startAt = DateTimeOffset.UtcNow.AddHours(-1), endAt = DateTimeOffset.UtcNow.AddDays(7),
            audience, channels = "InApp, Sms", title = "Chợ Tết đã mở", message = "Hàng Việt giá tốt cho đoàn viên", landingPageId = pageId,
        };
        var created = await crm.Client.PostAsJsonAsync("/api/admin/crm/campaigns", body);
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = (await created.ReadEnvelopeAsync<Guid>()).Data;

        (await crm.Client.PostAsJsonAsync($"/api/admin/crm/campaigns/{id}/send", new { at = (DateTimeOffset?)null })).EnsureSuccessStatusCode();
        await factory.DispatchOutboxAsync();
        await factory.DispatchOutboxAsync();
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/campaigns/{id}", body)).StatusCode.Should().Be(HttpStatusCode.Conflict, "a sent campaign is locked");

        var link = await factory.WithDbAsync(db => db.Notifications.Where(n => n.UserId == members[0].Id && n.RefId == id).Select(n => n.Link).SingleAsync());
        link.Should().Be($"/lp/{slug}?cmp={id}");
        (await factory.WithDbAsync(db => db.Notifications.AnyAsync(n => n.UserId == members[2].Id && n.RefId == id))).Should().BeFalse();
        (await factory.WithDbAsync(db => db.SimulatedSms.AnyAsync(s => s.To == members[1].Phone && s.Content.Contains("Chợ Tết đã mở")))).Should().BeTrue();

        // Member 0 reads the notification and follows the link; a non-recipient's click is ignored
        await factory.WithDbAsync(db => db.Notifications.Where(n => n.UserId == members[0].Id && n.RefId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true)));
        (await members[0].Client.PostAsync($"/api/notifications/campaign-clicks/{id}", null)).EnsureSuccessStatusCode();
        (await members[0].Client.PostAsync($"/api/notifications/campaign-clicks/{id}", null)).EnsureSuccessStatusCode();
        (await members[2].Client.PostAsync($"/api/notifications/campaign-clicks/{id}", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var detail = (await (await crm.Client.GetAsync($"/api/admin/crm/campaigns/{id}")).ReadEnvelopeAsync()).Data;
        detail.Str("status").Should().Be("Sent");
        detail.Str("landingPageSlug").Should().Be(slug);
        var stats = detail.GetProperty("stats");
        stats.GetProperty("recipients").GetInt32().Should().Be(2);
        stats.GetProperty("opened").GetInt32().Should().Be(1);
        stats.GetProperty("clicked").GetInt32().Should().Be(1);

        var found = (await (await crm.Client.GetAsync($"/api/admin/crm/campaigns?q={Uri.EscapeDataString($"chien dich {code}".ToLowerInvariant())}")).ReadEnvelopeAsync()).Data;
        found.GetProperty("totalCount").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task A_scheduled_campaign_waits_for_its_time_and_can_be_cancelled_and_deleted()
    {
        var crm = await CrmAsync();
        var body = new
        {
            name = "Hẹn giờ", startAt = DateTimeOffset.UtcNow, endAt = DateTimeOffset.UtcNow.AddDays(3),
            audience = new { minSpend = 999_999_999_999L }, channels = "Email", title = "Sắp mở bán", message = "Chờ nhé", link = "javascript:alert(1)",
        };
        (await crm.Client.PostAsJsonAsync("/api/admin/crm/campaigns", body)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var id = (await (await crm.Client.PostAsJsonAsync("/api/admin/crm/campaigns", body with { link = "/voucher" })).ReadEnvelopeAsync<Guid>()).Data;
        (await crm.Client.PostAsJsonAsync($"/api/admin/crm/campaigns/{id}/send", new { at = DateTimeOffset.UtcNow.AddHours(2) })).EnsureSuccessStatusCode();
        await factory.DispatchOutboxAsync();
        (await factory.WithDbAsync(db => db.MarketingCampaigns.Where(c => c.Id == id).Select(c => c.Status).SingleAsync()))
            .Should().Be(Domain.Crm.MarketingCampaignStatus.Scheduled);

        (await crm.Client.PostAsync($"/api/admin/crm/campaigns/{id}/cancel", null)).EnsureSuccessStatusCode();
        (await crm.Client.PostAsJsonAsync($"/api/admin/crm/campaigns/{id}/send", new { at = (DateTimeOffset?)null })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await crm.Client.DeleteAsync($"/api/admin/crm/campaigns/{id}")).EnsureSuccessStatusCode();
        (await crm.Client.GetAsync($"/api/admin/crm/campaigns/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
