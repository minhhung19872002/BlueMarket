using System.Globalization;
using Hangfire;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Prometheus;
using Serilog;
using Serilog.Sinks.Grafana.Loki;
using Serilog.Events;
using ShopHub.Api.ErrorHandling;
using ShopHub.Api.Hosting;
using ShopHub.Api.Middleware;
using ShopHub.Application;
using ShopHub.Infrastructure;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Persistence;
using ShopHub.Infrastructure.Logging;

// Default process culture is vi-VN (money/date formatting on the server side)
var culture = new CultureInfo("vi-VN");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var builder = WebApplication.CreateBuilder(args);

// Serilog's own failures (e.g. a sink that cannot write) — opt-in diagnostics
if (builder.Configuration["SH_SERILOG_SELFLOG"] is { Length: > 0 } selfLogPath)
{
    var selfLog = TextWriter.Synchronized(File.AppendText(selfLogPath));
    Serilog.Debugging.SelfLog.Enable(msg => { selfLog.WriteLine(msg); selfLog.Flush(); });
}
var settings = ShopHubSettings.FromConfiguration(builder.Configuration);

builder.Host.UseSerilog((ctx, cfg) =>
{
    // Spec 10: structured logs to Loki when SH_LOKI_URL is set (labels: app, env, source=app — never user data); the
    // collector (Grafana Alloy) brings the db / host / gateway logs next to them (HSMT 3.1)
    if (ctx.Configuration["SH_LOKI_URL"] is { Length: > 0 } loki)
        cfg.WriteTo.GrafanaLoki(loki, labels: [new LokiLabel { Key = "app", Value = "chotet-api" },
            new LokiLabel { Key = "env", Value = ctx.HostingEnvironment.EnvironmentName }, new LokiLabel { Key = "source", Value = "app" }]);
    cfg
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    // L288: this middleware logs every exception at Error, the 4xx that GlobalExceptionHandler maps too (an OTP cooldown,
    // a missing product); GlobalExceptionHandler logs the real 5xx itself, with the request
    .MinimumLevel.Override("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogEventLevel.Fatal)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Hangfire", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(Path.Combine(ctx.Configuration["SH_LOG_DIR"] ?? "logs", "shophub-.log"),
        rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
    // Warnings and errors also go to PostgreSQL (sys.logs) for the admin log viewer
    .WriteTo.PostgreSQL(settings.DbConnectionString, "logs", LogTableColumns.Writers, schemaName: "sys",
        needAutoCreateTable: false, restrictedToMinimumLevel: LogEventLevel.Warning,
        // COPY mode calls an Npgsql API whose signature changed in Npgsql 8 (MissingMethodException); INSERT works
        useCopy: false);
});

// Spec 10: OpenTelemetry traces (requests, outgoing HTTP) to an OTLP collector (Tempo / Jaeger) when SH_OTLP_ENDPOINT is set
if (builder.Configuration["SH_OTLP_ENDPOINT"] is { Length: > 0 } otlp)
{
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(r => r.AddService("chotet-api"))
        .WithTracing(t => t
            .AddAspNetCoreInstrumentation(o => o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health") && !ctx.Request.Path.StartsWithSegments("/metrics"))
            .AddHttpClientInstrumentation()
            .AddOtlpExporter(o => o.Endpoint = new Uri(otlp)));
}

builder.Services
    .AddApplication()
    .AddInfrastructure(settings)
    .AddSingleton<ShopHub.Application.Abstractions.IShippingDocuments, ShopHub.Reporting.ShippingDocuments>()
    .AddSingleton<ShopHub.Application.Abstractions.IFinanceDocuments, ShopHub.Reporting.FinanceDocuments>()
    .AddSingleton<ShopHub.Application.Abstractions.IProductLabels, ShopHub.Reporting.ProductLabels>()
    .AddSingleton<ShopHub.Application.Abstractions.IReportDocuments, ShopHub.Reporting.ReportDocuments>()
    .AddSingleton<ShopHub.Application.Abstractions.IProductSheets, ShopHub.Reporting.ProductSheets>()
    .AddSingleton<ShopHub.Application.Features.Books.IBookDocuments, ShopHub.Reporting.BookDocuments>()
    .AddApi(builder.Configuration);

var app = builder.Build();

app.UseForwardedHeaders();
// Spec 10: Prometheus scrapes /metrics inside the cluster only; from outside it does not exist
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/metrics") && !ShopHub.Api.Security.NetworkScope.IsInternal(ctx))
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next();
});
app.UseMiddleware<ApiVersionAliasMiddleware>();
// Explicit, so routing sees the canonical path (the implicit UseRouting would run before the alias)
app.UseRouting();
// RPS, latency and status per route (http_request_duration_seconds) for the Grafana dashboard
app.UseHttpMetrics();
// Outside the exception handler: the request log shows the status actually sent (400 / 409…), not 500 for every exception
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages(StatusCodeEnvelope.WriteAsync);
app.UseMiddleware<NullCharacterMiddleware>();
// ATTT 2.2: before authentication, so a refused address learns nothing about tokens or accounts
app.UseMiddleware<AdminIpWhitelistMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
// After authentication so per-user policies (checkout, upload) partition by the token's subject, not one shared bucket
app.UseRateLimiter();
app.UseMiddleware<PasswordChangeGateMiddleware>();
// HSMT 3.1: every request made under a break-glass grant is journaled (and TLĐ told) — before authorization, so the
// refused attempts are on record too
app.UseMiddleware<ShopHub.Api.Security.BreakGlassAuditMiddleware>();
app.UseAuthorization();
app.UseOutputCache();

// Liveness: process is up. Readiness: DB, Redis, MinIO, Meilisearch reachable — publicly only the overall word
// (Healthy / Unhealthy, 200 / 503); the per-dependency report (error messages, hosts) only inside the private network:
// the gateway never routes /health/ready/details (L077)
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = c => c.Tags.Contains(ShopHub.Infrastructure.DependencyInjection.ReadyTag),
}).AllowAnonymous();
app.MapGet("/health/ready/details", async (HttpContext http, Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckService health) =>
{
    if (!ShopHub.Api.Security.NetworkScope.IsInternal(http)) return Results.NotFound();
    var report = await health.CheckHealthAsync(c => c.Tags.Contains(ShopHub.Infrastructure.DependencyInjection.ReadyTag), http.RequestAborted);
    http.Response.StatusCode = report.Status == Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy ? 503 : 200;
    await UIResponseWriter.WriteHealthCheckUIResponse(http, report);
    return Results.Empty;
}).AllowAnonymous().ExcludeFromDescription();

// Browser access to the dashboard: ?ticket= (one use) → httpOnly cookie on /api/admin/jobs (L078)
app.UseMiddleware<ShopHub.Api.Security.JobDashboardTicketMiddleware>();
app.MapHangfireDashboard(ShopHub.Api.Security.JobDashboardAccess.Path, new DashboardOptions
{
    AsyncAuthorization = [new ShopHub.Api.Security.JobDashboardAuthorizationFilter()],
    DashboardTitle = "Chợ Tết Công đoàn — Việc nền",
}).AllowAnonymous();

app.MapControllers();
app.MapMetrics("/metrics").AllowAnonymous();
// A connection ends with its access token too (L128); the client reconnects with a fresh one
app.MapHub<ShopHub.Api.Hubs.RealtimeHub>("/hubs/realtime", o => o.CloseOnAuthenticationExpiration = true);

await DatabaseInitializer.InitializeAsync(app.Services);

app.Run();

// Exposed for WebApplicationFactory in integration tests
public partial class Program;
