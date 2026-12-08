using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC29: the signed-in buyer's search history lives on the server, newest first, one entry per keyword (accents ignored).</summary>
[Collection(ApiCollection.Name)]
public class SearchHistoryTests(ApiFactory factory)
{
    private static async Task<List<string>> HistoryAsync(HttpClient c) =>
        (await (await c.GetAsync("/api/account/search-history")).ReadEnvelopeAsync()).Data.EnumerateArray().Select(x => x.GetString()!).ToList();

    [Fact]
    public async Task History_is_kept_per_user_newest_first_and_can_be_cleared()
    {
        var user = await factory.CreateUserAsync();
        var other = await factory.CreateUserAsync();
        (await factory.CreateClient().GetAsync("/api/account/search-history")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await user.Client.PostAsJsonAsync("/api/account/search-history", new { keywords = new[] { "bánh chưng", "  giỏ   quà tết " } })).EnsureSuccessStatusCode();
        (await user.Client.PostAsJsonAsync("/api/account/search-history", new { keywords = new[] { "Banh Chung" } })).EnsureSuccessStatusCode();
        (await HistoryAsync(user.Client)).Should().Equal("Banh Chung", "giỏ quà tết");
        (await HistoryAsync(other.Client)).Should().BeEmpty();

        (await user.Client.PostAsJsonAsync("/api/account/search-history", new { keywords = new[] { new string('a', 101) } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Only the newest 20 are kept
        (await user.Client.PostAsJsonAsync("/api/account/search-history", new { keywords = Enumerable.Range(1, 20).Select(i => $"từ khoá {i}").ToArray() }))
            .EnsureSuccessStatusCode();
        var all = (await (await user.Client.GetAsync("/api/account/search-history?take=50")).ReadEnvelopeAsync()).Data.GetArrayLength();
        all.Should().Be(20);
        (await HistoryAsync(user.Client)).First().Should().Be("từ khoá 20");

        (await user.Client.DeleteAsync("/api/account/search-history?keyword=tu%20khoa%2020")).EnsureSuccessStatusCode();
        (await HistoryAsync(user.Client)).Should().NotContain("từ khoá 20");
        (await user.Client.DeleteAsync("/api/account/search-history")).EnsureSuccessStatusCode();
        (await HistoryAsync(user.Client)).Should().BeEmpty();
    }
}
