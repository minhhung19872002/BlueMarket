using Microsoft.EntityFrameworkCore;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Reports;

/// <summary>
/// Spec 11 (báo cáo cho TLĐ): members imported / activated / buying by province, by union and over time, Công đoàn
/// gift vouchers by province, and proxy orders (UC53) by union officer. Member counts are as of now (cumulative);
/// buyers, spending and orders are those of the period. Grouping runs in SQL: 300.000 members never come to memory.
/// </summary>
public sealed partial class AdminReports
{
    private sealed class MemberCounts
    {
        public string? Key { get; init; }
        public Guid? UnionId { get; init; }
        public long Imported { get; init; }
        public long Activated { get; init; }
        public long SelfRegistered { get; init; }
    }

    private IQueryable<MemberProfile> Members() => db.MemberProfiles.AsNoTracking();

    // Members who bought in the period: their own orders and the ones a union officer placed for them
    private IQueryable<Guid> BuyingMembers(ReportRange r) =>
        PlacedIn(r).Select(o => o.ProxyForUserId ?? o.BuyerId).Distinct();

    private Task<Dictionary<string, string>> ProvinceNamesAsync(CancellationToken ct) =>
        db.AdminDivisions.AsNoTracking().Where(d => d.ParentCode == null).ToDictionaryAsync(d => d.Code, d => d.Name, ct);

    private async Task<ReportResult> MembersByProvinceAsync(ReportRange r, CancellationToken ct)
    {
        var counts = await (from m in Members()
                            join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                            group new { m, u } by m.ProvinceCode into g
                            select new MemberCounts
                            {
                                Key = g.Key,
                                Imported = g.LongCount(x => x.m.Source == MemberSource.Imported),
                                Activated = g.LongCount(x => x.m.Source == MemberSource.Imported && x.u.Status != UserStatus.PendingActivation),
                                SelfRegistered = g.LongCount(x => x.m.Source == MemberSource.SelfRegistered),
                            }).ToListAsync(ct);
        var buyers = await Members().Where(m => BuyingMembers(r).Contains(m.UserId)).GroupBy(m => m.ProvinceCode)
            .Select(g => new { g.Key, Count = g.LongCount() }).ToDictionaryAsync(g => g.Key ?? "", g => g.Count, ct);
        var names = await ProvinceNamesAsync(ct);
        var rows = counts.Select(c => new
            {
                Name = c.Key is null ? "Chưa có tỉnh" : names.GetValueOrDefault(c.Key) ?? c.Key, c.Imported, c.Activated, c.SelfRegistered,
                Buyers = buyers.GetValueOrDefault(c.Key ?? ""),
            })
            .OrderByDescending(x => x.Imported + x.SelfRegistered).ThenBy(x => x.Name).ToList();
        long imported = rows.Sum(x => x.Imported), activated = rows.Sum(x => x.Activated), self = rows.Sum(x => x.SelfRegistered), bought = rows.Sum(x => x.Buyers);
        return new ReportResult(
            new Abstractions.ReportTable("Đoàn viên theo tỉnh / thành", $"Số tài khoản tính đến hiện tại; người mua trong {r.Describe()}",
                [Text("Tỉnh / thành"), Int("Đã import"), Int("Đã kích hoạt"), Pct("Tỉ lệ kích hoạt"), Int("Tự đăng ký"), Int("Đã mua hàng")],
                rows.Select(x => (IReadOnlyList<object>)[x.Name, x.Imported, x.Activated, ReportOrders.Bp(x.Activated, x.Imported), x.SelfRegistered, x.Buyers]).ToList(),
                ["Tổng", imported, activated, ReportOrders.Bp(activated, imported), self, bought]),
            new ChartDto("bar", "Đã kích hoạt", "Đã mua hàng", rows.Take(15).Select(x => new ChartPoint(x.Name, x.Activated, x.Buyers)).ToList()));
    }

