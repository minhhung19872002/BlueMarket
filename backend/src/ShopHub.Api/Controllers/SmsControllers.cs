using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Sms;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;

namespace ShopHub.Api.Controllers;

// SPEC 7.2: màn hình giám sát SMS và webhook báo cáo trạng thái tin của nhà cung cấp

[Route("api/admin/sms")]
public sealed class AdminSmsController : ApiControllerBase
{
    // Totals only (phones masked): SYS.SMS.STATS, which the operator's technical staff (TECH_OPS) hold too
    [HttpGet("monitor")]
    [RequirePermission(Permissions.SmsStats)]
    [ProducesResponseType<ApiResponse<SmsMonitorDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Monitor([FromQuery] SmsMonitorQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [PersonalData(PersonalDataUse.View, "sms_messages")]
    [HttpGet("messages")]
    [RequirePermission(Permissions.SmsMonitor)]
    [ProducesResponseType<ApiResponse<PagedResult<SmsMessageRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Messages([FromQuery] SmsMessageListQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));
}

[Route("api/sms/callback")]
public sealed class SmsCallbackController(ISecretStore secrets, ISystemParameters parameters) : ApiControllerBase
{
    /// <summary>
    /// Delivery report from the SMS provider. Authenticated by the secret token in the URL (SMS.CALLBACK_TOKEN) and, when configured,
    /// the provider's addresses (SMS.CALLBACK_IPS). Without a token configured the webhook does not exist (404).
    /// </summary>
    [HttpPost("{provider}")]
    [AllowAnonymous]
    public async Task<IActionResult> Report(string provider, [FromQuery] string? token, CancellationToken ct)
    {
        var expected = await secrets.GetAsync(SecretKeys.SmsCallbackToken, ct);
        if (string.IsNullOrEmpty(expected)) return NotFound();
        if (token is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(token)))
            return Unauthorized();
        var allowed = (await parameters.GetStringAsync(ParameterKeys.SmsCallbackIps, ct))
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var ip = HttpContext.Connection.RemoteIpAddress;
        if (allowed.Length > 0 && (ip is null || !allowed.Any(a => IPAddress.TryParse(a, out var x) && x.MapToIPv6().Equals(ip.MapToIPv6()))))
            return StatusCode(StatusCodes.Status403Forbidden);

        var hook = await InboundWebhooks.ReadAsync(Request, ct);
        var reports = Fields(hook.Body).ToList();
        var applied = 0;
        foreach (var fields in reports)
        {
            var (requestId, clientId, delivered, error) = SmsDeliveryReports.Parse(fields, provider);
            if (delivered is null || (requestId is null && clientId is null)) continue;
            if (await Sender.Send(new SmsDeliveryReportCommand(provider.ToLowerInvariant(), requestId, clientId, delivered.Value, error), ct)) applied++;
        }
        return Ok(new { code = 200, received = reports.Count, applied });
    }

    /// <summary>One report (JSON object or form) or several (JSON array); values flattened to strings.</summary>
    private static IEnumerable<IReadOnlyDictionary<string, string>> Fields(string body)
    {
        var trimmed = body.TrimStart();
        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            JsonElement root;
            try { root = JsonDocument.Parse(trimmed).RootElement; }
            catch (JsonException) { yield break; }
            var items = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : [root];
            foreach (var item in items.Where(i => i.ValueKind == JsonValueKind.Object))
                yield return item.EnumerateObject().ToDictionary(p => p.Name,
                    p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString(), StringComparer.Ordinal);
            yield break;
        }
        yield return QueryHelpers.ParseQuery(trimmed).ToDictionary(p => p.Key, p => p.Value.ToString(), StringComparer.Ordinal);
    }
}
