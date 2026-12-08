using ShopHub.Api.Common;
using ShopHub.Application.Features.Admin;

namespace ShopHub.Api.Middleware;

/// <summary>
/// ATTT cấp độ 2, mục 2.2: while the admin address list has active rules, the administration API (and the job
/// dashboard) only answers requests from those addresses. The client address comes from UseForwardedHeaders (the
/// gateway's X-Forwarded-For, trusted proxies only). Nginx can repeat the rule for /admin (deploy/nginx).
/// The job dashboard lives under /api/admin/jobs, so it is covered too.
/// </summary>
public sealed class AdminIpWhitelistMiddleware(RequestDelegate next, ILogger<AdminIpWhitelistMiddleware> logger)
{
    private const string GuardedPrefix = "/api/admin";

    public async Task InvokeAsync(HttpContext context, IAdminIpAllowList allowList)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (path.StartsWith(GuardedPrefix, StringComparison.OrdinalIgnoreCase)
            && !await allowList.IsAllowedAsync(context.Connection.RemoteIpAddress, context.RequestAborted))
        {
            logger.LogWarning("Admin request from {Ip} refused by the address whitelist: {Path}", context.Connection.RemoteIpAddress, path);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(
                ApiResponse.Fail("Địa chỉ mạng của bạn không được phép truy cập phân hệ quản trị."));
            return;
        }
        await next(context);
    }
}
