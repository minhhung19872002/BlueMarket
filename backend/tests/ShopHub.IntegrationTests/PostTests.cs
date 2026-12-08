using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC17–UC19 (platform) and UC36–UC38: posts are written in admin and read, counted and commented on the market.</summary>
[Collection(ApiCollection.Name)]
public class PostTests(ApiFactory factory)
{
    private static object Input(string title, string kind = "News", string status = "Published", DateTimeOffset? publishAt = null,
        bool featured = false, IEnumerable<Guid>? products = null) => new
    {
        kind, title, coverUrl = (string?)null, summary = "Tóm tắt", contentHtml = "<p>Nội dung <script>alert(1)</script>bài</p>",
        authorName = "Ban Tuyên giáo", category = "Tin chương trình", tags = new[] { "chợ tết" }, productIds = products?.ToArray() ?? [],
        status, publishAt, isFeatured = featured, isBanner = false, sortOrder = 0, metaTitle = (string?)null, metaDescription = (string?)null,
        commentsEnabled = true,
    };

    [Fact]
    public async Task Admin_publishes_and_readers_view_and_comment()
    {
        var store = await factory.CreateStoreAsync("01", products: [new("Giỏ Quà Tết", "Đèn Bàn", 150_000, 5, "Việt Nam")]);
        var admin = await factory.ClientWithPermissionsAsync(Permissions.ContentManage);
        var tag = Guid.NewGuid().ToString("N")[..6];
        var anon = factory.CreateClient();

        var created = await admin.PostAsJsonAsync("/api/admin/posts", Input($"Khai mạc Chợ Tết {tag}", featured: true, products: [store.Products["Giỏ Quà Tết"]]));
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        var id = (await created.ReadEnvelopeAsync()).Data.GetGuid();
        var edit = (await (await admin.GetAsync($"/api/admin/posts/{id}")).ReadEnvelopeAsync()).Data;
        var slug = edit.GetProperty("input").GetProperty("slug").GetString()!;
        slug.Should().StartWith("khai-mac-cho-tet-");
        edit.GetProperty("input").GetProperty("contentHtml").GetString().Should().NotContain("script");

        // A draft and a future scheduled post stay off the market
        await admin.PostAsJsonAsync("/api/admin/posts", Input($"Nháp {tag}", status: "Draft"));
        await admin.PostAsJsonAsync("/api/admin/posts", Input($"Hẹn giờ {tag}", status: "Scheduled", publishAt: DateTimeOffset.UtcNow.AddDays(1)));
        var list = (await (await anon.GetAsync($"/api/posts?q={tag}")).ReadEnvelopeAsync()).Data.GetProperty("items").EnumerateArray()
            .Select(p => p.GetProperty("title").GetString()).ToList();
        list.Should().Equal($"Khai mạc Chợ Tết {tag}");
        (await (await anon.GetAsync("/api/posts?featured=true&pageSize=50")).ReadEnvelopeAsync()).Data.GetProperty("items").EnumerateArray()
            .Should().Contain(p => p.GetProperty("id").GetGuid() == id);

        var detail = (await (await anon.GetAsync($"/api/posts/{slug}")).ReadEnvelopeAsync()).Data;
        detail.GetProperty("post").GetProperty("authorName").GetString().Should().Be("Ban Tuyên giáo");
        detail.GetProperty("products").EnumerateArray().Should().ContainSingle();
        (await anon.PostAsync($"/api/posts/{id}/views", null)).EnsureSuccessStatusCode();
        (await anon.PostAsync($"/api/posts/{id}/views", null)).EnsureSuccessStatusCode();

        // Comments: sign-in required; banned words masked; admin hides
        (await anon.PostAsJsonAsync($"/api/posts/{id}/comments", new { body = "hay" })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var reader = await factory.CreateUserAsync();
        var c = (await (await reader.Client.PostAsJsonAsync($"/api/posts/{id}/comments", new { body = "Shop kia lừa đảo" })).ReadEnvelopeAsync()).Data;
        c.GetProperty("body").GetString().Should().Be("Shop kia *** ***");
        var after = (await (await anon.GetAsync($"/api/posts/{slug}")).ReadEnvelopeAsync()).Data.GetProperty("post");
        after.GetProperty("viewCount").GetInt64().Should().Be(2);
        after.GetProperty("commentCount").GetInt32().Should().Be(1);

        var flagged = (await (await admin.GetAsync($"/api/admin/posts/comments?postId={id}&flaggedOnly=true")).ReadEnvelopeAsync()).Data.GetProperty("items");
        flagged.GetArrayLength().Should().Be(1);
        (await admin.PostAsJsonAsync($"/api/admin/posts/comments/{c.GetProperty("id").GetGuid()}", new { hidden = true })).EnsureSuccessStatusCode();
        (await (await anon.GetAsync($"/api/posts/{id}/comments")).ReadEnvelopeAsync()).Data.GetProperty("totalCount").GetInt32().Should().Be(0);
        (await (await anon.GetAsync($"/api/posts/{slug}")).ReadEnvelopeAsync()).Data.GetProperty("post").GetProperty("commentCount").GetInt32().Should().Be(0);

        // Delete: gone from the market
        (await admin.DeleteAsync($"/api/admin/posts/{id}")).EnsureSuccessStatusCode();
        (await anon.GetAsync($"/api/posts/{slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Footer_pages_are_listed_in_order_and_slugs_stay_unique()
    {
        var admin = await factory.ClientWithPermissionsAsync(Permissions.ContentManage);
        var tag = Guid.NewGuid().ToString("N")[..6];
        var a = (await (await admin.PostAsJsonAsync("/api/admin/posts", Input($"Chính sách {tag}", kind: "Footer"))).ReadEnvelopeAsync()).Data.GetGuid();
        var b = (await (await admin.PostAsJsonAsync("/api/admin/posts", Input($"Chính sách {tag}", kind: "Footer"))).ReadEnvelopeAsync()).Data.GetGuid();
        var slugs = new List<string>();
        foreach (var id in new[] { a, b })
            slugs.Add((await (await admin.GetAsync($"/api/admin/posts/{id}")).ReadEnvelopeAsync()).Data.GetProperty("input").GetProperty("slug").GetString()!);
        slugs.Distinct().Should().HaveCount(2);
        var footer = (await (await factory.CreateClient().GetAsync("/api/posts/footer")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Select(p => p.GetProperty("slug").GetString()).ToList();
        footer.Should().Contain(slugs);
        // Footer pages are not news
        (await (await factory.CreateClient().GetAsync($"/api/posts?q={tag}")).ReadEnvelopeAsync()).Data.GetProperty("totalCount").GetInt32().Should().Be(0);
        // A chosen slug that is taken is a conflict
        var taken = Input($"Khác {tag}");
        var dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(System.Text.Json.JsonSerializer.Serialize(taken))!;
        dict["slug"] = slugs[0];
        (await admin.PostAsJsonAsync("/api/admin/posts", dict)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