    private async Task<ReportResult> MembersByUnionAsync(ReportRange r, CancellationToken ct)
    {
        var counts = await (from m in Members()
                            join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                            group new { m, u } by m.UnionOrganizationId into g
                            select new MemberCounts
                            {
                                UnionId = g.Key,
                                Imported = g.LongCount(x => x.m.Source == MemberSource.Imported),
                                Activated = g.LongCount(x => x.m.Source == MemberSource.Imported && x.u.Status != UserStatus.PendingActivation),
                                SelfRegistered = g.LongCount(x => x.m.Source == MemberSource.SelfRegistered),
                            }).ToListAsync(ct);
        var buyers = await Members().Where(m => BuyingMembers(r).Contains(m.UserId)).GroupBy(m => m.UnionOrganizationId)
            .Select(g => new { g.Key, Count = g.LongCount() }).ToListAsync(ct);
        var buyerOf = buyers.Where(b => b.Key != null).ToDictionary(b => b.Key!.Value, b => b.Count);
        var unions = await db.UnionOrganizations.AsNoTracking().Select(u => new { u.Id, u.Code, u.Name }).ToDictionaryAsync(u => u.Id, ct);
        // Largest 200 unions on screen and in the file (the grassroots list runs to thousands)
        var rows = counts.Select(c => new
            {
                Name = c.UnionId is { } id && unions.TryGetValue(id, out var u) ? $"{u.Name} ({u.Code})" : "Chưa gắn đơn vị",
                c.Imported, c.Activated, c.SelfRegistered,
                Buyers = c.UnionId is { } bid ? buyerOf.GetValueOrDefault(bid) : buyers.Where(b => b.Key == null).Sum(b => b.Count),
            })
            .OrderByDescending(x => x.Imported + x.SelfRegistered).ThenBy(x => x.Name).ToList();
        long imported = rows.Sum(x => x.Imported), activated = rows.Sum(x => x.Activated), self = rows.Sum(x => x.SelfRegistered), bought = rows.Sum(x => x.Buyers);
        return new ReportResult(
            new Abstractions.ReportTable("Đoàn viên theo đơn vị công đoàn", $"200 đơn vị đông nhất; số tài khoản tính đến hiện tại; người mua trong {r.Describe()}",
                [Text("Đơn vị công đoàn"), Int("Đã import"), Int("Đã kích hoạt"), Pct("Tỉ lệ kích hoạt"), Int("Tự đăng ký"), Int("Đã mua hàng")],
                rows.Take(200).Select(x => (IReadOnlyList<object>)[x.Name, x.Imported, x.Activated, ReportOrders.Bp(x.Activated, x.Imported), x.SelfRegistered, x.Buyers]).ToList(),
                ["Tổng (mọi đơn vị)", imported, activated, ReportOrders.Bp(activated, imported), self, bought]),
            new ChartDto("bar", "Đã kích hoạt", "Đã mua hàng", rows.Take(15).Select(x => new ChartPoint(x.Name, x.Activated, x.Buyers)).ToList()));
    }

    private async Task<ReportResult> MembersByTimeAsync(ReportRange r, CancellationToken ct)
    {
        // Account creation per Vietnam day (grouped in SQL), then folded into the report's buckets
        var created = await Members().Where(m => m.CreatedAt >= r.Start && m.CreatedAt < r.End)
            .Select(m => new { m.CreatedAt, m.Source }).ToListAsync(ct);
        var firstOrders = await PlacedIn(r).Select(o => new { Member = o.ProxyForUserId ?? o.BuyerId, o.CreatedAt })
            .Join(Members(), o => o.Member, m => m.UserId, (o, m) => o)
            .GroupBy(o => o.Member).Select(g => g.Min(o => o.CreatedAt)).ToListAsync(ct);
        var rows = new List<IReadOnlyList<object>>();
        var points = new List<ChartPoint>();
        foreach (var b in r.Buckets())
        {
            long imported = created.LongCount(c => c.Source == MemberSource.Imported && r.BucketOf(c.CreatedAt) == b);
            long self = created.LongCount(c => c.Source == MemberSource.SelfRegistered && r.BucketOf(c.CreatedAt) == b);
            long buyers = firstOrders.LongCount(t => r.BucketOf(t) == b);
            rows.Add([r.Label(b), imported, self, buyers]);
            points.Add(new ChartPoint(r.Label(b), imported + self, buyers));
        }
        return new ReportResult(
            new Abstractions.ReportTable("Đoàn viên theo thời gian", r.Describe(),
                [Text("Kỳ"), Int("Tài khoản import"), Int("Tự đăng ký"), Int("Đoàn viên bắt đầu mua")], rows,
                ["Cả kỳ", created.LongCount(c => c.Source == MemberSource.Imported), created.LongCount(c => c.Source == MemberSource.SelfRegistered), (long)firstOrders.Count]),
            new ChartDto("line", "Tài khoản mới", "Bắt đầu mua", points));
    }

