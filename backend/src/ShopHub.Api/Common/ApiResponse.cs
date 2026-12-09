using System.Text.Json.Serialization;

namespace ShopHub.Api.Common;

public record ApiError(string Field, string Message);

/// <summary>
/// Uniform envelope: { success, data, message, errors } — every message in Vietnamese. A failure may also carry the
/// ProblemDetails-style <c>code</c> (machine-readable reason, e.g. CONCURRENT_UPDATE) and <c>traceId</c> (spec 4).
/// </summary>
public record ApiResponse<T>(bool Success, T? Data, string Message, IReadOnlyList<ApiError> Errors)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Code { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TraceId { get; init; }
}

public static class ApiResponse
{
    public static ApiResponse<T> Ok<T>(T data, string message = "") => new(true, data, message, []);

    public static ApiResponse<object> Fail(string message, IReadOnlyList<ApiError>? errors = null, object? data = null) =>
        new(false, data, message, errors ?? []);
}
