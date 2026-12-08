using FluentAssertions;
using ShopHub.Application.Features.Gift;
using ShopHub.Domain.Common;
using ShopHub.Domain.Gift;

namespace ShopHub.UnitTests;

public class GiftVoucherTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid ShopA = Guid.NewGuid();
    private static readonly Guid ShopB = Guid.NewGuid();

    private static GiftFunds Funds(string code, long balance, int days, params Guid[] shops) =>
        new(Guid.NewGuid(), code, balance, Now.AddDays(days), shops);

    [Fact]
    public void Codes_are_well_formed_unique_and_catch_typos()
    {
        var codes = Enumerable.Range(0, 2_000).Select(_ => GiftCodes.New()).ToList();
        codes.Should().OnlyHaveUniqueItems();
        codes.Should().OnlyContain(c => c.Length == GiftVoucher.CodeLength && c.StartsWith("CD") && GiftCodes.IsValid(c));
        foreach (var code in codes.Take(200))
        {
            // Any single changed character is caught
            var i = 2 + Random.Shared.Next(code.Length - 2);
            var other = GiftCodes.Alphabet.First(ch => ch != code[i]);
            GiftCodes.IsValid(code[..i] + other + code[(i + 1)..]).Should().BeFalse();
        }
        GiftCodes.IsValid(null).Should().BeFalse();
        GiftCodes.IsValid("CD0000000000000O").Should().BeFalse();
        GiftCodes.Mask("CDABCDEFGHJKLMNP").Should().Be("CDAB••••••••LMNP");
    }

    [Fact]
    public void Allocation_spends_restricted_and_soonest_expiring_vouchers_first()
    {
        var broad = Funds("B", 100_000, 30);
        var onlyA = Funds("A", 60_000, 60, ShopA);
        var soon = Funds("S", 30_000, 5);
        var result = GiftAllocator.Allocate([broad, onlyA, soon], [new GiftNeed(ShopA, 80_000), new GiftNeed(ShopB, 90_000)]);
        result.Uncovered.Should().Be(0);
        result.Covered.Should().Be(170_000);
        // Shop B can only use the broad ones, so it goes first (soonest expiring first); shop A then uses its own voucher first
        result.Takes.Where(t => t.ShopId == ShopB).Select(t => (t.VoucherId, t.Amount)).Should()
            .Equal((soon.VoucherId, 30_000L), (broad.VoucherId, 60_000L));
        result.Takes.Where(t => t.ShopId == ShopA).Select(t => (t.VoucherId, t.Amount)).Should()
            .Equal((onlyA.VoucherId, 60_000L), (broad.VoucherId, 20_000L));
        result.Takes.Where(t => t.VoucherId == broad.VoucherId).Sum(t => t.Amount).Should().BeLessThanOrEqualTo(100_000);
    }

    [Fact]
    public void Allocation_reports_what_cannot_be_covered()
    {
        var onlyA = Funds("A", 50_000, 10, ShopA);
        var result = GiftAllocator.Allocate([onlyA], [new GiftNeed(ShopA, 30_000), new GiftNeed(ShopB, 40_000)]);
        result.Covered.Should().Be(30_000);
        result.Uncovered.Should().Be(40_000);
        GiftAllocator.Allocate([], [new GiftNeed(ShopA, 1)]).Uncovered.Should().Be(1);
    }

    [Fact]
    public void Single_use_voucher_is_spent_whole_and_refunds_extend_expired_ones()
    {
        var v = new GiftVoucher(Guid.NewGuid(), GiftCodes.New(), Guid.NewGuid(), 200_000, Now.AddDays(1), Now);
        v.Spend(50_000, multiUse: false, Now).Should().Be(50_000);
        v.Balance.Should().Be(0);
        v.Status.Should().Be(GiftVoucherStatus.Used);
        v.Invoking(x => x.Spend(1, true, Now)).Should().Throw<BusinessRuleException>();

        var later = Now.AddDays(3);
        v.Refund(50_000, graceDays: 7, later);
        v.Balance.Should().Be(50_000);
        v.Status.Should().Be(GiftVoucherStatus.Active);
        v.ExpiresAt.Should().Be(later.AddDays(7));

        var multi = new GiftVoucher(Guid.NewGuid(), GiftCodes.New(), Guid.NewGuid(), 100_000, Now.AddDays(1), Now);
        multi.Spend(40_000, true, Now);
        multi.Balance.Should().Be(60_000);
        multi.Invoking(x => x.Spend(70_000, true, Now)).Should().Throw<BusinessRuleException>();
        multi.Refund(500_000, 7, Now);
        multi.Balance.Should().Be(100_000, "a refund never lifts a voucher above its face value");
        multi.Revoke(Now);
        multi.IsUsable(Now).Should().BeFalse();
    }

    [Fact]
    public void Issued_batch_only_changes_name_description_and_extension()
    {
        var b = new GiftVoucherBatch("PQT2701-0001", Now);
        b.Edit("Quà Tết", null, 500_000, Now, Now.AddDays(30), true, [], false, Now);
        b.RecordIssue(10, Guid.NewGuid(), Now);
        b.IssuedValue.Should().Be(5_000_000);
        b.Invoking(x => x.Edit("Quà Tết", null, 600_000, Now, Now.AddDays(30), true, [], false, Now)).Should().Throw<BusinessRuleException>();
        b.Invoking(x => x.Edit("Quà Tết", null, 500_000, Now, Now.AddDays(20), true, [], false, Now)).Should().Throw<BusinessRuleException>();
        b.Edit("Quà Tết 2027", "Gia hạn", 500_000, Now, Now.AddDays(45), true, [], true, Now);
        b.ValidTo.Should().Be(Now.AddDays(45));
        b.AppliesTo(Guid.NewGuid()).Should().BeTrue();
        b.Revoke("Phát nhầm", Now);
        b.Invoking(x => x.RecordIssue(1, Guid.NewGuid(), Now)).Should().Throw<BusinessRuleException>();
    }
}
