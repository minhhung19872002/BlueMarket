using Hangfire;
using Hangfire.Storage;
using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Promo;
using ShopHub.Application.Security;
using ShopHub.Infrastructure.Jobs;

namespace ShopHub.Api.Controllers.Admin;

/// <summary>UC30: sản phẩm nổi bật on the home page (chosen by QTHT / CRM, in order, optionally for a period).</summary>
[Route("api/admin/featured-products")]
public sealed class FeaturedProductsAdminController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.MarketingManage)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<FeaturedRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) => OkData(await Sender.Send(new ListFeaturedQuery(), ct));

    [HttpPost]
    [RequirePermission(Permissions.MarketingManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Add([FromBody] AddFeaturedCommand body, CancellationToken ct)
    {
        var n = await Sender.Send(body, ct);
        return OkData(n, $"Đã thêm {n} sản phẩm nổi bật.");
    }

    public record UpdateRequest(int SortOrder, DateTimeOffset? StartAt, DateTimeOffset? EndAt);

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.MarketingManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateRequest body, CancellationToken ct)
    {
        await Sender.Send(new UpdateFeaturedCommand(id, body.SortOrder, body.StartAt, body.EndAt), ct);
        return OkData<object?>(null, "Đã lưu.");
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.MarketingManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        await Sender.Send(new RemoveFeaturedCommand(id), ct);
        return OkData<object?>(null, "Đã bỏ khỏi danh sách nổi bật.");
    }
}

[Route("api/admin/vouchers")]
public sealed class VouchersAdminController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.VoucherManage)]
    [ProducesResponseType<ApiResponse<PagedResult<VoucherDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListPlatformVouchersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpPost]
    [RequirePermission(Permissions.VoucherManage)]
    [ProducesResponseType<ApiResponse<VoucherDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] VoucherInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePlatformVoucherCommand(null, body), ct), "Đã tạo voucher.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.VoucherManage)]
    [ProducesResponseType<ApiResponse<VoucherDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] VoucherInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePlatformVoucherCommand(id, body), ct), "Đã lưu voucher.");

    [HttpPost("{id:guid}/stop")]
    [RequirePermission(Permissions.VoucherManage)]
    [ProducesResponseType<ApiResponse<VoucherDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stop(Guid id, CancellationToken ct) =>
        OkData(await Sender.Send(new StopPlatformVoucherCommand(id), ct), "Đã dừng voucher.");

    [HttpPost("{id:guid}/resume")]
    [RequirePermission(Permissions.VoucherManage)]
    [ProducesResponseType<ApiResponse<VoucherDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resume(Guid id, CancellationToken ct) =>
        OkData(await Sender.Send(new ResumePlatformVoucherCommand(id), ct), "Đã bật lại voucher.");

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.VoucherManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeletePlatformVoucherCommand(id), ct);
        return OkData<object?>(null, "Đã xoá voucher.");
    }

    /// <summary>UC58: người dùng đã sử dụng voucher.</summary>
    [HttpGet("{id:guid}/usages")]
    [RequirePermission(Permissions.VoucherManage)]
    [ProducesResponseType<ApiResponse<PagedResult<VoucherUsageRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Usages(Guid id, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = PagingLimits.DefaultPageSize,
        CancellationToken ct = default) =>
        OkData(await Sender.Send(new VoucherUsagesQuery(id, q, page, pageSize), ct));
}

[Route("api/admin/users/{userId:guid}/coins")]
public sealed class CoinsAdminController : ApiControllerBase
{
    public record GrantRequest(long Delta, string Reason);

    /// <summary>Add (or take back) ShopHub Xu; returns the new balance.</summary>
    [HttpPost]
    [RequirePermission(Permissions.CoinGrant)]
    [ProducesResponseType<ApiResponse<long>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Grant(Guid userId, [FromBody] GrantRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new GrantCoinsCommand(userId, body.Delta, body.Reason), ct), "Đã cập nhật Xu Chợ Tết.");
}

public record JobRowDto(string Id, string Cron, string? TimeZone, DateTime? NextExecution, DateTime? LastExecution, string? LastState, string? LastError,
    bool Runnable, string? ParameterKey = null);

// Not under /api/admin/jobs: that prefix belongs to the Hangfire dashboard
[Route("api/admin/job-runs")]
public sealed class JobsAdminController(IRecurringJobManager jobs, JobStorage storage) : ApiControllerBase
{
    /// <summary>"Việc nền": every recurring job with its schedule, next run (from Hangfire), last run and the last failure.</summary>
    [HttpGet]
    [RequirePermission(Permissions.JobDashboardView)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<JobRowDto>>>(StatusCodes.Status200OK)]
    public IActionResult List()
    {
        using var connection = storage.GetConnection();
        var monitoring = storage.GetMonitoringApi();
        var rows = connection.GetRecurringJobs().OrderBy(j => j.Id, StringComparer.Ordinal).Select(j =>
        {
            var error = j.Error;
            if (error is null && j.LastJobState == "Failed" && j.LastJobId is { } last)
                error = monitoring.JobDetails(last)?.History.FirstOrDefault(h => h.StateName == "Failed")?.Reason;
            return new JobRowDto(j.Id, j.Cron, j.TimeZoneId, j.NextExecution, j.LastExecution, j.LastJobState, error, JobIds.Runnable.Contains(j.Id),
                JobIds.ScheduleParameter.GetValueOrDefault(j.Id));
        }).ToList();
        return OkData<IReadOnlyList<JobRowDto>>(rows);
    }

