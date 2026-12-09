using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShopHub.Api.Common;
using ShopHub.Api.Hosting;
using ShopHub.Api.Security;
using ShopHub.Application.Features.Account;
using ShopHub.Application.Features.Auth;
using ShopHub.Application.Features.Members;
using ShopHub.Application.Identity;
using ShopHub.Domain.Iam;

namespace ShopHub.Api.Controllers;

[Route("api/account")]
[OwnerGuarded("Mọi thao tác chỉ trên tài khoản của chính người gọi (user id lấy từ token, lọc trong câu SQL).")]
public sealed class AccountController : ApiControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType<ApiResponse<MeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct) => OkData(await Sender.Send(new GetMeQuery(), ct));

    [HttpPut("profile")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileCommand body, CancellationToken ct)
    {
        await Sender.Send(body, ct);
        return OkData<object?>(null, "Đã lưu hồ sơ.");
    }

    /// <summary>Change password; every OTHER device is signed out.</summary>
    [HttpPut("password")]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimit)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordCommand body, CancellationToken ct)
    {
        await Sender.Send(body, ct);
        return OkData<object?>(null, "Đã đổi mật khẩu. Các thiết bị khác đã được đăng xuất.");
    }

    // ---------- Two-step sign-in (UC01, TOTP) ----------

    [HttpGet("two-factor")]
    [ProducesResponseType<ApiResponse<TwoFactorStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TwoFactorStatus(CancellationToken ct) => OkData(await Sender.Send(new GetTwoFactorStatusQuery(), ct));

    /// <summary>New secret for the authenticator app (needs the password); sign-in changes only once a code confirms it.</summary>
    [HttpPost("two-factor/setup")]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimit)]
    [ProducesResponseType<ApiResponse<TwoFactorSetupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TwoFactorSetup([FromBody] BeginTwoFactorSetupCommand body, CancellationToken ct) =>
        OkData(await Sender.Send(body, ct));

    [HttpPost("two-factor/enable")]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimit)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TwoFactorEnable([FromBody] EnableTwoFactorCommand body, CancellationToken ct)
    {
        await Sender.Send(body, ct);
        return OkData<object?>(null, "Đã bật xác thực 2 lớp. Từ lần đăng nhập sau cần nhập mã trong ứng dụng xác thực.");
    }

    [HttpPost("two-factor/disable")]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimit)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TwoFactorDisable([FromBody] DisableTwoFactorCommand body, CancellationToken ct)
    {
        await Sender.Send(body, ct);
        return OkData<object?>(null, "Đã tắt xác thực 2 lớp.");
    }

    [HttpGet("sessions")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<SessionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sessions(CancellationToken ct) => OkData(await Sender.Send(new ListSessionsQuery(), ct));

    [HttpDelete("sessions/{sessionId:guid}")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeSession(Guid sessionId, CancellationToken ct)
    {
        await Sender.Send(new RevokeSessionCommand(sessionId), ct);
        return OkData<object?>(null, "Đã đăng xuất thiết bị.");
    }

    public record ContactRequest(string NewValue);

    /// <summary>Send an OTP to the NEW phone number or email.</summary>
    [HttpPost("contact/otp")]
    [EnableRateLimiting(ApiServiceExtensions.OtpRateLimit)]
    [ProducesResponseType<ApiResponse<OtpIssued>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestContactChange([FromBody] ContactRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new RequestContactChangeCommand(body.NewValue), ct), "Đã gửi mã xác thực.");

    [HttpPut("contact")]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimit)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmContactChange([FromBody] ConfirmContactChangeCommand body, CancellationToken ct)
    {
        await Sender.Send(body, ct);
        return OkData<object?>(null, "Đã cập nhật thông tin liên hệ.");
    }

    /// <summary>Đã đồng ý chính sách xử lý dữ liệu cá nhân phiên bản hiện hành chưa (Nghị định 13/2023).</summary>
    [HttpGet("consents")]
    [ProducesResponseType<ApiResponse<ConsentStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Consent(CancellationToken ct) => OkData(await Sender.Send(new MyConsentQuery(), ct));

    /// <summary>Đồng ý chính sách phiên bản hiện hành (ghi IP, thiết bị, thời điểm).</summary>
    [HttpPost("consents")]
    [ProducesResponseType<ApiResponse<ConsentStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AcceptConsent(CancellationToken ct) =>
        OkData(await Sender.Send(new AcceptConsentCommand(), ct), "Đã ghi nhận sự đồng ý.");

    /// <summary>Gửi OTP tới SĐT của tài khoản để xác nhận xoá tài khoản (app di động).</summary>
    [HttpPost("delete/otp")]
    [EnableRateLimiting(ApiServiceExtensions.OtpRateLimit)]
    [ProducesResponseType<ApiResponse<OtpIssued>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteOtp(CancellationToken ct) =>
        OkData(await Sender.Send(new SendDeleteAccountOtpCommand(), ct), "Đã gửi mã xác thực.");

    /// <summary>Download my personal data (Decree 13/2023).</summary>
    [HttpGet("export")]
    [ProducesResponseType<ApiResponse<MyDataExport>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Export(CancellationToken ct) => OkData(await Sender.Send(new ExportMyDataQuery(), ct));

    /// <summary>Delete my account: blocked while orders/balances are pending; personal data is anonymised.</summary>
    [HttpPost("delete")]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimit)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromBody] DeleteMyAccountCommand body, CancellationToken ct)
    {
        await Sender.Send(body, ct);
        Response.Cookies.Delete(AuthController.RefreshCookie, new CookieOptions { Path = "/api/auth" });
        return OkData<object?>(null, "Tài khoản đã được xoá.");
    }
}

/// <summary>UC29: the buyer's search history, shared by web and app.</summary>
[Route("api/account/search-history")]
[OwnerGuarded("Lịch sử tìm kiếm của chính người gọi; truy vấn luôn lọc theo user id.")]
public sealed class SearchHistoryController : ApiControllerBase
{
    public record RecordRequest(IReadOnlyList<string> Keywords);

    [HttpGet]
    [ProducesResponseType<ApiResponse<IReadOnlyList<string>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] int take = 10, CancellationToken ct = default) =>
        OkData(await Sender.Send(new Application.Features.Engage.MySearchHistoryQuery(take), ct));

    [HttpPost]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Record([FromBody] RecordRequest body, CancellationToken ct)
    {
        await Sender.Send(new Application.Features.Engage.RecordSearchCommand(body.Keywords), ct);
        return OkData<object?>(null);
    }

    [HttpDelete]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Clear([FromQuery] string? keyword, CancellationToken ct)
    {
        await Sender.Send(new Application.Features.Engage.ClearSearchHistoryCommand(keyword), ct);
        return OkData<object?>(null, "Đã xoá lịch sử tìm kiếm.");
    }
}

