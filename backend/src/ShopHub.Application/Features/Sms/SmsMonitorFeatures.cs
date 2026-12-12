using System.Globalization;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.Domain.SystemConfig;

namespace ShopHub.Application.Features.Sms;

// SPEC 7.2 "Giám sát SMS": sent / delivered / failed, per day and purpose, latency, package left, lookup by phone; delivery reports.

public static class SmsPurposeLabels
{
    private static readonly Dictionary<string, string> Otp = new()
    {
        ["Register"] = "OTP đăng ký",
        ["Login"] = "OTP đăng nhập",
        ["ResetPassword"] = "OTP quên mật khẩu",
        ["ChangePhone"] = "OTP đổi số điện thoại",
        ["ChangeEmail"] = "OTP đổi email",
        ["Finance"] = "OTP ví / tài khoản ngân hàng",
        ["Activate"] = "OTP kích hoạt tài khoản",
        ["GiftVoucher"] = "OTP phiếu quà tặng",
    };

    public static string Of(string purpose) => purpose switch
    {
        _ when purpose.StartsWith(SmsPurposes.OtpPrefix, StringComparison.Ordinal) =>
            Otp.GetValueOrDefault(purpose[SmsPurposes.OtpPrefix.Length..], "OTP khác"),
        SmsPurposes.GiftIssued => "Báo nhận phiếu quà tặng",
        SmsPurposes.Campaign => "Chiến dịch CRM",
        SmsPurposes.AccountCredentials => "Thông tin tài khoản",
        SmsPurposes.Notification => "Thông báo",
        _ => "Khác",
    };
}

public record SmsDayDto(DateOnly Day, int Total, int Delivered, int Failed);
public record SmsPurposeDto(string Purpose, string Label, int Total, int Delivered, int Failed);
public record SmsBusyPhoneDto(string PhoneMasked, int Messages, DateTimeOffset LastAt);
/// <summary>A threshold crossed (HSMT 3.2.5 d): FAILED_RATE, PACKAGE or OTP_ABUSE.</summary>
public record SmsAlertDto(string Code, string Message);
/// <summary>An OTP request refused as abuse (security log OTP_ABUSE), the number / address masked.</summary>
public record OtpAbuseDto(DateTimeOffset OccurredAt, string Reason, string ReasonLabel, string Target, string? Purpose, string? Ip);

public record SmsMonitorDto(
    DateOnly From, DateOnly To,
    int Total, int Delivered, int Sent, int Failed, int Queued,
    double? AvgSendLatencyMs, double? AvgDeliveryLatencyMs, int WithinFiveSeconds,
    long PackageQuota, DateOnly PackageStart, int PackageUsed, long PackageRemaining,
    IReadOnlyList<SmsDayDto> Days, IReadOnlyList<SmsPurposeDto> ByPurpose, IReadOnlyList<SmsBusyPhoneDto> BusyPhones,
    IReadOnlyList<SmsAlertDto> Alerts, IReadOnlyList<OtpAbuseDto> RecentAbuse);

public record SmsMonitorQuery(DateOnly? From, DateOnly? To) : IRequest<SmsMonitorDto>;

public sealed class SmsMonitorValidator : AbstractValidator<SmsMonitorQuery>
{
    public SmsMonitorValidator()
    {
        RuleFor(x => x).Must(x => x.From is null || x.To is null || (x.From <= x.To && x.To.Value.DayNumber - x.From.Value.DayNumber < 92))
            .WithMessage("Khoảng thời gian không hợp lệ (tối đa 92 ngày).");
    }
}

public sealed class SmsMonitorHandler(IApplicationDbContext db, ISystemParameters parameters, IClock clock) : IRequestHandler<SmsMonitorQuery, SmsMonitorDto>
{
    // A number that got more than this many messages in the last 24 hours is listed as unusual
    private const int BusyThreshold = 10;

