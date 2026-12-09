using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Content;
using ShopHub.Domain.Engage;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Promo;
using ShopHub.Domain.Sales;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Backend gaps the mobile app worked around (Q43–Q45): gift notification category + multi-category filter, order tab counts,
/// proxy orders seen by the member (UC53), gift amount of an order, one gift voucher with its history, cancel reasons, typed-in receiver,
/// shop reviews, flash-sale search filter, shop category sort, vouchers of a product, post categories, map coordinates.
/// </summary>
[Collection(ApiCollection.Name)]
public class MobileGapsTests(ApiFactory factory)
{
    private const string Product = "Giỏ Quà Đặt Hộ";
    private const long Price = 100_000;

    private async Task<Guid> OrgAsync(Guid? parentId = null) => await factory.WithDbAsync(async db =>
    {
        var org = new UnionOrganization($"CD{Guid.NewGuid():N}"[..12].ToUpperInvariant(), $"Công đoàn thử {Guid.NewGuid():N}"[..30],
            parentId is null ? UnionLevel.Provincial : UnionLevel.Grassroots, parentId, "01");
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

    private static HttpRequestMessage Place(object request, long total, string? ticket)
    {
        var msg = new HttpRequestMessage(HttpMethod.Post, "/api/checkout")
        {
            Content = JsonContent.Create(new { checkout = request, expectedGrandTotal = total, giftTicket = ticket }),
        };
        msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return msg;
    }

    private async Task SetParameterAsync(string key, string value)
    {
        await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, value)));
        factory.Services.GetRequiredService<ISystemParameters>().Invalidate();
    }

    [Fact]
    public async Task Officer_order_for_a_member_with_a_typed_receiver_shows_in_the_members_orders_read_only()
    {
        var store = await factory.CreateStoreAsync("79", products: [new(Product, "Bình Giữ Nhiệt", Price, 50, "Việt Nam")]);
        var province = await OrgAsync();
        var grassroots = await OrgAsync(province);
        var officer = await MemberAsync(province, officer: true);
        var member = await MemberAsync(grassroots);
        var admin = await factory.ClientWithPermissionsAsync(Permissions.GiftManage, Permissions.GiftView);
        var batch = await admin.PostAsJsonAsync("/api/admin/gift/batches", new
        {
            name = "Quà Tết mua hộ", description = "Phiếu thử", faceValue = 500_000, validFrom = DateTimeOffset.UtcNow.AddMinutes(-5),
            validTo = DateTimeOffset.UtcNow.AddDays(30), multiUse = true, shopIds = (Guid[]?)null, notifySms = false,
        });
        var batchId = Guid.Parse((await batch.ReadEnvelopeAsync()).Data.GetString()!);
        (await admin.PostAsJsonAsync($"/api/admin/gift/batches/{batchId}/issue", new { target = "List", identifiers = new[] { member.Phone } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // Q43: the gift notification has its own category; several categories at once, an unknown one is refused
        var gifts = (await (await member.Client.GetAsync("/api/notifications?category=Gift")).ReadEnvelopeAsync()).Data;
        gifts.GetProperty("items").EnumerateArray().Should().ContainSingle(n => n.Str("category") == "Gift");
        (await (await member.Client.GetAsync("/api/notifications?category=Promotion")).ReadEnvelopeAsync()).Data
            .GetProperty("totalCount").GetInt32().Should().Be(0);
        (await (await member.Client.GetAsync("/api/notifications?category=Order,Gift")).ReadEnvelopeAsync()).Data
            .GetProperty("totalCount").GetInt32().Should().Be(1);
        (await (await member.Client.GetAsync("/api/notifications?category=Order&category=Gift")).ReadEnvelopeAsync()).Data
            .GetProperty("totalCount").GetInt32().Should().Be(1);
        (await member.Client.GetAsync("/api/notifications?category=Khac")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Q45: a receiver typed at checkout, validated like an address (the ward must belong to the province)
        var ward = await factory.WithDbAsync(db => CommerceFixtures.FirstWardAsync(db, "01"));
        var otherWard = await factory.WithDbAsync(db => CommerceFixtures.FirstWardAsync(db, "79"));
        (await officer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus[Product], quantity = 1 })).EnsureSuccessStatusCode();
        object Request(string wardCode, string phone = "0912 345 678") => new
        {
            addressId = (Guid?)null,
            shops = new[] { new { shopId = store.ShopId, voucherCode = (string?)null, carrierCode = (string?)null, note = (string?)null } },
            platformVoucherCode = (string?)null, freeshipVoucherCode = (string?)null, useCoins = false, paymentMethod = "GiftVoucher",
            proxyForUserId = member.Id,
            receiver = new { receiverName = "Chị Lan (nhận hộ)", phone, provinceCode = "01", wardCode, street = "Nhà văn hoá thôn 3" },
        };
        (await officer.Client.PostAsJsonAsync("/api/checkout/quote", Request(otherWard))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await officer.Client.PostAsJsonAsync("/api/checkout/quote", Request(ward, "12"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var quote = (await (await officer.Client.PostAsJsonAsync("/api/checkout/quote", Request(ward))).ReadEnvelopeAsync()).Data;
        quote.GetProperty("canPlace").GetBoolean().Should().BeTrue(quote.GetProperty("problems").ToString());
        quote.GetProperty("address").Str("receiverName").Should().Be("Chị Lan (nhận hộ)");
        quote.GetProperty("address").Str("id").Should().Be(Guid.Empty.ToString());
        var total = quote.GetProperty("grandTotal").GetInt64();

        (await officer.Client.PostAsJsonAsync("/api/account/gift-vouchers/otp", new { forMemberId = member.Id })).EnsureSuccessStatusCode();
        var otp = await factory.LatestOtpAsync(member.Phone);
        var ticket = (await (await officer.Client.PostAsJsonAsync("/api/account/gift-vouchers/otp/verify", new { forMemberId = member.Id, code = otp }))
            .ReadEnvelopeAsync()).Data.Str("ticket");
        var placed = await officer.Client.SendAsync(Place(Request(ward), total, ticket));
        placed.StatusCode.Should().Be(HttpStatusCode.OK, await placed.Content.ReadAsStringAsync());
        var code = (await placed.ReadEnvelopeAsync()).Data.GetProperty("orders")[0].Str("code");
        (await factory.WithDbAsync(db => db.Addresses.CountAsync(a => a.UserId == officer.Id || a.UserId == member.Id))).Should().Be(0,
            "người nhận nhập tay không được lưu vào sổ địa chỉ");

        var memberName = await factory.WithDbAsync(db => db.Users.Where(u => u.Id == member.Id).Select(u => u.FullName).SingleAsync());
        var officerName = await factory.WithDbAsync(db => db.Users.Where(u => u.Id == officer.Id).Select(u => u.FullName).SingleAsync());

        // Officer: proxy label on list and detail, actions as usual, the gift amount actually deducted
        var officerList = (await (await officer.Client.GetAsync("/api/orders")).ReadEnvelopeAsync()).Data.GetProperty("items");
        var mine = officerList.EnumerateArray().Single(o => o.Str("code") == code);
        mine.GetProperty("proxy").Str("forName").Should().Be(memberName);
        mine.GetProperty("proxy").GetProperty("placedForMe").GetBoolean().Should().BeFalse();
        var officerDetail = (await (await officer.Client.GetAsync($"/api/orders/{code}")).ReadEnvelopeAsync()).Data;
        officerDetail.GetProperty("actions").GetProperty("cancel").GetBoolean().Should().BeTrue();
        officerDetail.GetProperty("giftVoucherPaid").GetInt64().Should().Be(total);
        officerDetail.GetProperty("address").Str("receiverName").Should().Be("Chị Lan (nhận hộ)");

        // Q44: the member sees it too, labelled with the officer, without actions; acting on it is still refused
        var memberList = (await (await member.Client.GetAsync("/api/orders?tab=Processing")).ReadEnvelopeAsync()).Data.GetProperty("items");
        var theirs = memberList.EnumerateArray().Single(o => o.Str("code") == code);
        theirs.GetProperty("proxy").Str("placedByName").Should().Be(officerName);
        theirs.GetProperty("proxy").GetProperty("placedForMe").GetBoolean().Should().BeTrue();
        var memberDetail = (await (await member.Client.GetAsync($"/api/orders/{code}")).ReadEnvelopeAsync()).Data;
        memberDetail.GetProperty("actions").EnumerateObject().Should().OnlyContain(a => !a.Value.GetBoolean());
        memberDetail.GetProperty("giftVoucherPaid").GetInt64().Should().Be(total);
        (await member.Client.PostAsJsonAsync($"/api/orders/{code}/cancel", new { reason = "Đổi ý" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var stranger = await factory.CreateUserAsync();
        (await stranger.Client.GetAsync($"/api/orders/{code}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Tab badges count the same orders as the lists
        var counts = (await (await member.Client.GetAsync("/api/orders/counts")).ReadEnvelopeAsync()).Data;
        counts.GetProperty("processing").GetInt32().Should().Be(1);
        counts.GetProperty("all").GetInt32().Should().Be(1);
        counts.GetProperty("shipping").GetInt32().Should().Be(0);
        (await (await stranger.Client.GetAsync("/api/orders/counts")).ReadEnvelopeAsync()).Data.GetProperty("all").GetInt32().Should().Be(0);

        // /union/orders filtered by status on the server
        (await (await officer.Client.GetAsync("/api/union/orders?status=PendingConfirmation&status=ReadyToShip")).ReadEnvelopeAsync()).Data
            .GetProperty("items").EnumerateArray().Select(o => o.Str("code")).Should().Contain(code);
        (await (await officer.Client.GetAsync("/api/union/orders?status=Cancelled")).ReadEnvelopeAsync()).Data
            .GetProperty("totalCount").GetInt32().Should().Be(0);

        // M62: one voucher of the member with its history; nobody else's
        var voucherId = await factory.WithDbAsync(db => db.GiftVouchers.Where(v => v.OwnerUserId == member.Id).Select(v => v.Id).SingleAsync());
        var one = (await (await member.Client.GetAsync($"/api/account/gift-vouchers/{voucherId}")).ReadEnvelopeAsync()).Data;
        one.GetProperty("voucher").GetProperty("balance").GetInt64().Should().Be(500_000 - total);
        var tx = one.GetProperty("transactions")[0];
        tx.Str("orderCode").Should().Be(code);
        tx.GetProperty("placedByOfficer").GetBoolean().Should().BeTrue();
        (await officer.Client.GetAsync($"/api/account/gift-vouchers/{voucherId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Cancel reasons for the cancel sheet
        (await (await officer.Client.GetAsync("/api/orders/cancel-reasons")).ReadEnvelopeAsync()).Data.GetArrayLength().Should().BeGreaterThan(2);
    }

    [Fact]
    public async Task Shop_reviews_flash_sale_filter_category_sort_and_product_vouchers()
    {
        var store = await factory.CreateStoreAsync("01", products:
        [
            new("Đèn Rẻ Gaps", "Đèn Bàn", 50_000, 10, "Việt Nam"),
            new("Đèn Đắt Gaps", "Đèn Bàn", 150_000, 10, "Việt Nam"),
        ]);
        var cheap = store.Products["Đèn Rẻ Gaps"];
        var dear = store.Products["Đèn Đắt Gaps"];
        var buyer = await factory.CreateUserAsync();
        var addressId = await factory.AddAddressAsync(buyer.Id, "01");
        (await buyer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus["Đèn Rẻ Gaps"], quantity = 1 })).EnsureSuccessStatusCode();
        var request = new
        {
            addressId, shops = new[] { new { shopId = store.ShopId, voucherCode = (string?)null, carrierCode = (string?)null, note = (string?)null } },
            platformVoucherCode = (string?)null, freeshipVoucherCode = (string?)null, useCoins = false, paymentMethod = "Cod",
        };
        var quote = (await (await buyer.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
        var placed = await buyer.Client.SendAsync(Place(request, quote.GetProperty("grandTotal").GetInt64(), null));
        var orderId = Guid.Parse((await placed.ReadEnvelopeAsync()).Data.GetProperty("orders")[0].Str("id"));
        var categoryId = await factory.WithDbAsync(async db =>
        {
            var c = new ShopCategory(store.ShopId, "Đèn nổi bật", 1);
            db.ShopCategories.Add(c);
            // The shop's own order puts the dear one first
            db.ShopCategoryProducts.Add(new ShopCategoryProduct(c.Id, dear, 1));
            db.ShopCategoryProducts.Add(new ShopCategoryProduct(c.Id, cheap, 2));
            // A shop flash sale on the cheap one, running now
            db.PricePrograms.Add(new PriceProgram(store.Skus["Đèn Rẻ Gaps"], store.ShopId, PriceProgramKind.ShopFlash, Guid.NewGuid(), 40_000,
                DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(2)));
            var item = await db.OrderItems.SingleAsync(i => i.OrderId == orderId);
            var r = new Review(item.Id, orderId, cheap, store.Skus["Đèn Rẻ Gaps"], store.ShopId, buyer.Id, null, DateTimeOffset.UtcNow);
            r.Write(4, "Đèn sáng tốt", [], false);
            db.Reviews.Add(r);
            await db.SaveChangesAsync();
            return c.Id;
        });
        var anon = factory.CreateClient();

        // UC34: shop reviews, filter by stars
        var reviews = (await (await anon.GetAsync($"/api/shops/{store.ShopId}/reviews")).ReadEnvelopeAsync()).Data;
        reviews.GetProperty("summary").GetProperty("total").GetInt32().Should().Be(1);
        reviews.GetProperty("reviews").GetProperty("items")[0].Str("productName").Should().Contain("Đèn Rẻ Gaps");
        (await (await anon.GetAsync($"/api/shops/{store.ShopId}/reviews?rating=5")).ReadEnvelopeAsync()).Data
            .GetProperty("reviews").GetProperty("totalCount").GetInt32().Should().Be(0);
        (await anon.GetAsync($"/api/shops/{Guid.NewGuid()}/reviews")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // UC59: search narrowed to products on a running flash sale
        var flash = (await (await anon.GetAsync($"/api/search/products?shopId={store.ShopId}&hasFlashSale=true")).ReadEnvelopeAsync()).Data;
        flash.GetProperty("items").EnumerateArray().Select(p => p.Str("id")).Should().Equal(cheap.ToString());

        // Shop category: the shop's order by default, price sort on request
        async Task<List<string>> Ids(string query) =>
            (await (await anon.GetAsync($"/api/shops/{store.ShopId}/categories/{categoryId}/products{query}")).ReadEnvelopeAsync()).Data
            .GetProperty("items").EnumerateArray().Select(p => p.Str("id")).ToList();
        (await Ids("")).Should().Equal(dear.ToString(), cheap.ToString());
        (await Ids("?sort=PriceAsc")).Should().Equal(cheap.ToString(), dear.ToString());
        (await Ids("?sort=PriceDesc")).Should().Equal(dear.ToString(), cheap.ToString());

        // M30: vouchers that can apply to a product — the platform's and its shop's, scope respected
        var platform = await factory.CreateVoucherAsync(VoucherOwner.Platform, null, VoucherType.Amount, value: 10_000);
        var shopWide = await factory.CreateVoucherAsync(VoucherOwner.Shop, store.ShopId, VoucherType.Amount, value: 5_000);
        var otherProduct = await factory.CreateVoucherAsync(VoucherOwner.Shop, store.ShopId, VoucherType.Amount, value: 5_000);
        await factory.WithDbAsync(async db =>
        {
            var v = await db.Vouchers.SingleAsync(x => x.Id == otherProduct.Id);
            v.Configure(VoucherType.Amount, 5_000, 0, null, 0, VoucherAudience.Everyone, [], [dear], DateTimeOffset.UtcNow.AddMinutes(-5),
                DateTimeOffset.UtcNow.AddDays(10), null, 1, true, VoucherChannel.All);
            return await db.SaveChangesAsync();
        });
        var vouchers = (await (await anon.GetAsync($"/api/vouchers?productId={cheap}")).ReadEnvelopeAsync()).Data
            .EnumerateArray().Select(v => v.GetProperty("voucher").Str("id")).ToList();
        vouchers.Should().Contain([platform.Id.ToString(), shopWide.Id.ToString()]).And.NotContain(otherProduct.Id.ToString());
        (await anon.GetAsync($"/api/vouchers?productId={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Posts_by_category_and_map_coordinates_of_the_contact_page()
    {
        var category = $"Chuyên mục {Guid.NewGuid():N}"[..20];
        await factory.WithDbAsync(async db =>
        {
            foreach (var (i, cat) in new[] { (1, category), (2, category), (3, (string?)null) })
            {
                var p = new Post(null, PostKind.News, $"bai-gaps-{Guid.NewGuid():N}");
                p.Edit($"Bài {i}", null, null, "<p>Nội dung</p>", "Ban tổ chức", cat, [], [], null, null, true, 0);
                p.SetStatus(PostStatus.Published, null, DateTimeOffset.UtcNow);
                db.Posts.Add(p);
            }
            return await db.SaveChangesAsync();
        });
        var anon = factory.CreateClient();
        var catResponse = await anon.GetAsync("/api/posts/categories");
        catResponse.StatusCode.Should().Be(HttpStatusCode.OK, await catResponse.Content.ReadAsStringAsync());
        var categories = (await catResponse.ReadEnvelopeAsync()).Data;
        categories.EnumerateArray().Single(c => c.Str("name") == category).GetProperty("count").GetInt32().Should().Be(2);
        var list = (await (await anon.GetAsync($"/api/posts?category={Uri.EscapeDataString(category)}")).ReadEnvelopeAsync()).Data;
        list.GetProperty("totalCount").GetInt32().Should().Be(2);
        list.GetProperty("items").EnumerateArray().Should().OnlyContain(p => p.Str("category") == category);

        // UC56: no coordinates until both are set; nonsense is ignored
        (await (await anon.GetAsync("/api/site/info")).ReadEnvelopeAsync()).Data.GetProperty("latitude").ValueKind
            .Should().Be(System.Text.Json.JsonValueKind.Null);
        await SetParameterAsync(ParameterKeys.SiteMapLatitude, "21.0245");
        await SetParameterAsync(ParameterKeys.SiteMapLongitude, "abc");
        var site = (await (await anon.GetAsync("/api/site/info")).ReadEnvelopeAsync()).Data;
        site.GetProperty("latitude").GetDouble().Should().BeApproximately(21.0245, 1e-9);
        site.GetProperty("longitude").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        await SetParameterAsync(ParameterKeys.SiteMapLatitude, "");
        await SetParameterAsync(ParameterKeys.SiteMapLongitude, "");
    }

    [Fact]
    public async Task Pending_confirm_and_awaiting_pickup_are_separate_tabs_with_their_own_counts()
    {
        // UC44 / UC45: "Chờ xác nhận" and "Chờ lấy hàng" are two tabs; the older "Processing" still lists both
        var store = await factory.CreateStoreAsync("01", products: [new("Đèn Tách Tab", "Đèn Bàn", 80_000, 10, "Việt Nam")]);
        var buyer = await factory.CreateUserAsync();
        var addressId = await factory.AddAddressAsync(buyer.Id, "01");
        (await buyer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus["Đèn Tách Tab"], quantity = 1 })).EnsureSuccessStatusCode();
        var request = new
        {
            addressId, shops = new[] { new { shopId = store.ShopId, voucherCode = (string?)null, carrierCode = (string?)null, note = (string?)null } },
            platformVoucherCode = (string?)null, freeshipVoucherCode = (string?)null, useCoins = false, paymentMethod = "Cod",
        };
        var quote = (await (await buyer.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
        var placed = await buyer.Client.SendAsync(Place(request, quote.GetProperty("grandTotal").GetInt64(), null));
        placed.StatusCode.Should().Be(HttpStatusCode.OK, await placed.Content.ReadAsStringAsync());
        var order = (await placed.ReadEnvelopeAsync()).Data.GetProperty("orders")[0];
        var code = order.Str("code");
        var orderId = Guid.Parse(order.Str("id"));

        async Task<string[]> Tab(string tab) => (await (await buyer.Client.GetAsync($"/api/orders?tab={tab}")).ReadEnvelopeAsync()).Data
            .GetProperty("items").EnumerateArray().Select(o => o.Str("code")).ToArray();
        async Task<System.Text.Json.JsonElement> Counts() => (await (await buyer.Client.GetAsync("/api/orders/counts")).ReadEnvelopeAsync()).Data;

        (await Tab("PendingConfirm")).Should().Equal(code);
        (await Tab("AwaitingPickup")).Should().BeEmpty();
        (await Tab("Processing")).Should().Equal(code);
        var counts = await Counts();
        counts.GetProperty("pendingConfirm").GetInt32().Should().Be(1);
        counts.GetProperty("awaitingPickup").GetInt32().Should().Be(0);
        counts.GetProperty("processing").GetInt32().Should().Be(1);

        // The shop confirmed: the order moves to "Chờ lấy hàng"
        await factory.WithDbAsync(db => db.Orders.Where(o => o.Id == orderId)
            .ExecuteUpdateAsync(u => u.SetProperty(o => o.Status, OrderStatus.ReadyToShip)));
        (await Tab("PendingConfirm")).Should().BeEmpty();
        (await Tab("AwaitingPickup")).Should().Equal(code);
        (await Tab("Processing")).Should().Equal(code);
        counts = await Counts();
        counts.GetProperty("pendingConfirm").GetInt32().Should().Be(0);
        counts.GetProperty("awaitingPickup").GetInt32().Should().Be(1);
        counts.GetProperty("processing").GetInt32().Should().Be(1);
    }
}