    /// <summary>Run a recurring job now (outbox, counters, unpaid-order expiry) instead of waiting for its schedule.</summary>
    [HttpPost("{id}")]
    [RequirePermission(Permissions.JobRun)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public IActionResult Run(string id)
    {
        if (!JobIds.Runnable.Contains(id)) throw new NotFoundException("Không tìm thấy việc nền.");
        jobs.Trigger(id);
        return OkData<object?>(null, "Đã đưa việc nền vào hàng đợi.");
    }
}

/// <summary>Database backups (spec 6.4): the files kept, the last runs and how they ended. "Sao lưu ngay" = POST /api/admin/job-runs/sys.backup.</summary>
[Route("api/admin/backups")]
public sealed class BackupsAdminController(Infrastructure.Ops.BackupService backups) : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.JobDashboardView)]
    [ProducesResponseType<ApiResponse<Infrastructure.Ops.BackupsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) => OkData(await backups.OverviewAsync(ct));
}

/// <summary>Spec 11 xuất dữ liệu bàn giao: start an export (background), list the files, download one. Every step is audited.</summary>
[Route("api/admin/handover")]
public sealed class HandoverAdminController(
    Infrastructure.Ops.HandoverExportService exports, Hangfire.IBackgroundJobClient jobs, Application.Abstractions.IApplicationDbContext db,
    Application.Abstractions.ICurrentUser currentUser, Application.Abstractions.IClock clock, Application.Abstractions.IDataEncryptor encryptor)
    : ApiControllerBase
{
    /// <summary>The handover password every file of the package is encrypted with (AES-256), handed over by protocol (HSMT 3.1).</summary>
    public record StartHandoverRequest(string? Password);

    private Task AuditAsync(string action, string? file, CancellationToken ct)
    {
        db.AuditLogs.Add(new Domain.Iam.AuditLog(currentUser.UserId, currentUser.IpAddress, currentUser.UserAgent, action, "handover", file, null,
            System.Text.Json.JsonSerializer.Serialize(new { note = "Xuất dữ liệu bàn giao" }), clock.UtcNow));
        return db.SaveChangesAsync(ct);
    }

    [HttpGet]
    [RequirePermission(Permissions.DataHandover)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<Infrastructure.Ops.HandoverFileDto>>>(StatusCodes.Status200OK)]
    public IActionResult List() => OkData(exports.Files());

    [HttpPost]
    [RequirePermission(Permissions.DataHandover)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Start([FromBody] StartHandoverRequest request, CancellationToken ct)
    {
        var password = request.Password ?? "";
        if (password.Length < Infrastructure.Ops.HandoverExportService.MinPasswordLength || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new FluentValidation.ValidationException([new FluentValidation.Results.ValidationFailure("Password",
                $"Mật khẩu bàn giao tối thiểu {Infrastructure.Ops.HandoverExportService.MinPasswordLength} ký tự, có cả chữ và số.")]);
        if (exports.Files().Any(f => !f.Ready)) throw new ConflictException("Đang có một lượt xuất dữ liệu chạy, vui lòng chờ hoàn tất.");
        // Only the encrypted form reaches the job storage
        var protectedPassword = encryptor.Encrypt(password);
        jobs.Enqueue<Infrastructure.Ops.HandoverExportJob>(j => j.RunAsync(protectedPassword));
        await AuditAsync("EXPORT", null, ct);
        return OkData<object?>(null, "Đã bắt đầu xuất dữ liệu bàn giao (chạy nền, có thể mất vài phút).");
    }

    [HttpGet("{name}")]
    [RequirePermission(Permissions.DataHandover)]
    [PersonalData(PersonalDataUse.Export, "handover", "name")]
    public async Task<IActionResult> Download(string name, CancellationToken ct)
    {
        var path = exports.PathOf(name) ?? throw new NotFoundException("Không tìm thấy tệp bàn giao.");
        await AuditAsync("DOWNLOAD", name, ct);
        return PhysicalFile(path, "application/zip", name, enableRangeProcessing: true);
    }
}

/// <summary>A one-use ticket (60 s) for opening the Hangfire dashboard in the browser: GET /api/admin/jobs?ticket=… (L078).</summary>
[Route("api/admin/jobs")]
public sealed class JobDashboardTicketController(Security.JobDashboardAccess access, Application.Abstractions.ICurrentUser currentUser) : ApiControllerBase
{
    public record TicketDto(string Url, int ExpiresInSeconds);

    [HttpPost("ticket")]
    [RequirePermission(Permissions.JobDashboardView)]
    [ProducesResponseType<ApiResponse<TicketDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Ticket()
    {
        var ticket = await access.IssueTicketAsync(currentUser.UserId!.Value);
        return OkData(new TicketDto($"{Security.JobDashboardAccess.Path}?ticket={ticket}", 60));
    }
}
