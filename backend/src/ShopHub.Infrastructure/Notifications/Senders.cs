using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.SystemConfig;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Outbox;
using ShopHub.Infrastructure.Persistence;
using StackExchange.Redis;

namespace ShopHub.Infrastructure.Notifications;

public interface ISmsSender
{
    Task SendAsync(string to, string text, CancellationToken ct);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string html, CancellationToken ct);
}

/// <summary>Writes the SMS to sys.simulated_sms instead of a carrier — same contract, viewable for demos/tests.</summary>
public sealed class SimulatedSmsSender(ShopHubDbContext db, IClock clock) : ISmsSender
{
    public async Task SendAsync(string to, string text, CancellationToken ct)
    {
        db.SimulatedSms.Add(new SimulatedSms(to, text, clock.UtcNow));
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// eSMS brandname SMS (G3) — on with SH_SMS_PROVIDER=esms. eSMS answers HTTP 200 with CodeResult "100" when it accepted
/// the message; anything else throws so the outbox retries the message.
/// </summary>
public sealed class EsmsSmsSender(IHttpClientFactory http, EsmsOptions options, Microsoft.Extensions.Logging.ILogger<EsmsSmsSender> logger,
    ISecretStore? secrets = null, SmsSendContext? context = null, ShopHubSettings? settings = null, ISystemParameters? parameters = null) : ISmsSender
{
    public const string HttpClientName = "esms";
    // eSMS reads the field names as written (ApiKey, Phone…), not camelCase
    private static readonly JsonSerializerOptions Exact = new() { PropertyNamingPolicy = null };

    public async Task SendAsync(string to, string text, CancellationToken ct)
    {
        // Keys typed in the admin screen win over the environment (ATTT 4.4)
        var apiKey = (secrets is null ? null : await secrets.GetAsync(SecretKeys.EsmsApiKey, ct)) ?? NonEmpty(options.ApiKey);
        var secretKey = (secrets is null ? null : await secrets.GetAsync(SecretKeys.EsmsSecretKey, ct)) ?? NonEmpty(options.SecretKey);
        if (apiKey is null || secretKey is null)
            throw new InvalidOperationException("Chưa cấu hình khoá eSMS (Quản trị → Chính sách bảo mật → Khoá bí mật, hoặc SH_ESMS_API_KEY / SH_ESMS_SECRET_KEY).");
        // SPEC 7.2: our id as RequestId (client_id, eSMS drops a repeat of it) and the delivery-report webhook when one is configured
        var callbackToken = secrets is null ? null : await secrets.GetAsync(SecretKeys.SmsCallbackToken, ct);
        var callbackUrl = settings?.Providers.CallbackBaseUrl is { } baseUrl && callbackToken is not null
            ? $"{baseUrl}/api/sms/callback/esms?token={Uri.EscapeDataString(callbackToken)}" : null;
        var send = await SmsSendSettings.ReadAsync(parameters, options.Brandname, options.SmsType, ct);
        using var timeout = send.Timeout(ct);
        using var response = await http.CreateClient(HttpClientName).PostAsJsonAsync(options.Endpoint, new
        {
            ApiKey = apiKey, SecretKey = secretKey, Phone = to, Content = text, Brandname = send.Brandname, SmsType = send.SmsType,
            RequestId = context?.ClientId?.ToString("N"), CallbackUrl = callbackUrl,
        }, Exact, timeout.Token);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
        var code = body.TryGetProperty("CodeResult", out var c) ? c.ToString() : null;
        if (code != "100")
        {
            // Never the phone number or the text (OTP) in the log
            var reason = body.TryGetProperty("ErrorMessage", out var m) ? m.GetString() : null;
            throw new InvalidOperationException($"eSMS từ chối tin nhắn (CodeResult {code ?? "?"}): {reason}");
        }
        var smsId = body.TryGetProperty("SMSID", out var id) ? id.ToString() : null;
        if (context is not null) context.RequestId = smsId;
        logger.LogDebug("eSMS accepted SMS {SmsId}", smsId ?? "?");
    }

    private static string? NonEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

/// <summary>
/// SpeedSMS brandname SMS — the second provider of SPEC 7.2, on with SH_SMS_PROVIDER=speedsms. Authenticated with the access
/// token as the Basic-auth user name; answers <c>{"status":"success","data":{"tranId":…}}</c> when it accepted the message,
/// anything else throws so the outbox retries. The delivery-report URL is set once in the SpeedSMS dashboard
/// (<c>/api/sms/callback/speedsms?token=…</c>); the report carries the tranId we keep as request_id.
/// </summary>
public sealed class SpeedSmsSender(IHttpClientFactory http, SpeedSmsOptions options, ILogger<SpeedSmsSender> logger,
    ISecretStore? secrets = null, SmsSendContext? context = null, ISystemParameters? parameters = null) : ISmsSender
{
    public const string HttpClientName = "speedsms";

    public async Task SendAsync(string to, string text, CancellationToken ct)
    {
        // Key typed in the admin screen wins over the environment (ATTT 4.4)
        var token = (secrets is null ? null : await secrets.GetAsync(SecretKeys.SpeedSmsAccessToken, ct))
                    ?? (string.IsNullOrWhiteSpace(options.AccessToken) ? null : options.AccessToken);
        if (token is null)
            throw new InvalidOperationException("Chưa cấu hình khoá SpeedSMS (Quản trị → Chính sách bảo mật → Khoá bí mật, hoặc SH_SPEEDSMS_ACCESS_TOKEN).");
        var send = await SmsSendSettings.ReadAsync(parameters, options.Brandname, options.SmsType.ToString(System.Globalization.CultureInfo.InvariantCulture), ct);
        var smsType = int.TryParse(send.SmsType, out var parsedType) ? parsedType : options.SmsType;
        using var timeout = send.Timeout(ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint)
        {
            // TODO-CONFIRM(Q11): sms_type 3 = brandname theo tài liệu SpeedSMS; xác nhận loại tin khi ký hợp đồng
            Content = JsonContent.Create(new { to = new[] { to }, content = text, sms_type = smsType, sender = send.Brandname }),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes($"{token}:x")));
        using var response = await http.CreateClient(HttpClientName).SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
        var status = body.TryGetProperty("status", out var st) ? st.GetString() : null;
        if (!string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
        {
            // Never the phone number or the text (OTP) in the log
            var code = body.TryGetProperty("code", out var c) ? c.ToString() : "?";
            var reason = body.TryGetProperty("message", out var m) ? m.ToString() : null;
            throw new InvalidOperationException($"SpeedSMS từ chối tin nhắn (code {code}): {reason}");
        }
        var tranId = body.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object && data.TryGetProperty("tranId", out var t)
            ? t.ToString() : null;
        if (context is not null) context.RequestId = tranId;
        logger.LogDebug("SpeedSMS accepted SMS {TranId}", tranId ?? "?");
    }
}

/// <summary>
/// HSMT 3.2.5 b: brandname, message type and request timeout of the SMS providers, set on the parameters screen; an empty
/// brandname / type keeps the value of the deployment (SH_*_BRANDNAME / SH_*_SMS_TYPE). Retries are the outbox's
/// (JOB.OUTBOX_MAX_ATTEMPTS); OTP messages kick the dispatcher at once, so they never wait behind a batch.
/// </summary>
public sealed record SmsSendSettings(string Brandname, string SmsType, TimeSpan RequestTimeout)
{
    public static async Task<SmsSendSettings> ReadAsync(ISystemParameters? parameters, string brandname, string smsType, CancellationToken ct)
    {
        if (parameters is null) return new SmsSendSettings(brandname, smsType, TimeSpan.FromSeconds(15));
        var configuredBrandname = (await parameters.GetStringAsync(ParameterKeys.SmsBrandname, ct)).Trim();
        var configuredType = (await parameters.GetStringAsync(ParameterKeys.SmsType, ct)).Trim();
        var seconds = Math.Clamp(await parameters.GetIntAsync(ParameterKeys.SmsRequestTimeoutSeconds, ct), 1, 60);
        return new SmsSendSettings(configuredBrandname.Length > 0 ? configuredBrandname : brandname,
            configuredType.Length > 0 ? configuredType : smsType, TimeSpan.FromSeconds(seconds));
    }

    // A token that also fires after RequestTimeout; a timeout then fails the message (the caller's token is not cancelled)
    public CancellationTokenSource Timeout(CancellationToken ct)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        source.CancelAfter(RequestTimeout);
        return source;
    }
}

public sealed class SmtpEmailSender(ShopHubSettings settings, ISecretStore? secrets = null) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string html, CancellationToken ct)
    {
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(settings.SmtpFrom));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = html }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(settings.SmtpHost, settings.SmtpPort, SecureSocketOptions.Auto, ct);
        // Sign in when the server needs it: account and password from the admin screen or SH_SMTP_USER / SH_SMTP_PASSWORD
        if (secrets is not null && await secrets.GetAsync(SecretKeys.SmtpUsername, ct) is { } user
            && await secrets.GetAsync(SecretKeys.SmtpPassword, ct) is { } password)
            await client.AuthenticateAsync(user, password, ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
    }
}

