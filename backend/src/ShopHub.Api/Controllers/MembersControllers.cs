using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Members;
using ShopHub.Application.Security;

namespace ShopHub.Api.Controllers;

// UC40: cây tổ chức công đoàn (registration picker), hồ sơ đoàn viên của tôi, quản trị đơn vị / xác minh đoàn viên

[Route("api/union-organizations")]
public sealed class UnionOrganizationsController : ApiControllerBase
{
    /// <summary>Active units under a parent (top level without one), or a search by name / code (max 50).</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<IReadOnlyList<UnionOrganizationDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? parentId, [FromQuery] string? q, [FromQuery] string? provinceCode, CancellationToken ct) =>
        OkData(await Sender.Send(new UnionOrganizationsQuery(parentId, q, provinceCode), ct));
}

[Route("api/account/union-membership")]
[OwnerGuarded("Hồ sơ đoàn viên của chính người gọi (user id lấy từ token).")]
public sealed class AccountMembershipController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<MyMembershipDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken ct) => OkData(await Sender.Send(new MyMembershipQuery(), ct));

    [HttpPut]
    [ProducesResponseType<ApiResponse<MyMembershipDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update([FromBody] MembershipInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new UpdateMyMembershipCommand(body), ct), "Đã cập nhật thông tin đoàn viên.");
}

[Route("api/admin/union-organizations")]
public sealed class AdminUnionOrganizationsController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<PagedResult<UnionAdminRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListUnionOrganizationsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    public record UnionRequest(string Code, string Name, Domain.Iam.UnionLevel Level, Guid? ParentId, string? ProvinceCode, bool IsActive = true,
        int SortOrder = 0);

    [HttpPost]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] UnionRequest b, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveUnionOrganizationCommand(null, b.Code, b.Name, b.Level, b.ParentId, b.ProvinceCode, b.IsActive, b.SortOrder), ct),
            "Đã thêm đơn vị công đoàn.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UnionRequest b, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveUnionOrganizationCommand(id, b.Code, b.Name, b.Level, b.ParentId, b.ProvinceCode, b.IsActive, b.SortOrder), ct),
            "Đã lưu đơn vị công đoàn.");

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteUnionOrganizationCommand(id), ct);
        return OkData<object?>(null, "Đã xoá đơn vị công đoàn.");
    }
}

[Route("api/admin/members")]
public sealed class AdminMembersController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<PagedResult<MemberRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListMembersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    /// <summary>Xác minh (approve) or từ chối (with a reason) up to 500 members at once.</summary>
    [HttpPost("verify")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Verify([FromBody] VerifyMembersCommand body, CancellationToken ct)
    {
        var n = await Sender.Send(body, ct);
        return OkData(n, body.Approve ? $"Đã xác minh {n} đoàn viên." : $"Đã từ chối {n} đoàn viên.");
    }

    // ---------- SPEC 8: Import tài khoản đoàn viên ----------

    [HttpGet("import/template")]
    [RequirePermission(Permissions.MemberManage)]
    public async Task<IActionResult> ImportTemplate(CancellationToken ct) =>
        File(await Sender.Send(new MemberImportTemplateQuery(), ct), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "mau-import-doan-vien.xlsx");

    /// <summary>Upload (.csv or .xlsx, up to 80 MB): the job runs in the background; follow it with GET import/{id}.</summary>
    [HttpPost("import")]
    [RequirePermission(Permissions.MemberManage)]
    [RequestSizeLimit(MemberImportColumns.MaxFileBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MemberImportColumns.MaxFileBytes + 64 * 1024)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartImport(IFormFile? file, [FromForm] bool sendInvites, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(ApiResponse.Fail("Vui lòng chọn tệp.", [new ApiError("file", "Vui lòng chọn tệp .csv hoặc .xlsx.")]));
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        // Magic bytes (spec 6, 4.1): .xlsx is a zip; .csv is text without NUL bytes
        var isXlsx = file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase);
        if (isXlsx ? bytes.Length < 4 || bytes[0] != 0x50 || bytes[1] != 0x4B : bytes.AsSpan(0, Math.Min(bytes.Length, 4096)).Contains((byte)0))
            return BadRequest(ApiResponse.Fail("Nội dung tệp không đúng định dạng.", [new ApiError("file", "Nội dung tệp không đúng định dạng.")]));
        var id = await Sender.Send(new StartMemberImportCommand(file.FileName, bytes, sendInvites), ct);
        return OkData(id, "Đã nhận tệp, đang import nền.");
    }

    [HttpGet("import")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<PagedResult<ImportJobDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportJobs([FromQuery] MemberImportJobsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpGet("import/{id:guid}")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<ImportJobDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportJob(Guid id, CancellationToken ct) => OkData(await Sender.Send(new MemberImportJobQuery(id), ct));

    [PersonalData(PersonalDataUse.Export, "member_import_errors", "id")]
    [HttpGet("import/{id:guid}/errors")]
    [RequirePermission(Permissions.MemberManage)]
    public async Task<IActionResult> ImportErrors(Guid id, CancellationToken ct) =>
        File(await Sender.Send(new MemberImportErrorsFileQuery(id), ct), "text/csv; charset=utf-8", "loi-import-doan-vien.csv");
}
