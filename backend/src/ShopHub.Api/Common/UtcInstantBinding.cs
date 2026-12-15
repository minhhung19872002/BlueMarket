using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ShopHub.Api.Common;

/// <summary>
/// L287: every DateTimeOffset a client sends becomes a UTC instant at the API boundary. Npgsql writes only offset 0 to
/// timestamptz, so "2026-12-20T00:00:00+07:00" or a bare "2026-12-20" used to reach the database as is and answer 500.
/// A value without an offset is Vietnam wall time (the frontends' and the business's time zone), whatever the server's.
/// </summary>
public static class UtcInstant
{
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);

    /// <summary>
    /// L293: the years a client may name. Year 1 or 9999 used to reach the handlers, whose "+7 hours" or "+1 day" then left
    /// the calendar and answered 500 (reports, gift statistics, SMS monitor, flash slots). Nothing in the programme lies
    /// outside these years, birthdays included.
    /// </summary>
    public const int FirstYear = Application.Common.CalendarRules.FirstYear, LastYear = Application.Common.CalendarRules.LastYear;

    public static bool TryParse(string? text, out DateTimeOffset value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)) return false;
        if (parsed.Year is < FirstYear or > LastYear) return false;
        if (parsed.Kind == DateTimeKind.Unspecified)
        {
            value = new DateTimeOffset(parsed, Vietnam).ToUniversalTime();
            return true;
        }
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset)) return false;
        value = withOffset.ToUniversalTime();
        return true;
    }

    public static bool TryParseDay(string? text, out DateOnly value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value)
            && !DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)) return false;
        return value.Year is >= FirstYear and <= LastYear;
    }
}

/// <summary>JSON DateOnly within the years of <see cref="UtcInstant"/> (L293).</summary>
public sealed class SaneDayJsonConverter : JsonConverter<DateOnly>
{
    public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && UtcInstant.TryParseDay(reader.GetString(), out var value)) return value;
        throw new JsonException("Ngày không hợp lệ.");
    }

    public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}

/// <summary>JSON bodies (and DateTimeOffset? through System.Text.Json's nullable handling).</summary>
public sealed class UtcInstantJsonConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && UtcInstant.TryParse(reader.GetString(), out var value)) return value;
        throw new JsonException("Thời gian không hợp lệ.");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

/// <summary>Query string, route and form values.</summary>
public sealed class UtcInstantModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext context)
    {
        var result = context.ValueProvider.GetValue(context.ModelName);
        if (result == ValueProviderResult.None) return Task.CompletedTask;
        context.ModelState.SetModelValue(context.ModelName, result);

        var text = result.FirstValue;
        if (string.IsNullOrWhiteSpace(text))
        {
            // An empty value is "no filter" for DateTimeOffset?, like the default binder
            if (Nullable.GetUnderlyingType(context.ModelType) is not null) context.Result = ModelBindingResult.Success(null);
            return Task.CompletedTask;
        }
        var day = (Nullable.GetUnderlyingType(context.ModelType) ?? context.ModelType) == typeof(DateOnly);
        if (day ? UtcInstant.TryParseDay(text, out var date) && Bind(context, date) : UtcInstant.TryParse(text, out var value) && Bind(context, value))
            return Task.CompletedTask;
        context.ModelState.TryAddModelError(context.ModelName,
            context.ModelMetadata.ModelBindingMessageProvider.AttemptedValueIsInvalidAccessor(text, context.ModelMetadata.GetDisplayName()));
        return Task.CompletedTask;
    }

    private static bool Bind(ModelBindingContext context, object value)
    {
        context.Result = ModelBindingResult.Success(value);
        return true;
    }
}

public sealed class UtcInstantModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        (context.Metadata.ModelType == typeof(DateTimeOffset) || context.Metadata.ModelType == typeof(DateTimeOffset?)
            || context.Metadata.ModelType == typeof(DateOnly) || context.Metadata.ModelType == typeof(DateOnly?))
        && context.BindingInfo.BindingSource != BindingSource.Body
            ? new UtcInstantModelBinder()
            : null;
}