public sealed class SmsOutboxHandler(ISmsSender sender, SmsSendContext context) : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => OutboxTypes.NotifySms;

    public async Task HandleAsync(string payload, CancellationToken ct)
    {
        var sms = JsonSerializer.Deserialize<SmsPayload>(payload, Json) ?? throw new InvalidOperationException("Nội dung SMS rỗng.");
        context.Purpose = sms.Purpose;
        context.LogText = sms.LogText;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            await sender.SendAsync(sms.To, sms.Text, ct);
            Application.Common.AppMetrics.Sms(sms.Purpose, true, watch.Elapsed);
        }
        catch
        {
            Application.Common.AppMetrics.Sms(sms.Purpose, false, watch.Elapsed);
            throw;
        }
    }
}

/// <summary>UC63: sends a CRM campaign in the background (after the "Gửi" commit).</summary>
public sealed class CampaignDeliverHandler(Application.Features.Crm.CampaignDelivery delivery) : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => OutboxTypes.CrmCampaignDeliver;

    public Task HandleAsync(string payload, CancellationToken ct)
    {
        var p = JsonSerializer.Deserialize<Application.Features.Crm.CampaignDeliverPayload>(payload, Json) ?? throw new InvalidOperationException("Tin outbox rỗng.");
        return delivery.DeliverAsync(p.CampaignId, ct);
    }
}

