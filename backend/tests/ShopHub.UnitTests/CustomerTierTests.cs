using FluentAssertions;
using ShopHub.Domain.Crm;

namespace ShopHub.UnitTests;

/// <summary>UC62: a customer gets the most demanding tier whose spend AND order conditions they meet.</summary>
public class CustomerTierTests
{
    private static readonly CustomerTier Member = new("TV", "Thành viên", 0, 1, null, null, "default", 1, true);
    private static readonly CustomerTier Silver = new("BAC", "Bạc", 1_000_000, 2, null, null, "cyan", 2, true);
    private static readonly CustomerTier Gold = new("VANG", "Vàng", 3_000_000, 5, null, null, "gold", 3, true);
    private static readonly CustomerTier Off = new("OFF", "Ngừng", 0, 0, null, null, "default", 4, false);
    private static readonly CustomerTier[] All = [Member, Silver, Gold, Off];

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(500_000, 1, "TV")]
    [InlineData(5_000_000, 1, "TV")]      // spend alone is not enough
    [InlineData(1_000_000, 2, "BAC")]
    [InlineData(3_000_000, 4, "BAC")]     // gold needs 5 orders
    [InlineData(3_000_000, 5, "VANG")]
    public void Highest_reached_tier_wins(long spend, int orders, string? expected) =>
        CustomerTier.For(All, spend, orders)?.Code.Should().Be(expected);

    [Fact]
    public void Inactive_tiers_are_never_given() => CustomerTier.For([Off], 0, 0).Should().BeNull();

    [Fact]
    public void Rank_reports_a_tier_change_and_keeps_the_date_while_it_stays()
    {
        var now = DateTimeOffset.UtcNow;
        var p = new CustomerProfile(Guid.NewGuid(), CustomerSource.Market, now);
        p.Rank(1_000_000, 2, now, Silver.Id, now).Should().BeTrue();
        p.TierSince.Should().Be(now);
        p.Rank(1_200_000, 3, now, Silver.Id, now.AddDays(1)).Should().BeFalse();
        p.TierSince.Should().Be(now);
        p.TotalSpend.Should().Be(1_200_000);
        p.Rank(0, 0, null, null, now.AddDays(2)).Should().BeTrue();
        p.TierSince.Should().BeNull();
    }

    [Fact]
    public void Annotate_trims_dedupes_and_caps_tags()
    {
        var p = new CustomerProfile(Guid.NewGuid(), CustomerSource.Manual, DateTimeOffset.UtcNow);
        p.Annotate("  ghi chú ", [" vip", "VIP", "", "tet", .. Enumerable.Range(0, 30).Select(i => $"t{i}")], DateTimeOffset.UtcNow);
        p.Note.Should().Be("ghi chú");
        p.Tags.Should().HaveCount(20).And.StartWith(["vip", "tet"]);
    }

    [Fact]
    public void Unknown_colours_fall_back_to_default() =>
        new CustomerStatus("X", "X", "#ff0000", null, 0, true).Color.Should().Be("default");
}