    public async Task<SmsMonitorDto> Handle(SmsMonitorQuery q, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var to = q.To ?? VietnamTime.Today(now);
        var from = q.From ?? to.AddDays(-29);
        var start = VietnamTime.StartOf(from);
        var end = VietnamTime.StartOf(to.AddDays(1));
        var range = db.SmsMessages.AsNoTracking().Where(s => s.QueuedAt >= start && s.QueuedAt < end);

        var byStatus = await range.GroupBy(s => s.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        int Of(SmsStatus status) => byStatus.FirstOrDefault(x => x.Key == status)?.Count ?? 0;
        var latency = await range.GroupBy(_ => 1).Select(g => new
        {
            Send = g.Average(s => (double?)s.SendLatencyMs),
            Delivery = g.Average(s => (double?)s.DeliveryLatencyMs),
            Fast = g.Count(s => s.SendLatencyMs != null && s.SendLatencyMs <= 5000),
        }).FirstOrDefaultAsync(ct);

        var byPurpose = (await range.GroupBy(s => s.Purpose).Select(g => new
            {
                g.Key, Total = g.Count(),
                Delivered = g.Count(s => s.Status == SmsStatus.Delivered),
                Failed = g.Count(s => s.Status == SmsStatus.Failed),
            }).ToListAsync(ct))
            .Select(x => new SmsPurposeDto(x.Key, SmsPurposeLabels.Of(x.Key), x.Total, x.Delivered, x.Failed))
            .OrderByDescending(x => x.Total).ToList();

        // One small grouped query per Vietnam day (at most 92)
        var days = new List<SmsDayDto>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var dayStart = VietnamTime.StartOf(d);
            var dayEnd = VietnamTime.StartOf(d.AddDays(1));
            var counts = await db.SmsMessages.AsNoTracking().Where(s => s.QueuedAt >= dayStart && s.QueuedAt < dayEnd)
                .GroupBy(s => s.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            days.Add(new SmsDayDto(d, counts.Sum(c => c.Count), counts.Where(c => c.Key == SmsStatus.Delivered).Sum(c => c.Count),
                counts.Where(c => c.Key == SmsStatus.Failed).Sum(c => c.Count)));
        }

        var quota = await parameters.GetIntAsync(ParameterKeys.SmsPackageQuota, ct);
        var packageStart = DateOnly.TryParseExact(await parameters.GetStringAsync(ParameterKeys.SmsPackageStart, ct), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var ps) ? ps : from;
        var packageFrom = VietnamTime.StartOf(packageStart);
        // Every message the provider accepted counts against the package
        var used = await db.SmsMessages.CountAsync(s => s.QueuedAt >= packageFrom && s.SentAt != null, ct);

        var since = now.AddDays(-1);
        var busy = (await db.SmsMessages.AsNoTracking().Where(s => s.QueuedAt >= since)
                .GroupBy(s => s.Phone)
                .Select(g => new { Phone = g.Key, Messages = g.Count(), LastAt = g.Max(s => s.QueuedAt) })
                .Where(x => x.Messages > BusyThreshold)
                .OrderByDescending(x => x.Messages).ThenBy(x => x.Phone).Take(20).ToListAsync(ct))
            .Select(x => new SmsBusyPhoneDto(Identifiers.MaskPhone(x.Phone) ?? "", x.Messages, x.LastAt)).ToList();

        // --- Alerts (HSMT 3.2.5 d): thresholds on the last hour and on the package
        var alerts = new List<SmsAlertDto>();
        var hourAgo = now.AddHours(-1);
        var lastHour = await db.SmsMessages.AsNoTracking().Where(s => s.QueuedAt >= hourAgo)
            .GroupBy(_ => 1).Select(g => new { Total = g.Count(), Failed = g.Count(s => s.Status == SmsStatus.Failed) }).FirstOrDefaultAsync(ct);
        var failedLimit = Math.Clamp(await parameters.GetIntAsync(ParameterKeys.SmsAlertFailedPercent, ct), 1, 100);
        if (lastHour is { Total: >= 10 } && lastHour.Failed * 100L >= failedLimit * (long)lastHour.Total)
            alerts.Add(new SmsAlertDto("FAILED_RATE",
                $"{lastHour.Failed}/{lastHour.Total} tin trong 1 giờ qua thất bại (ngưỡng {failedLimit}%). Kiểm tra nhà cung cấp SMS."));
        var packageLimit = Math.Clamp(await parameters.GetIntAsync(ParameterKeys.SmsAlertPackagePercent, ct), 1, 100);
        if (quota > 0 && used * 100L >= packageLimit * quota)
            alerts.Add(new SmsAlertDto("PACKAGE", $"Đã dùng {used:N0}/{quota:N0} tin của gói (ngưỡng {packageLimit}%). Cần mua thêm gói SMS."));
        var abuseLimit = Math.Max(1, await parameters.GetIntAsync(ParameterKeys.SmsAlertOtpAbusePerHour, ct));
        var abuseLastHour = await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == SecurityAuditActions.OtpAbuse && a.OccurredAt >= hourAgo, ct);
        if (abuseLastHour >= abuseLimit)
            alerts.Add(new SmsAlertDto("OTP_ABUSE",
                $"{abuseLastHour} lần từ chối gửi OTP bất thường trong 1 giờ qua (ngưỡng {abuseLimit}). Xem danh sách bên dưới và nhật ký an ninh."));

        var recentAbuse = (await db.AuditLogs.AsNoTracking().Where(a => a.Action == SecurityAuditActions.OtpAbuse && a.OccurredAt >= since)
                .OrderByDescending(a => a.OccurredAt).Take(20).Select(a => new { a.OccurredAt, a.NewValue, a.Ip }).ToListAsync(ct))
            .Select(a => ReadAbuse(a.OccurredAt, a.NewValue, a.Ip)).ToList();

        return new SmsMonitorDto(from, to, byStatus.Sum(x => x.Count), Of(SmsStatus.Delivered), Of(SmsStatus.Sent), Of(SmsStatus.Failed),
            Of(SmsStatus.Queued), latency?.Send, latency?.Delivery, latency?.Fast ?? 0,
            quota, packageStart, used, Math.Max(0, quota - used), days, byPurpose, busy, alerts, recentAbuse);
    }

