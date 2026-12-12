using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// ATTT 4.4 (Phase 17 item 38): business keys — the Google client ID and the payment gateways' merchant keys — are typed on
/// the "Khoá bí mật" screen and take effect without a redeploy; the environment variable only remains the fallback.
/// </summary>
[Collection(ApiCollection.Name)]
public class BusinessKeysTests(ApiFactory factory)
{
    private const string OtherClientId = "khoa-man-hinh.apps.googleusercontent.com";
    private const string OtherVnPaySecret = "VNPAYSECRETTYPEDONTHESCREEN0123456";

    [Fact]
    public async Task The_google_client_id_typed_on_the_secrets_screen_replaces_the_environment_one()
    {
        var admin = await factory.CreateUserAsync(Permissions.SecurityManage);
        var anon = factory.CreateClient();
        async Task<string?> ProvidersAsync() =>
            (await (await anon.GetAsync("/api/auth/providers")).ReadEnvelopeAsync()).Data.GetProperty("googleClientId").GetString();

        (await ProvidersAsync()).Should().Be(FakeGoogle.ClientId, "biến môi trường là giá trị dự phòng");
        try
        {
            (await admin.Client.PutAsJsonAsync("/api/admin/security/secrets/GOOGLE.CLIENT_ID", new { value = OtherClientId }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await ProvidersAsync()).Should().Be(OtherClientId);

            var sub = Guid.NewGuid().ToString("N");
            var email = $"k{sub[..10]}@gmail.test";
            var old = await anon.PostAsJsonAsync("/api/auth/google",
                new { idToken = FakeGoogle.IdToken(sub, email), device = "Chrome thử", acceptTerms = true });
            old.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "token cấp cho client cũ không còn được nhận");

            var current = await anon.PostAsJsonAsync("/api/auth/google",
                new { idToken = FakeGoogle.IdToken(sub, email, audience: OtherClientId), device = "Chrome thử", acceptTerms = true });
            current.StatusCode.Should().Be(HttpStatusCode.OK, await current.Content.ReadAsStringAsync());
        }
        finally
        {
            await admin.Client.DeleteAsync("/api/admin/security/secrets/GOOGLE.CLIENT_ID");
        }
        (await ProvidersAsync()).Should().Be(FakeGoogle.ClientId);
    }

    private static int _txn = 14_123_000;

    // A new transaction number each time: the same one again is answered "02" (already confirmed) whatever the key
    private static string VnPayIpn(string secret, Guid paymentId)
    {
        var fields = new Dictionary<string, string>
        {
            ["vnp_Amount"] = "10000000", ["vnp_OrderInfo"] = "Thanh toan don hang", ["vnp_PayDate"] = "20261213103000", ["vnp_ResponseCode"] = "00",
            ["vnp_TmnCode"] = FakeProviders.VnPayTmn, ["vnp_TransactionNo"] = Interlocked.Increment(ref _txn).ToString(), ["vnp_TransactionStatus"] = "00",
            ["vnp_TxnRef"] = paymentId.ToString("N"),
        };
        var data = FakeProviders.VnPayHashData(fields);
        var hash = Convert.ToHexString(HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(data))).ToLowerInvariant();
        return $"/api/payments/webhooks/vnpay?{data}&vnp_SecureHashType=HmacSHA512&vnp_SecureHash={hash}";
    }

    private async Task<string> RspCodeAsync(string url)
    {
        var res = await factory.CreateClient().GetAsync(url);
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        return JsonNode.Parse(await res.Content.ReadAsStringAsync())!["RspCode"]!.GetValue<string>();
    }

    [Fact]
    public async Task A_payment_gateway_key_typed_on_the_secrets_screen_signs_and_checks_from_the_next_notification()
    {
        var admin = await factory.CreateUserAsync(Permissions.SecurityManage);
        var unknown = Guid.NewGuid();
        // Environment keys: a notification signed with them is authentic (unknown payment → "01", not "97" bad checksum)
        (await RspCodeAsync(VnPayIpn(FakeProviders.VnPaySecret, unknown))).Should().Be("01");
        try
        {
            (await admin.Client.PutAsJsonAsync("/api/admin/security/secrets/VNPAY.HASH_SECRET", new { value = OtherVnPaySecret }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await RspCodeAsync(VnPayIpn(FakeProviders.VnPaySecret, unknown))).Should().Be("97", "khoá môi trường đã bị thay bằng khoá trên màn hình");
            (await RspCodeAsync(VnPayIpn(OtherVnPaySecret, unknown))).Should().Be("01");
        }
        finally
        {
            await admin.Client.DeleteAsync("/api/admin/security/secrets/VNPAY.HASH_SECRET");
        }
        (await RspCodeAsync(VnPayIpn(FakeProviders.VnPaySecret, unknown))).Should().Be("01");

        // The secrets screen lists the merchant keys, the values never come back
        var secrets = (await (await admin.Client.GetAsync("/api/admin/security/secrets")).ReadEnvelopeAsync()).Data;
        var keys = secrets.EnumerateArray().Select(s => s.GetProperty("key").GetString()).ToList();
        keys.Should().Contain(["GOOGLE.CLIENT_ID", "VNPAY.TMN_CODE", "VNPAY.HASH_SECRET", "MOMO.PARTNER_CODE", "MOMO.ACCESS_KEY", "MOMO.SECRET_KEY",
            "ZALOPAY.APP_ID", "ZALOPAY.KEY1", "ZALOPAY.KEY2"]);
        secrets.GetRawText().Should().NotContain(FakeProviders.VnPaySecret);
    }
}
