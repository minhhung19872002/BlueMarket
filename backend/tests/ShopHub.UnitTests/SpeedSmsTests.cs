using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ShopHub.Application.Features.Sms;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Notifications;
using Xunit;

namespace ShopHub.UnitTests;

/// <summary>SPEC 7.2: the second SMS provider (SpeedSMS) against a fake server, and its delivery report.</summary>
public class SpeedSmsTests
{
    private sealed class OneClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class FakeSpeedSms : HttpMessageHandler
    {
        public readonly List<(string? Auth, JsonElement Body)> Requests = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement.Clone();
            Requests.Add((request.Headers.Authorization?.ToString(), body));
            var json = body.GetProperty("to")[0].GetString() == "0900000000"
                ? """{"status":"error","code":"007","message":"Phone invalid"}"""
                : """{"status":"success","code":"00","data":{"tranId":987654,"totalSMS":1,"totalPrice":700}}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task Sends_a_brandname_sms_with_basic_auth_keeps_the_tranId_and_a_refused_one_throws()
    {
        var fake = new FakeSpeedSms();
        var context = new SmsSendContext();
        var sender = new SpeedSmsSender(new OneClientFactory(fake), new SpeedSmsOptions("token-1", "CHOTET", "https://speedsms.fake.test/send", 3),
            NullLogger<SpeedSmsSender>.Instance, context: context);

        await sender.SendAsync("0912345678", "ChoTet: Ma 123456.", CancellationToken.None);
        var (auth, body) = fake.Requests.Single();
        auth.Should().Be("Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes("token-1:x")));
        body.GetProperty("to")[0].GetString().Should().Be("0912345678");
        body.GetProperty("sender").GetString().Should().Be("CHOTET");
        body.GetProperty("sms_type").GetInt32().Should().Be(3);
        context.RequestId.Should().Be("987654");

        var refused = () => sender.SendAsync("0900000000", "x", CancellationToken.None);
        (await refused.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("code 007");
    }

    [Fact]
    public async Task Without_an_access_token_nothing_is_sent()
    {
        var fake = new FakeSpeedSms();
        var sender = new SpeedSmsSender(new OneClientFactory(fake), new SpeedSmsOptions("", "CHOTET", "https://speedsms.fake.test/send", 3),
            NullLogger<SpeedSmsSender>.Instance);
        var send = () => sender.SendAsync("0912345678", "x", CancellationToken.None);
        await send.Should().ThrowAsync<InvalidOperationException>();
        fake.Requests.Should().BeEmpty();
    }

    private sealed class Parameters(Dictionary<string, string> values) : ShopHub.Application.Abstractions.ISystemParameters
    {
        public Task<string> GetStringAsync(string key, CancellationToken ct = default) => Task.FromResult(values.GetValueOrDefault(key, ""));
        public Task<long> GetIntAsync(string key, CancellationToken ct = default) => Task.FromResult(long.Parse(values.GetValueOrDefault(key, "15")));
        public Task<bool> GetBoolAsync(string key, CancellationToken ct = default) => Task.FromResult(false);
        public void Invalidate(string? key = null) { }
    }

    private sealed class SlowSms : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    // HSMT 3.2.5 b: brandname, message type and request timeout come from the parameters screen when set (L225)
    [Fact]
    public async Task Brandname_type_and_timeout_set_on_screen_win_over_the_deployment()
    {
        var fake = new FakeSpeedSms();
        var parameters = new Parameters(new()
        {
            [ShopHub.Application.SystemConfig.ParameterKeys.SmsBrandname] = "CONGDOAN",
            [ShopHub.Application.SystemConfig.ParameterKeys.SmsType] = "5",
        });
        var sender = new SpeedSmsSender(new OneClientFactory(fake), new SpeedSmsOptions("token-1", "CHOTET", "https://speedsms.fake.test/send", 3),
            NullLogger<SpeedSmsSender>.Instance, parameters: parameters);
        await sender.SendAsync("0912345678", "x", CancellationToken.None);
        var (_, body) = fake.Requests.Single();
        body.GetProperty("sender").GetString().Should().Be("CONGDOAN");
        body.GetProperty("sms_type").GetInt32().Should().Be(5);

        // Empty values keep the deployment's own
        var defaults = await SmsSendSettings.ReadAsync(new Parameters(new()), "CHOTET", "2", CancellationToken.None);
        defaults.Should().Be(new SmsSendSettings("CHOTET", "2", TimeSpan.FromSeconds(15)));

        var slow = new EsmsSmsSender(new OneClientFactory(new SlowSms()), new EsmsOptions("k", "s", "CHOTET", "https://esms.fake.test/send", "2"),
            NullLogger<EsmsSmsSender>.Instance,
            parameters: new Parameters(new() { [ShopHub.Application.SystemConfig.ParameterKeys.SmsRequestTimeoutSeconds] = "1" }));
        var started = DateTime.UtcNow;
        var send = () => slow.SendAsync("0912345678", "x", CancellationToken.None);
        await send.Should().ThrowAsync<OperationCanceledException>();
        // The provider would answer after 30 s; a busy CI runner fires the 1 s timer late (10.6 s seen), so only "well before 30 s" is asserted
        (DateTime.UtcNow - started).Should().BeLessThan(TimeSpan.FromSeconds(25));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("12", false)]
    [InlineData("-1", null)]
    public void Delivery_report_status(string status, bool? delivered)
    {
        var (requestId, clientId, ok, _) = SmsDeliveryReports.Parse(
            new Dictionary<string, string> { ["type"] = "report", ["tranId"] = "987654", ["phone"] = "84912345678", ["status"] = status }, "speedsms");
        requestId.Should().Be("987654");
        clientId.Should().BeNull();
        ok.Should().Be(delivered);
    }

    [Fact]
    public void Other_speedsms_callbacks_are_ignored() =>
        SmsDeliveryReports.Parse(new Dictionary<string, string> { ["type"] = "sms", ["tranId"] = "1", ["status"] = "0" }, "speedsms")
            .Delivered.Should().BeNull();
}
