using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Promo;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Phase 16 B: per-person limits of UC53 orders (bought for a member by a union officer) count for the member (L250).</summary>
[Collection(ApiCollection.Name)]
public class ProxyLimitTests(ApiFactory factory)
{
    private const string Product = "Hộp Bánh Giới Hạn Mua Hộ";

    private async Task<Guid> OrgAsync() => await factory.WithDbAsync(async db =>
    {
        var org = new UnionOrganization($"CD{Guid.NewGuid():N}"[..12].ToUpperInvariant(), $"Công đoàn mua hộ {Guid.NewGuid():N}"[..30],
            UnionLevel.Grassroots, null, "01");
        db.UnionOrganizations.Add(org);
        await db.SaveChangesAsync();
        return org.Id;
    });

    private async Task<TestUser> MemberAsync(Guid orgId, bool officer = false)
    {
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            var p = new MemberProfile(user.Id, MemberSource.Imported);
            p.SetUnion(orgId, "01", null);
            p.SetUnionOfficer(officer);
            db.MemberProfiles.Add(p);
            return await db.SaveChangesAsync();
        });
        return user;
    }

    /// <summary>Puts one unit in the payer's cart and places a COD order, for <paramref name="forMember"/> when given.</summary>
    private async Task<HttpResponseMessage> BuyAsync(TestUser payer, TestStore store, Guid? forMember, string? platformVoucher = null)
    {
        // The cart itself refuses a unit past the payer's own limit: that refusal is the answer
        var added = await payer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus[Product], quantity = 1 });
        if (added.StatusCode != HttpStatusCode.OK) return added;
        var ward = await factory.WithDbAsync(db => CommerceFixtures.FirstWardAsync(db, "01"));
        var request = new
        {
            addressId = (Guid?)null,
            shops = new[] { new { shopId = store.ShopId, voucherCode = (string?)null, carrierCode = (string?)null, note = (string?)null } },
            platformVoucherCode = platformVoucher, freeshipVoucherCode = (string?)null, useCoins = false, paymentMethod = "Cod",
            proxyForUserId = forMember,
            receiver = new { receiverName = "Người nhận thử", phone = "0912 345 678", provinceCode = "01", wardCode = ward, street = "Nhà văn hoá thôn 3" },
        };
        var quote = await payer.Client.PostAsJsonAsync("/api/checkout/quote", request);
        quote.StatusCode.Should().Be(HttpStatusCode.OK, await quote.Content.ReadAsStringAsync());
        var q = (await quote.ReadEnvelopeAsync()).Data;
        // A voucher the payer asked for and the quote turned down: that refusal is the answer
        if (platformVoucher is not null && q.GetProperty("platformDiscount").GetInt64() == 0)
        {
            await factory.WithDbAsync(db => db.CartItems.Where(i => db.Carts.Any(c => c.Id == i.CartId && c.UserId == payer.Id)).ExecuteDeleteAsync());
            return new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(q.ToString()) };
        }
        var msg = new HttpRequestMessage(HttpMethod.Post, "/api/checkout")
        {
            Content = JsonContent.Create(new { checkout = request, expectedGrandTotal = q.GetProperty("grandTotal").GetInt64(), giftTicket = (string?)null }),
        };
        msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var placed = await payer.Client.SendAsync(msg);
        // A refused order leaves the unit in the cart: empty it so the next purchase starts clean
        if (placed.StatusCode != HttpStatusCode.OK)
            await factory.WithDbAsync(db => db.CartItems.Where(i => db.Carts.Any(c => c.Id == i.CartId && c.UserId == payer.Id)).ExecuteDeleteAsync());
        return placed;
    }

    [Fact]
    public async Task A_purchase_limit_counts_for_the_member_bought_for_not_for_the_officer()
    {
        var store = await factory.CreateStoreAsync("01", products: [new(Product, "Bình Giữ Nhiệt", 80_000, 100, "Việt Nam")]);
        await factory.WithDbAsync(db => db.Products.Where(p => p.Id == store.Products[Product]).ExecuteUpdateAsync(u => u.SetProperty(p => p.MaxPerBuyer, 1)));
        var org = await OrgAsync();
        var officer = await MemberAsync(org, officer: true);
        var members = new List<TestUser>();
        for (var i = 0; i < 3; i++) members.Add(await MemberAsync(org));

        // The first member already bought their one unit themselves: the officer cannot buy them another
        (await BuyAsync(members[0], store, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var again = await BuyAsync(officer, store, members[0].Id);
        ((int)again.StatusCode).Should().BeOneOf(400, 409);
        (await again.Content.ReadAsStringAsync()).Should().Contain("Mỗi người mua tối đa 1");

        // One unit for each of two other members: each is their own one unit, the officer is not capped at one in all
        foreach (var m in members.Skip(1))
        {
            var placed = await BuyAsync(officer, store, m.Id);
            placed.StatusCode.Should().Be(HttpStatusCode.OK, await placed.Content.ReadAsStringAsync());
        }
        // ... and the officer still has their own unit to buy for themselves
        (await BuyAsync(officer, store, null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Units_refunded_on_a_completed_order_no_longer_count_against_the_purchase_limit()
    {
        // L251: a partial return / manual refund of a completed order kept counting the units given back
        var store = await factory.CreateStoreAsync("01", products: [new(Product, "Bình Giữ Nhiệt", 80_000, 100, "Việt Nam")]);
        await factory.WithDbAsync(db => db.Products.Where(p => p.Id == store.Products[Product]).ExecuteUpdateAsync(u => u.SetProperty(p => p.MaxPerBuyer, 2)));
        var buyer = await factory.CreateUserAsync();
        (await BuyAsync(buyer, store, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await BuyAsync(buyer, store, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        ((int)(await BuyAsync(buyer, store, null)).StatusCode).Should().BeOneOf(400, 409);

        // One of the two orders is completed, then its unit is refunded by the platform
        await factory.WithDbAsync(async db =>
        {
            var order = await db.Orders.Include(o => o.Items).Where(o => o.BuyerId == buyer.Id).OrderBy(o => o.CreatedAt).FirstAsync();
            await db.Orders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(u => u.SetProperty(o => o.Status, Domain.Sales.OrderStatus.Completed));
            var now = DateTimeOffset.UtcNow;
            var r = Domain.Sales.ReturnRequest.ManualByPlatform(order.Id, buyer.Id, order.ShopId, $"TH{Random.Shared.Next(100000, 999999)}",
                "Sàn hoàn tiền thủ công cho phép thử", true, now);
            r.Items.Add(new Domain.Sales.ReturnItem(r.Id, order.Items[0].Id, 1, 80_000, 0));
            r.SetAmounts(80_000, 0);
            r.MarkRefunded(80_000, 0, now);
            r.Move(Domain.Sales.ReturnStatus.Refunded, Domain.Sales.ReturnParty.Admin, "Hoàn tiền thủ công", now);
            db.ReturnRequests.Add(r);
            return await db.SaveChangesAsync();
        });

        var after = await BuyAsync(buyer, store, null);
        after.StatusCode.Should().Be(HttpStatusCode.OK, await after.Content.ReadAsStringAsync());
        ((int)(await BuyAsync(buyer, store, null)).StatusCode).Should().BeOneOf([400, 409], "two units are held again");
    }

    [Fact]
    public async Task A_once_per_person_voucher_counts_for_the_member_bought_for_not_for_the_officer()
    {
        var store = await factory.CreateStoreAsync("01", products: [new(Product, "Bình Giữ Nhiệt", 80_000, 100, "Việt Nam")]);
        var code = $"MH{store.Marker}".ToUpperInvariant();
        await factory.WithDbAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            var v = new Voucher(VoucherOwner.Platform, null, code, "Giảm mua hộ thử");
            // 5.000 đ off, once per person, on this test's product only
            v.Configure(VoucherType.Amount, 5_000, 0, null, 0, VoucherAudience.Everyone, [], [store.Products[Product]], now.AddMinutes(-5), now.AddDays(1),
                null, 1, false, VoucherChannel.All);
            db.Vouchers.Add(v);
            return await db.SaveChangesAsync();
        });
        var org = await OrgAsync();
        var officer = await MemberAsync(org, officer: true);
        var members = new List<TestUser> { await MemberAsync(org), await MemberAsync(org) };

        // The officer buys for two members with the same code: each member's one use (L259: it was the officer's one use)
        foreach (var m in members)
        {
            var placed = await BuyAsync(officer, store, m.Id, code);
            placed.StatusCode.Should().Be(HttpStatusCode.OK, await placed.Content.ReadAsStringAsync());
        }
        var users = await factory.WithDbAsync(db => db.VoucherUsages.Where(u => db.Vouchers.Any(v => v.Id == u.VoucherId && v.Code == code))
            .Select(u => u.UserId).ToListAsync());
        users.Should().BeEquivalentTo(members.Select(m => m.Id));

        // The first member has used it through the officer: not again on their own; the officer still has theirs
        (await BuyAsync(members[0], store, null, code)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await BuyAsync(officer, store, null, code)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Three_officers_at_once_use_a_members_once_per_person_voucher_once()
    {
        var store = await factory.CreateStoreAsync("01", products: [new(Product, "Bình Giữ Nhiệt", 80_000, 100, "Việt Nam")]);
        var code = $"MS{store.Marker}".ToUpperInvariant();
        await factory.WithDbAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            var v = new Voucher(VoucherOwner.Platform, null, code, "Giảm mua hộ song song");
            v.Configure(VoucherType.Amount, 5_000, 0, null, 0, VoucherAudience.Everyone, [], [store.Products[Product]], now.AddMinutes(-5), now.AddDays(1),
                null, 1, false, VoucherChannel.All);
            db.Vouchers.Add(v);
            return await db.SaveChangesAsync();
        });
        var org = await OrgAsync();
        var member = await MemberAsync(org);
        var officers = new List<TestUser>();
        for (var i = 0; i < 3; i++) officers.Add(await MemberAsync(org, officer: true));

        var results = await Task.WhenAll(officers.Select(o => BuyAsync(o, store, member.Id, code)));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1, "mã chỉ một lượt cho mỗi đoàn viên");
        var uses = await factory.WithDbAsync(db => db.VoucherUsages.CountAsync(u => db.Vouchers.Any(v => v.Id == u.VoucherId && v.Code == code)));
        uses.Should().Be(1);
    }
}