    private async Task<ReportResult> GiftVouchersByProvinceAsync(ReportRange r, CancellationToken ct)
    {
        var issued = await (from v in db.GiftVouchers.AsNoTracking()
                            join m in Members() on v.OwnerUserId equals m.UserId into mm
                            from m in mm.DefaultIfEmpty()
                            where v.Status != GiftVoucherStatus.Revoked
                            group v by m.ProvinceCode into g
                            select new
                            {
                                g.Key, Count = g.LongCount(), Value = g.Sum(v => v.FaceValue), Balance = g.Sum(v => v.Balance),
                                Used = g.LongCount(v => v.FirstUsedAt != null),
                            }).ToListAsync(ct);
        var spent = await (from t in db.GiftVoucherTransactions.AsNoTracking()
                           join v in db.GiftVouchers.AsNoTracking() on t.VoucherId equals v.Id
                           join m in Members() on v.OwnerUserId equals m.UserId into mm
                           from m in mm.DefaultIfEmpty()
                           where t.CreatedAt >= r.Start && t.CreatedAt < r.End
                           group t by m.ProvinceCode into g
                           select new
                           {
                               g.Key,
                               Net = g.Sum(t => t.Kind == GiftTransactionKind.Spend ? t.Amount : -t.Amount),
                           }).ToDictionaryAsync(g => g.Key ?? "", g => g.Net, ct);
        var names = await ProvinceNamesAsync(ct);
        var rows = issued.Select(i => new
            {
                Name = i.Key is null ? "Chưa có tỉnh" : names.GetValueOrDefault(i.Key) ?? i.Key, i.Count, i.Used, i.Value, i.Balance,
                Spent = spent.GetValueOrDefault(i.Key ?? ""),
            })
            .OrderByDescending(x => x.Value).ThenBy(x => x.Name).ToList();
        long count = rows.Sum(x => x.Count), used = rows.Sum(x => x.Used), value = rows.Sum(x => x.Value), balance = rows.Sum(x => x.Balance), net = rows.Sum(x => x.Spent);
        return new ReportResult(
            new Abstractions.ReportTable("Voucher Công đoàn theo tỉnh / thành", $"Phát hành, đã dùng, còn lại: đến hiện tại; giá trị sử dụng: {r.Describe()}",
                [Text("Tỉnh / thành"), Int("Đã phát hành"), Int("Đã sử dụng"), Pct("Tỉ lệ sử dụng"), Money("Mệnh giá phát hành"), Money("Giá trị dùng trong kỳ"), Money("Số dư còn lại")],
                rows.Select(x => (IReadOnlyList<object>)[x.Name, x.Count, x.Used, ReportOrders.Bp(x.Used, x.Count), x.Value, x.Spent, x.Balance]).ToList(),
                ["Tổng", count, used, ReportOrders.Bp(used, count), value, net, balance]),
            new ChartDto("bar", "Mệnh giá phát hành", "Số dư còn lại", rows.Take(15).Select(x => new ChartPoint(x.Name, x.Value, x.Balance)).ToList()));
    }

    private async Task<ReportResult> ProxyOrdersAsync(ReportRange r, CancellationToken ct)
    {
        var groups = await PlacedIn(r).Where(o => o.ProxyForUserId != null).GroupBy(o => o.BuyerId)
            .Select(g => new
            {
                Officer = g.Key, Orders = g.LongCount(), Members = g.Select(o => o.ProxyForUserId).Distinct().LongCount(), Gmv = g.Sum(o => o.Subtotal),
            })
            .OrderByDescending(g => g.Orders).ThenBy(g => g.Officer).Take(200).ToListAsync(ct);
        var ids = groups.Select(g => g.Officer).ToList();
        var officers = await (from u in db.Users.IgnoreQueryFilters().AsNoTracking()
                              where ids.Contains(u.Id)
                              join m in Members() on u.Id equals m.UserId into mm
                              from m in mm.DefaultIfEmpty()
                              join un in db.UnionOrganizations.IgnoreQueryFilters().AsNoTracking() on m.UnionOrganizationId equals un.Id into uu
                              from un in uu.DefaultIfEmpty()
                              select new { u.Id, u.FullName, Union = un != null ? un.Name : null }).ToDictionaryAsync(x => x.Id, ct);
        var total = await PlacedIn(r).Where(o => o.ProxyForUserId != null)
            .GroupBy(o => 1).Select(g => new { Orders = g.LongCount(), Members = g.Select(o => o.ProxyForUserId).Distinct().LongCount(), Gmv = g.Sum(o => o.Subtotal) })
            .FirstOrDefaultAsync(ct);
        string Name(Guid id) => officers.TryGetValue(id, out var o) ? o.FullName : "Không rõ";
        return new ReportResult(
            new Abstractions.ReportTable("Đơn mua hộ theo cán bộ công đoàn (UC53)", $"200 cán bộ đặt nhiều nhất; {r.Describe()}",
                [Text("Cán bộ công đoàn"), Text("Đơn vị"), Int("Số đơn mua hộ"), Int("Đoàn viên được mua hộ"), Money("GMV")],
                groups.Select(g => (IReadOnlyList<object>)[Name(g.Officer), officers.TryGetValue(g.Officer, out var o) ? o.Union ?? "" : "", g.Orders, g.Members, g.Gmv]).ToList(),
                ["Tổng", "", total?.Orders ?? 0L, total?.Members ?? 0L, total?.Gmv ?? 0L]),
            new ChartDto("bar", "Số đơn mua hộ", null, groups.Take(15).Select(g => new ChartPoint(Name(g.Officer), g.Orders)).ToList()));
    }
}
