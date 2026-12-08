using Prometheus;

namespace ShopHub.Application.Common;

/// <summary>
/// Business metrics on /metrics (spec 10 giám sát: đơn hàng/phút, OTP/phút, độ trễ gửi OTP). Phone numbers and IPs
/// never become labels; per-number abuse is refused by the OTP limits and shows here as shophub_otp_rejected_total.
/// </summary>
public static class AppMetrics
{
    private static readonly Counter OtpIssued = Metrics.CreateCounter("shophub_otp_issued_total", "OTP codes issued, by purpose", "purpose");
    private static readonly Counter OtpRejected = Metrics.CreateCounter("shophub_otp_rejected_total", "OTP requests refused by a limit, by reason", "reason");
    private static readonly Counter SmsSent = Metrics.CreateCounter("shophub_sms_sent_total", "SMS handed to the provider, by purpose and outcome", "purpose", "outcome");
    private static readonly Histogram SmsLatency = Metrics.CreateHistogram("shophub_sms_send_seconds", "Time to hand one SMS to the provider",
        new HistogramConfiguration { LabelNames = ["purpose"], Buckets = [0.1, 0.25, 0.5, 1, 2, 3, 5, 10, 30] });
    private static readonly Counter OrdersPlaced = Metrics.CreateCounter("shophub_orders_placed_total", "Orders placed (one checkout can make several), by payment method", "payment");

    public static void OtpIssuedFor(string purpose) => OtpIssued.WithLabels(purpose).Inc();
    public static void OtpRefused(string reason) => OtpRejected.WithLabels(reason).Inc();

    public static void Sms(string? purpose, bool ok, TimeSpan elapsed)
    {
        var p = purpose ?? "OTHER";
        SmsSent.WithLabels(p, ok ? "ok" : "failed").Inc();
        SmsLatency.WithLabels(p).Observe(elapsed.TotalSeconds);
    }

    public static void Orders(int count, string paymentMethod) => OrdersPlaced.WithLabels(paymentMethod).Inc(count);
}
