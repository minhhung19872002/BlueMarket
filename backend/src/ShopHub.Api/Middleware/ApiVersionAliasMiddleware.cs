namespace ShopHub.Api.Middleware;

/// <summary>
/// SPEC 14 "versioning /api/v1": /api/v1/… is the same API as /api/… (the only version so far). The path is rewritten
/// at the door, so authentication, the admin IP whitelist, rate limits and routing see one canonical path.
/// </summary>
public sealed class ApiVersionAliasMiddleware(RequestDelegate next)
{
    private static readonly PathString Versioned = "/api/v1";

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(Versioned, StringComparison.OrdinalIgnoreCase, out var rest))
            context.Request.Path = new PathString("/api").Add(rest);
        return next(context);
    }
}
