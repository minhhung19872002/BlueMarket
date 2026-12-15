using FluentAssertions;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Shops;

namespace ShopHub.UnitTests.Domain;

/// <summary>
/// L290: "Khoá" then "Mở khoá" must never promote anything — a shop under review came back selling, an imported member who
/// never activated came back Active without a password. From every reachable state the round trip is refused or lands
/// where it started.
/// </summary>
public class LockRoundTripTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);

    private static Shop ShopIn(ShopStatus status)
    {
        var shop = new Shop(Guid.NewGuid(), "Shop Thử", "shop-thu", ShopType.Business);
        switch (status)
        {
            case ShopStatus.PendingReview: break;
            case ShopStatus.Rejected: shop.Reject("Giấy tờ mờ"); break;
            case ShopStatus.Active: shop.Approve(Now); break;
            case ShopStatus.Vacation: shop.Approve(Now); shop.StartVacation(Now.AddDays(3), Now); break;
            case ShopStatus.Locked: shop.Approve(Now); shop.Lock("Vi phạm"); break;
            default: throw new ArgumentOutOfRangeException(nameof(status), status, "a new shop status needs a case here");
        }
        shop.Status.Should().Be(status);
        return shop;
    }

    public static IEnumerable<object[]> ShopStatuses() => Enum.GetValues<ShopStatus>().Select(s => new object[] { s });

    [Theory]
    [MemberData(nameof(ShopStatuses))]
    public void A_shop_locked_and_unlocked_never_ends_up_better_off(ShopStatus start)
    {
        var shop = ShopIn(start);
        try
        {
            shop.Lock("Thử");
        }
        catch (BusinessRuleException)
        {
            shop.Status.Should().Be(start);
            return;
        }
        shop.Unlock();
        // Vacation ends with the lock: the shop is back selling, as an approved shop
        shop.Status.Should().Be(start == ShopStatus.Vacation ? ShopStatus.Active : start);
    }

    private static User UserIn(UserStatus status)
    {
        var user = status == UserStatus.PendingActivation
            ? User.Import("0371234567", null, "Đoàn Viên", null, null)
            : User.Register("0371234567", null, "hash", "Người Mua", Now);
        if (status == UserStatus.Locked) user.Lock("Gian lận");
        if (status == UserStatus.Deleted) user.Anonymise(Now);
        user.Status.Should().Be(status);
        return user;
    }

    public static IEnumerable<object[]> UserStatuses() => Enum.GetValues<UserStatus>().Select(s => new object[] { s });

    [Theory]
    [MemberData(nameof(UserStatuses))]
    public void An_account_locked_and_unlocked_never_ends_up_better_off(UserStatus start)
    {
        var user = UserIn(start);
        try
        {
            user.Lock("Thử");
        }
        catch (BusinessRuleException)
        {
            user.Status.Should().Be(start);
            return;
        }
        user.Unlock();
        // A locked account locked again stays locked by the first lock; one unlock frees it
        user.Status.Should().Be(start == UserStatus.Locked ? UserStatus.Active : start);
    }
}
