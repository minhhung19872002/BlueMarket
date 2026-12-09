using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;

namespace ShopHub.Api.Security;

/// <summary>
/// An endpoint whose successful call is written to iam.audit_logs by <see cref="AccessAuditFilter"/> — who, what, IP, the
/// reason sent in <c>X-Access-Reason</c> (URL-encoded) — so the audit is declared once on the action, not coded in each one.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public abstract class AuditedAccessAttribute(string action, string entity, string? idRouteValue) : Attribute
{
    public string Action { get; } = action;
    public string Entity { get; } = entity;
    // Route value naming the record (id, code, userId…); none for lists and exports
    public string? IdRouteValue { get; } = idRouteValue;
}

public enum PersonalDataUse
{
    View,
    Export,
}

/// <summary>
/// HSMT 3.1 / NĐ 13/2023: an internal account opens the detail of, or exports, members' personal data (orders, members,
/// gift vouchers, CRM 360°, chat). PersonalDataAuditCoverageTests requires it on every such admin endpoint.
/// </summary>
public sealed class PersonalDataAttribute(PersonalDataUse use, string entity, string? idRouteValue = null)
    : AuditedAccessAttribute(use == PersonalDataUse.View ? AuditActions.ViewPersonalData : AuditActions.ExportPersonalData, entity, idRouteValue)
{
    public PersonalDataUse Use { get; } = use;
}

/// <summary>HSMT 3.1: a search of the logs ("mọi lần tra cứu log cũng ghi audit_logs").</summary>
public sealed class LogSearchAttribute(string entity) : AuditedAccessAttribute(AuditActions.SearchSystemLog, entity, null);

/// <summary>Writes the audit row of an <see cref="AuditedAccessAttribute"/> endpoint once it answered without error.</summary>
public sealed partial class AccessAuditFilter(IServiceScopeFactory scopes) : IAsyncActionFilter
{
    public const string ReasonHeader = "X-Access-Reason";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        var marker = context.ActionDescriptor.EndpointMetadata.OfType<AuditedAccessAttribute>().FirstOrDefault();
        if (marker is null || executed.Exception is not null && !executed.ExceptionHandled) return;
        var status = executed.Result is IStatusCodeActionResult { StatusCode: { } code } ? code : context.HttpContext.Response.StatusCode;
        if (status >= 400) return;

        var http = context.HttpContext;
        var entityId = marker.IdRouteValue is { } key ? context.RouteData.Values[key]?.ToString() : null;
        var detail = JsonSerializer.Serialize(new
        {
            reason = Reason(http.Request),
            method = http.Request.Method,
            path = http.Request.Path.Value,
            query = http.Request.QueryString.HasValue ? MaskDigits(http.Request.QueryString.Value!) : null,
            breakGlass = http.User.FindFirst(BreakGlassClaims.Grant)?.Value,
        });
        // A scope of its own: the request's DbContext may hold changes a failed handler never saved
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = scope.ServiceProvider.GetRequiredService<ICurrentUser>();
        db.AuditLogs.Add(new AuditLog(user.UserId, Cut(user.IpAddress, 64), Cut(user.UserAgent, 500), marker.Action, marker.Entity, Cut(entityId, 100), null,
            detail, scope.ServiceProvider.GetRequiredService<IClock>().UtcNow));
        await db.SaveChangesAsync(http.RequestAborted);
    }

    private static string? Reason(HttpRequest request)
    {
        var raw = request.Headers[ReasonHeader].ToString();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try { raw = Uri.UnescapeDataString(raw); }
        catch (UriFormatException) { }
        return Cut(raw.Trim(), 500);
    }

    // A phone number or an ID card in a filter is not copied into the journal in full
    private static string MaskDigits(string query) => LongNumber().Replace(query, m => m.Value[..3] + new string('*', m.Value.Length - 6) + m.Value[^3..]);

    [GeneratedRegex(@"\d{8,}")]
    private static partial Regex LongNumber();

    private static string? Cut(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}

public static class BreakGlassClaims
{
    // Id of the break-glass grant whose permissions were added to this request's principal
    public const string Grant = "bg";
}

/// <summary>
/// Adds the permissions of an approved, unexpired break-glass grant to the request's principal (HSMT 3.1). Evaluated on
/// every request, so the grant ends exactly at its expiry even though the access token was issued before. Only accounts
/// that may ask for break-glass (SYS.BREAKGLASS.REQUEST) are looked up.
/// </summary>
public sealed class BreakGlassClaimsTransformation(BreakGlassRuntime runtime) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || principal.HasClaim(c => c.Type == BreakGlassClaims.Grant)
            || !principal.HasClaim(Permissions.ClaimType, Permissions.BreakGlassRequest)
            || !Guid.TryParse(principal.FindFirst("sub")?.Value, out var userId))
            return principal;

        var grant = await runtime.FindActiveAsync(userId, CancellationToken.None);
        if (grant is null) return principal;
        var extra = new ClaimsIdentity(grant.Permissions.Select(p => new Claim(Permissions.ClaimType, p))
            .Append(new Claim(BreakGlassClaims.Grant, grant.Id.ToString())));
        var clone = principal.Clone();
        clone.AddIdentity(extra);
        return clone;
    }
}

/// <summary>Every request made while a break-glass grant is in force is written to the journal, and TLĐ is told (throttled).</summary>
public sealed class BreakGlassAuditMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IServiceScopeFactory scopes)
    {
        if (!Guid.TryParse(context.User.FindFirst(BreakGlassClaims.Grant)?.Value, out var grantId))
        {
            await next(context);
            return;
        }
        var status = StatusCodes.Status500InternalServerError;
        try
        {
            await next(context);
            status = context.Response.StatusCode;
        }
        finally
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<BreakGlassRuntime>()
                .RecordUseAsync(grantId, context.Request.Method, context.Request.Path.Value ?? "/", status, CancellationToken.None);
        }
    }
}
