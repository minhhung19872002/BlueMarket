using System.Diagnostics;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using ShopHub.Api.Common;
using ShopHub.Application.Common;
using ShopHub.Domain.Common;

namespace ShopHub.Api.ErrorHandling;

/// <summary>Single place that turns exceptions into the API envelope with a Vietnamese message.</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        // A database error that was not mapped where it happened (ExecuteUpdate, a raw query…): constraint violation,
        // deadlock or serialization failure is a 409 with its code, never a 500 (L147)
        if (Infrastructure.Persistence.DbErrors.ToConflict(exception) is { } mapped)
        {
            logger.LogWarning(exception, "Database conflict {Code} on {Method} {Path}", mapped.Code, context.Request.Method, context.Request.Path);
            exception = mapped;
        }
        var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
        // Deep test round L: with Redis (or the database connection) down, a request that needs it was a 500 "lỗi hệ thống"
        // after the client's own timeout. A dependency outage is a 503 the client may retry, not a fault of the request.
        if (exception is not ServiceUnavailableException && DependencyDown(exception))
        {
            exception = new ServiceUnavailableException("Hệ thống đang tạm gián đoạn, vui lòng thử lại sau ít phút.");
            context.Response.Headers.RetryAfter = "30";
        }
        var (status, body) = exception switch
        {
            ValidationException ve => (StatusCodes.Status400BadRequest, ApiResponse.Fail(
                "Dữ liệu gửi lên chưa hợp lệ.",
                ve.Errors.Select(e => new ApiError(ToCamel(e.PropertyName), e.ErrorMessage)).ToList())),
            UploadRejectedException ur => (StatusCodes.Status400BadRequest, ApiResponse.Fail(ur.Message, [new ApiError("file", ur.Message)])),
            NotFoundException nf => (StatusCodes.Status404NotFound, ApiResponse.Fail(nf.Message)),
            AuthenticationFailedException af => (StatusCodes.Status401Unauthorized, ApiResponse.Fail(af.Message, data: af.Details)),
            ForbiddenException fe => (StatusCodes.Status403Forbidden, ApiResponse.Fail(fe.Message)),
            ServiceUnavailableException su => (StatusCodes.Status503ServiceUnavailable, ApiResponse.Fail(su.Message)),
            ConflictException ce => (StatusCodes.Status409Conflict, ApiResponse.Fail(ce.Message, data: ce.Payload) with { Code = ce.Code }),
            BusinessRuleException be => (StatusCodes.Status409Conflict, ApiResponse.Fail(be.Message)),
            // A row changed between read and write and the handler did not retry: never a 500
            Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException => (StatusCodes.Status409Conflict,
                ApiResponse.Fail("Dữ liệu vừa được cập nhật ở nơi khác. Vui lòng tải lại rồi thử lại.")),
            // Malformed multipart / form body (client error, never a 500)
            InvalidDataException => (StatusCodes.Status400BadRequest, ApiResponse.Fail("Yêu cầu không hợp lệ.")),
            BadHttpRequestException bhr => (bhr.StatusCode, ApiResponse.Fail(
                bhr.StatusCode == StatusCodes.Status413PayloadTooLarge
                    ? "Dữ liệu gửi lên quá lớn."
                    : "Yêu cầu không hợp lệ.")),
            _ => (StatusCodes.Status500InternalServerError, ApiResponse.Fail(
                $"Đã có lỗi hệ thống. Vui lòng thử lại sau (mã tra cứu: {traceId}).")),
        };

        if (status >= 500) logger.LogError(exception, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(body with { TraceId = traceId }, ct);
        return true;
    }

    /// <summary>Redis unreachable / timing out, or no connection to PostgreSQL (not an error the database returned).</summary>
    public static bool DependencyDown(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
            if (e is StackExchange.Redis.RedisConnectionException or StackExchange.Redis.RedisTimeoutException
                || (e is Npgsql.NpgsqlException { IsTransient: true } and not Npgsql.PostgresException))
                return true;
        return false;
    }

    // "Input.ReceiverName" → "receiverName": camelCase every segment and drop the command's wrapper ("Input")
    private static string ToCamel(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName)) return string.Empty;
        var segments = propertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName).ToList();
        if (segments.Count > 1 && segments[0] == "input") segments.RemoveAt(0);
        return string.Join('.', segments);
    }
}

public static class StatusCodeEnvelope
{
    // Bodiless 401/403/404/405… (no route, no permission) also get the JSON envelope in Vietnamese
    public static async Task WriteAsync(StatusCodeContext context)
    {
        var response = context.HttpContext.Response;
        var message = response.StatusCode switch
        {
            StatusCodes.Status401Unauthorized => "Bạn cần đăng nhập để tiếp tục.",
            StatusCodes.Status403Forbidden => "Bạn không có quyền thực hiện thao tác này.",
            StatusCodes.Status404NotFound => "Không tìm thấy đường dẫn yêu cầu.",
            StatusCodes.Status405MethodNotAllowed => "Phương thức không được hỗ trợ.",
            StatusCodes.Status415UnsupportedMediaType => "Định dạng dữ liệu không được hỗ trợ.",
            StatusCodes.Status429TooManyRequests => "Bạn thao tác quá nhanh, vui lòng thử lại sau giây lát.",
            _ => "Yêu cầu không thành công.",
        };
        await response.WriteAsJsonAsync(ApiResponse.Fail(message));
    }
}