[Route("api/account/addresses")]
[OwnerGuarded("Sổ địa chỉ của chính người gọi; truy vấn luôn lọc theo user id, địa chỉ của người khác trả 404.")]
public sealed class AddressesController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<IReadOnlyList<AddressDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) => OkData(await Sender.Send(new ListAddressesQuery(), ct));

    [HttpPost]
    [ProducesResponseType<ApiResponse<AddressDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] AddressInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new CreateAddressCommand(body), ct), "Đã thêm địa chỉ.");

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiResponse<AddressDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] AddressInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new UpdateAddressCommand(id, body), ct), "Đã cập nhật địa chỉ.");

    [HttpPost("{id:guid}/default")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetDefault(Guid id, CancellationToken ct)
    {
        await Sender.Send(new SetDefaultAddressCommand(id), ct);
        return OkData<object?>(null, "Đã đặt làm địa chỉ mặc định.");
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteAddressCommand(id), ct);
        return OkData<object?>(null, "Đã xoá địa chỉ.");
    }
}

[Route("api/admin-divisions")]
public sealed class AdminDivisionsController : ApiControllerBase
{
    /// <summary>Provinces (no parent) or the children of a province/district.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ResponseCache(Duration = 3600)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<AdminDivisionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] string? parent, CancellationToken ct) =>
        OkData(await Sender.Send(new ListAdminDivisionsQuery(parent), ct));
}