public sealed class EmailOutboxHandler(IEmailSender sender) : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => OutboxTypes.NotifyEmail;

    public Task HandleAsync(string payload, CancellationToken ct)
    {
        var mail = JsonSerializer.Deserialize<EmailPayload>(payload, Json) ?? throw new InvalidOperationException("Nội dung email rỗng.");
        return sender.SendAsync(mail.To, mail.Subject, mail.Html, ct);
    }
}

// Tell every instance to drop cached session state for this user/session
public sealed class SessionsChangedHandler(IConnectionMultiplexer redis) : IOutboxHandler
{
    public static readonly RedisChannel Channel = RedisChannel.Literal("sh:iam:sessions-changed");

    public string Type => OutboxTypes.SessionsChanged;

    public async Task HandleAsync(string payload, CancellationToken ct) =>
        await redis.GetSubscriber().PublishAsync(Channel, payload);
}

public sealed class SessionsChangedSubscriber(IConnectionMultiplexer redis, ISessionValidator validator)
    : Microsoft.Extensions.Hosting.IHostedService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await redis.GetSubscriber().SubscribeAsync(SessionsChangedHandler.Channel, (_, value) =>
            {
                if (value.IsNullOrEmpty) return;
                var data = JsonSerializer.Deserialize<SessionsChangedPayload>(value.ToString(), Json);
                if (data is null) return;
                if (data.SessionId is { } sid) validator.InvalidateSession(sid);
                else validator.InvalidateUser(data.UserId);
            });
        }
        catch (RedisException)
        {
            // Redis down: cached entries still expire after 30 s
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Wakes an in-process dispatcher right after commit, so an OTP SMS goes out in milliseconds rather than at the
/// next Hangfire poll (15 s) or cron tick (1 min). The recurring job stays as the safety net; parallel dispatchers
/// on several instances never collide thanks to FOR UPDATE SKIP LOCKED.
/// Two lanes: urgent messages (OTP SMS, email, session cut-offs) have their own loop, so they never wait for the
/// general lane to finish a batch of slow search syncs (L231, HSMT 3.2.5 c — OTP within 3–5 s).
/// </summary>
public sealed class ImmediateOutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    ShopHubSettings settings,
    ILogger<ImmediateOutboxDispatcher> logger) : BackgroundService, IOutboxSignal
{
    private readonly SemaphoreSlim _urgent = new(0, 1);
    private readonly SemaphoreSlim _general = new(0, 1);

    public void Kick()
    {
        // With background jobs disabled (integration tests) the dispatcher is invoked explicitly by the caller
        if (!settings.JobsEnabled) return;
        Signal(_urgent);
        Signal(_general);
    }

    private static void Signal(SemaphoreSlim signal)
    {
        if (signal.CurrentCount != 0) return;
        try { signal.Release(); }
        catch (SemaphoreFullException) { /* already signalled */ }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(
        LaneAsync(_urgent, async (d, ct) =>
        {
            // Drain the urgent messages; stop on a failure (the cron job retries later, never a tight retry loop)
            for (var i = 0; i < 100; i++)
            {
                var r = await d.DispatchUrgentAsync(ct);
                if (r.Processed == 0 || r.Failed > 0) break;
            }
        }, stoppingToken),
        LaneAsync(_general, (d, ct) => d.DispatchAsync(ct), stoppingToken));

    private async Task LaneAsync(SemaphoreSlim signal, Func<OutboxDispatcher, CancellationToken, Task> dispatch, CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            await signal.WaitAsync(stoppingToken);
            try
            {
                using var scope = scopeFactory.CreateScope();
                await dispatch(scope.ServiceProvider.GetRequiredService<OutboxDispatcher>(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // The cron job will retry; never let the loop die
                logger.LogWarning(ex, "Immediate outbox dispatch failed");
            }
        }
    }
}
