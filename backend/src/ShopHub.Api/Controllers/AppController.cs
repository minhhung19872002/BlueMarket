using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Application.Features.AppConfig;

namespace ShopHub.Api.Controllers;

[Route("api/app")]
public sealed class AppController : ApiControllerBase
{
    /// <summary>Cấu hình app di động: phiên bản tối thiểu / khuyến nghị, timeout phiên, quy tắc mật khẩu, captcha, hotline, tính năng bật.</summary>
    [HttpGet("config")]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<AppConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Config(CancellationToken ct) => OkData(await Sender.Send(new AppConfigQuery(), ct));
}
