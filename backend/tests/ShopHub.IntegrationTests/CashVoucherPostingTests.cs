using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 17 items 11–12 (UC20 phiếu thu / UC21 phiếu chi): an approved voucher is in the partner's debts (UC22) and stays as it
/// was posted — not edited, not deleted, not posted twice — until it is cancelled with a reversing entry.
/// </summary>
[Collection(ApiCollection.Name)]
public class CashVoucherPostingTests(ApiFactory factory)
{
    private async Task<(TestUser User, string Base, Guid Partner)> ShopAsync()
    {
        var store = await factory.CreateStoreAsync("79");
        var user = await factory.CreateUserAsync();
        var partner = await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            var p = new Partner(store.ShopId);
            p.Update($"KH{store.Marker}".ToUpperInvariant()[..10], "Công ty Khách Thử", PartnerType.Customer, null, null, null, null, null, null, null, true);
            db.Partners.Add(p);
            await db.SaveChangesAsync();
            return p.Id;
        });
        return (user, $"/api/seller/shops/{store.ShopId}/cash-vouchers", partner);
    }

    private static object Body(Guid partner, long amount) => new { kind = "Receipt", partnerId = partner, reason = "Thu tiền hàng", amount, method = "Cash" };

    private Task<List<(long Amount, string SourceType)>> DebtsAsync(Guid partner) => factory.WithDbAsync(db =>
        db.DebtEntries.Where(d => d.PartnerId == partner).OrderBy(d => d.CreatedAt).Select(d => new ValueTuple<long, string>(d.Amount, d.SourceType)).ToListAsync());

    [Fact]
    public async Task An_approved_voucher_is_neither_edited_nor_deleted_and_the_debt_stays_as_posted()
    {
        var (user, b, partner) = await ShopAsync();
        var id = (await (await user.Client.PostAsJsonAsync(b, Body(partner, 400_000))).ReadEnvelopeAsync<Guid>()).Data;
        (await user.Client.PostAsync($"{b}/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var posted = await DebtsAsync(partner);
        posted.Should().Equal((-400_000L, "CashVoucher"));

        ((int)(await user.Client.PutAsJsonAsync($"{b}/{id}", Body(partner, 1_000))).StatusCode).Should().BeInRange(400, 499);
        ((int)(await user.Client.DeleteAsync($"{b}/{id}")).StatusCode).Should().BeInRange(400, 499);
        ((int)(await user.Client.PostAsync($"{b}/{id}/approve", null)).StatusCode).Should().BeInRange(400, 499);

        (await DebtsAsync(partner)).Should().Equal(posted);
        (await factory.WithDbAsync(db => db.CashVouchers.Where(v => v.Id == id).Select(v => v.Amount).SingleAsync())).Should().Be(400_000);
    }

    [Fact]
    public async Task Approving_while_two_edits_race_posts_the_amount_the_voucher_keeps()
    {
        var (user, b, partner) = await ShopAsync();
        for (var round = 0; round < 3; round++)
        {
            var id = (await (await user.Client.PostAsJsonAsync(b, Body(partner, 100_000))).ReadEnvelopeAsync<Guid>()).Data;
            var results = await Task.WhenAll(
                user.Client.PostAsync($"{b}/{id}/approve", null),
                user.Client.PutAsJsonAsync($"{b}/{id}", Body(partner, 200_000)),
                user.Client.PutAsJsonAsync($"{b}/{id}", Body(partner, 300_000)));
            results.Should().OnlyContain(r => (int)r.StatusCode < 500, "không lỗi máy chủ");

            var (status, amount) = await factory.WithDbAsync(async db =>
            {
                var v = await db.CashVouchers.SingleAsync(x => x.Id == id);
                return (v.Status.ToString(), v.Amount);
            });
            var debt = await factory.WithDbAsync(db => db.DebtEntries.Where(d => d.SourceId == id).Select(d => d.Amount).ToListAsync());
            if (status == "Approved") debt.Should().Equal(-amount);
            else debt.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Three_approvals_at_once_post_the_voucher_once()
    {
        var (user, b, partner) = await ShopAsync();
        var id = (await (await user.Client.PostAsJsonAsync(b, Body(partner, 250_000))).ReadEnvelopeAsync<Guid>()).Data;

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => user.Client.PostAsync($"{b}/{id}/approve", null)));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Should().OnlyContain(r => (int)r.StatusCode < 500);
        (await DebtsAsync(partner)).Should().Equal((-250_000L, "CashVoucher"));
    }

    [Fact]
    public async Task Cancelling_an_approved_voucher_reverses_the_debt_keeps_the_voucher_and_needs_its_own_permission()
    {
        var (user, b, partner) = await ShopAsync();
        var id = (await (await user.Client.PostAsJsonAsync(b, Body(partner, 400_000))).ReadEnvelopeAsync<Guid>()).Data;
        var shopId = Guid.Parse(b.Split('/')[4]);

        // Pending: delete it instead; a reason is required
        ((int)(await user.Client.PostAsJsonAsync($"{b}/{id}/cancel", new { reason = "Thu nhầm" })).StatusCode).Should().Be(409);
        (await user.Client.PostAsync($"{b}/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await user.Client.PostAsJsonAsync($"{b}/{id}/cancel", new { reason = "" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // A manager by default may approve nothing and cancel nothing; CASH.CANCEL is its own grant
        var manager = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(shopId, manager.Id, ShopStaffRole.Manager, ShopPermissions.DefaultsFor(ShopStaffRole.Manager)));
            return await db.SaveChangesAsync();
        });
        ShopPermissions.DefaultsFor(ShopStaffRole.Manager).Should().NotContain(ShopPermissions.CashCancel);
        (await manager.Client.PostAsJsonAsync($"{b}/{id}/cancel", new { reason = "Thu nhầm" })).StatusCode
            .Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);

        var cancelled = await user.Client.PostAsJsonAsync($"{b}/{id}/cancel", new { reason = "Thu nhầm khách" });
        cancelled.StatusCode.Should().Be(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync());

        // The voucher stays on file as cancelled, with who and why
        var read = (await (await user.Client.GetAsync($"{b}/{id}")).ReadEnvelopeAsync()).Data;
        read.Str("status").Should().Be("Cancelled");
        read.Str("cancelReason").Should().Be("Thu nhầm khách");
        read.Str("cancelledByName").Should().NotBeNullOrEmpty();
        // The debt is back where it was: the posting stays, a reversing entry cancels it
        (await DebtsAsync(partner)).Should().Equal((-400_000L, "CashVoucher"), (400_000L, "CashVoucherCancel"));
        var detail = (await (await user.Client.GetAsync(
            $"/api/seller/shops/{shopId}/books/debts/{partner}?from=2020-01-01&to={DateTime.UtcNow.AddDays(2):yyyy-MM-dd}")).ReadEnvelopeAsync()).Data;
        detail.GetProperty("entries").GetArrayLength().Should().Be(2);
        // Logged, and a cancelled voucher is neither cancelled again, edited, deleted nor approved
        (await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.EntityId == id.ToString()).Select(a => a.NewValue).ToListAsync()))
            .Should().Contain(v => v != null && v.Contains("Thu nhầm khách"));
        ((int)(await user.Client.PostAsJsonAsync($"{b}/{id}/cancel", new { reason = "Lần nữa" })).StatusCode).Should().Be(409);
        ((int)(await user.Client.PutAsJsonAsync($"{b}/{id}", Body(partner, 1_000))).StatusCode).Should().Be(409);
        ((int)(await user.Client.DeleteAsync($"{b}/{id}")).StatusCode).Should().Be(409);
        ((int)(await user.Client.PostAsync($"{b}/{id}/approve", null)).StatusCode).Should().Be(409);
        (await DebtsAsync(partner)).Sum(d => d.Amount).Should().Be(0);
    }

    [Fact]
    public async Task Three_cancels_at_once_reverse_the_voucher_once()
    {
        var (user, b, partner) = await ShopAsync();
        var id = (await (await user.Client.PostAsJsonAsync(b, new { kind = "Payment", partnerId = partner, reason = "Trả tiền hàng", amount = 90_000, method = "Cash" }))
            .ReadEnvelopeAsync<Guid>()).Data;
        (await user.Client.PostAsync($"{b}/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(i => user.Client.PostAsJsonAsync($"{b}/{id}/cancel", new { reason = $"Huỷ {i}" })));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Should().OnlyContain(r => (int)r.StatusCode < 500);
        (await DebtsAsync(partner)).Should().Equal((90_000L, "CashVoucher"), (-90_000L, "CashVoucherCancel"));
    }
}