    public static string AbuseReasonLabel(string reason) => reason switch
    {
        "OTP_HOURLY_LIMIT" => "Vượt số mã / giờ của một số",
        "OTP_DAILY_LIMIT" => "Vượt số mã / ngày của một số",
        "OTP_IP_LIMIT" => "Vượt số mã / giờ của một địa chỉ IP",
        "OTP_SYSTEM_LIMIT" => "Vượt trần toàn hệ thống",
        "OTP_IP_BLOCKED" => "Địa chỉ IP bị chặn",
        "OTP_REGION_BLOCKED" => "Khu vực không được phép",
        _ => reason,
    };

    private static OtpAbuseDto ReadAbuse(DateTimeOffset at, string? json, string? ip)
    {
        string reason = "", target = "***";
        string? purpose = null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json ?? "{}");
            var root = doc.RootElement;
            if (root.TryGetProperty("reason", out var r)) reason = r.GetString() ?? "";
            if (root.TryGetProperty("target", out var t)) target = t.GetString() ?? "***";
            if (root.TryGetProperty("purpose", out var p)) purpose = p.GetString();
        }
        catch (System.Text.Json.JsonException)
        {
            // An unreadable line is still listed, without details
        }
        return new OtpAbuseDto(at, reason, AbuseReasonLabel(reason), target, purpose, ip);
    }
}

// ---------- tra cứu tin ----------

public record SmsMessageRowDto(Guid Id, string Provider, string PhoneMasked, string Purpose, string PurposeLabel, string Content, string? RequestId,
    SmsStatus Status, string? Error, int Attempts, DateTimeOffset QueuedAt, DateTimeOffset? SentAt, DateTimeOffset? DeliveredAt,
    int? SendLatencyMs, int? DeliveryLatencyMs);

public record SmsMessageListQuery(string? Phone, SmsStatus? Status, string? Purpose, DateOnly? From, DateOnly? To,
    int Page = 1, int PageSize = PagingLimits.DefaultPageSize) : IRequest<PagedResult<SmsMessageRowDto>>, IPagedRequest;

public sealed class SmsMessageListValidator : AbstractValidator<SmsMessageListQuery>
{
    public SmsMessageListValidator()
    {
        this.ApplyPagingRules();
        RuleFor(x => x.Phone).Must(p => string.IsNullOrWhiteSpace(p) || Identifiers.NormalisePhone(p) is not null)
            .WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.Purpose).MaximumLength(40);
    }
}

