using FluentAssertions;
using ShopHub.Application.Features.Sms;
using ShopHub.Domain.SystemConfig;
using ShopHub.Infrastructure.Notifications;

namespace ShopHub.UnitTests;

public class SmsMonitorTests
{
    private static readonly DateTimeOffset Queued = new(2027, 1, 10, 3, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("ChoTet: ma OTP cua ban la 482913, het han sau 5 phut", "ChoTet: ma OTP cua ban la ******, het han sau 5 phut")]
    [InlineData("Ma 123456 va 12345678", "Ma ****** va 12345678")]
    [InlineData("Phieu 500,000d han 15/02/2027", "Phieu 500,000d han 15/02/2027")]
    [InlineData("SDT 0912345678", "SDT 0912345678")]
    public void Codes_are_masked_but_dates_amounts_and_phone_numbers_are_kept(string text, string expected) =>
        SmsMessage.MaskSecrets(text).Should().Be(expected);

    [Fact]
    public void Status_flow_and_latency()
    {
        var sms = new SmsMessage(Guid.NewGuid(), "esms", "0912345678", SmsPurposes.Otp("Login"), "OTP 123456", Queued);
        sms.MarkAttemptFailed("timeout");
        sms.Status.Should().Be(SmsStatus.Failed);
        sms.Attempts.Should().Be(1);

        sms.MarkSent("R1", delivered: false, Queued.AddMilliseconds(1500));
        sms.Status.Should().Be(SmsStatus.Sent);
        sms.Error.Should().BeNull();
        sms.SendLatencyMs.Should().Be(1500);
        sms.Attempts.Should().Be(2);

        sms.ApplyReport(true, null, Queued.AddSeconds(4));
        sms.Status.Should().Be(SmsStatus.Delivered);
        sms.DeliveryLatencyMs.Should().Be(4000);

        sms.ApplyReport(false, "late", Queued.AddSeconds(9));
        sms.Status.Should().Be(SmsStatus.Delivered, "a late failure does not undo a delivery");
    }

    [Fact]
    public void Failure_report_marks_failed_with_reason()
    {
        var sms = new SmsMessage(Guid.NewGuid(), "esms", "0912345678", SmsPurposes.Notification, "x", Queued);
        sms.MarkSent("R2", false, Queued.AddSeconds(1));
        sms.ApplyReport(false, null, Queued.AddSeconds(2));
        sms.Status.Should().Be(SmsStatus.Failed);
        sms.Error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Stable_id_per_outbox_message_and_phone()
    {
        var message = Guid.NewGuid();
        TrackedSmsSender.StableId(message, "0912345678").Should().Be(TrackedSmsSender.StableId(message, "0912345678"));
        TrackedSmsSender.StableId(message, "0912345678").Should().NotBe(TrackedSmsSender.StableId(message, "0987654321"));
        TrackedSmsSender.StableId(message, "0912345678").Should().NotBe(TrackedSmsSender.StableId(Guid.NewGuid(), "0912345678"));
    }

    [Fact]
    public void Delivery_reports_of_several_shapes()
    {
        var client = Guid.NewGuid();
        SmsDeliveryReports.Parse(new Dictionary<string, string> { ["SMSID"] = "abc", ["SendStatus"] = "5" })
            .Should().Be(("abc", (Guid?)null, (bool?)true, (string?)null));
        SmsDeliveryReports.Parse(new Dictionary<string, string> { ["client_id"] = client.ToString("N"), ["status"] = "UNDELIV", ["error"] = "Sai số" })
            .Should().Be(((string?)null, (Guid?)client, (bool?)false, "Sai số"));
        SmsDeliveryReports.Parse(new Dictionary<string, string> { ["SMSID"] = "abc", ["SendStatus"] = "2" }).Delivered
            .Should().BeNull("still pending");
    }

    [Theory]
    [InlineData("OTP.Login", "OTP đăng nhập")]
    [InlineData("OTP.GiftVoucher", "OTP phiếu quà tặng")]
    [InlineData("OTP.Whatever", "OTP khác")]
    [InlineData("GIFT.ISSUED", "Báo nhận phiếu quà tặng")]
    [InlineData("NOTIFY", "Thông báo")]
    public void Purpose_labels(string purpose, string label) => SmsPurposeLabels.Of(purpose).Should().Be(label);
}