public sealed class SmsMessageListHandler(IApplicationDbContext db) : IRequestHandler<SmsMessageListQuery, PagedResult<SmsMessageRowDto>>
{
    public async Task<PagedResult<SmsMessageRowDto>> Handle(SmsMessageListQuery r, CancellationToken ct)
    {
        var q = db.SmsMessages.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Phone) && Identifiers.NormalisePhone(r.Phone) is { } phone) q = q.Where(s => s.Phone == phone);
        if (r.Status is { } status) q = q.Where(s => s.Status == status);
        if (!string.IsNullOrWhiteSpace(r.Purpose))
        {
            var purpose = r.Purpose.Trim();
            q = purpose.EndsWith('.') ? q.Where(s => s.Purpose.StartsWith(purpose)) : q.Where(s => s.Purpose == purpose);
        }
        if (r.From is { } from)
        {
            var start = VietnamTime.StartOf(from);
            q = q.Where(s => s.QueuedAt >= start);
        }
        if (r.To is { } to)
        {
            var end = VietnamTime.StartOf(to.AddDays(1));
            q = q.Where(s => s.QueuedAt < end);
        }
        var page = await q.OrderByDescending(s => s.QueuedAt).ThenBy(s => s.Id).ToPagedResultAsync(s => s, r, ct);
        return new PagedResult<SmsMessageRowDto>(page.Items.Select(s => new SmsMessageRowDto(s.Id, s.Provider, Identifiers.MaskPhone(s.Phone) ?? "",
            s.Purpose, SmsPurposeLabels.Of(s.Purpose), s.Content, s.RequestId, s.Status, s.Error, s.Attempts, s.QueuedAt, s.SentAt, s.DeliveredAt,
            s.SendLatencyMs, s.DeliveryLatencyMs)).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

// ---------- báo cáo trạng thái từ nhà cung cấp (webhook) ----------

/// <summary>A delivery report: the provider's id of the message (request_id) or ours (client_id), and whether it reached the phone.</summary>
public record SmsDeliveryReportCommand(string Provider, string? RequestId, Guid? ClientId, bool Delivered, string? Error) : IRequest<bool>;

public sealed class SmsDeliveryReportHandler(IApplicationDbContext db, IClock clock, ISmsMonitorFeed? feed = null)
    : IRequestHandler<SmsDeliveryReportCommand, bool>
{
    public async Task<bool> Handle(SmsDeliveryReportCommand r, CancellationToken ct)
    {
        SmsMessage? message = null;
        if (r.ClientId is { } clientId) message = await db.SmsMessages.FirstOrDefaultAsync(s => s.Id == clientId && s.Provider == r.Provider, ct);
        if (message is null && !string.IsNullOrWhiteSpace(r.RequestId))
            message = await db.SmsMessages.Where(s => s.Provider == r.Provider && s.RequestId == r.RequestId)
                .OrderByDescending(s => s.QueuedAt).ThenBy(s => s.Id).FirstOrDefaultAsync(ct);
        if (message is null) return false;
        message.ApplyReport(r.Delivered, r.Error, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        feed?.Changed();
        return true;
    }
}

/// <summary>
/// Reads a provider's delivery report into (request_id, client_id, delivered?). Field names differ by provider; the common ones are
/// tried in turn. A status that is neither delivered nor failed (still pending) gives null and is ignored.
/// </summary>
public static class SmsDeliveryReports
{
    private static readonly string[] RequestIdFields = ["SMSID", "SmsId", "smsid", "request_id", "requestId", "MessageId", "messageId"];
    private static readonly string[] ClientIdFields = ["RequestId", "client_id", "clientId", "ClientId"];
    private static readonly string[] StatusFields = ["SendStatus", "sendStatus", "status", "Status", "dlr_status", "DeliveryStatus"];
    private static readonly string[] ErrorFields = ["ErrorMessage", "error", "Error", "description", "Description"];

    // TODO-CONFIRM (Q27): eSMS SendStatus codes — 5 = gửi thành công, 3/4/6 = thất bại theo tài liệu eSMS; xác nhận lại với hợp đồng SMS
    private static readonly HashSet<string> DeliveredValues = new(StringComparer.OrdinalIgnoreCase) { "delivered", "delivrd", "success", "successful", "5" };
    private static readonly HashSet<string> FailedValues = new(StringComparer.OrdinalIgnoreCase)
        { "failed", "fail", "undeliv", "undelivered", "rejected", "expired", "error", "3", "4", "6" };

    public static (string? RequestId, Guid? ClientId, bool? Delivered, string? Error) Parse(IReadOnlyDictionary<string, string> fields, string? provider = null)
    {
        if (string.Equals(provider, "speedsms", StringComparison.OrdinalIgnoreCase)) return ParseSpeedSms(fields);
        string? First(string[] names) => names.Select(n => fields.TryGetValue(n, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null)
            .FirstOrDefault(v => v is not null);
        var status = First(StatusFields);
        bool? delivered = status is null ? null : DeliveredValues.Contains(status) ? true : FailedValues.Contains(status) ? false : null;
        var client = First(ClientIdFields);
        return (First(RequestIdFields), Guid.TryParse(client, out var id) ? id : null, delivered, First(ErrorFields));
    }

    /// <summary>
    /// SpeedSMS report: <c>{"type":"report","tranId":…,"phone":…,"status":0}</c>. Status 0 = tới máy, a positive code = thất bại,
    /// a negative one (or none) = still pending. TODO-CONFIRM(Q11): bảng mã trạng thái theo hợp đồng SpeedSMS.
    /// </summary>
    private static (string? RequestId, Guid? ClientId, bool? Delivered, string? Error) ParseSpeedSms(IReadOnlyDictionary<string, string> fields)
    {
        if (fields.TryGetValue("type", out var type) && !string.Equals(type, "report", StringComparison.OrdinalIgnoreCase)) return (null, null, null, null);
        var tranId = fields.TryGetValue("tranId", out var t) && !string.IsNullOrWhiteSpace(t) ? t.Trim() : null;
        bool? delivered = fields.TryGetValue("status", out var s) && int.TryParse(s, out var code)
            ? code == 0 ? true : code > 0 ? false : null
            : null;
        return (tranId, null, delivered, delivered == false ? $"SpeedSMS status {s}" : null);
    }
}
