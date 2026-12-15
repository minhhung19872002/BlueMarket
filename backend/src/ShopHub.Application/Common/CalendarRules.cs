using System.Collections.Concurrent;
using System.Reflection;
using FluentValidation.Results;

namespace ShopHub.Application.Common;

/// <summary>
/// L293: the years a request may name. The API boundary refuses other years in what the client sends; a date the client
/// left out arrives as year 1 (the default of DateOnly / DateTimeOffset) and is refused here, before a handler adds a
/// day or an offset to it and leaves the calendar (500).
/// </summary>
public static class CalendarRules
{
    public const int FirstYear = 1900, LastYear = 2199;
    public const string Message = "Ngày giờ không hợp lệ (thiếu hoặc ngoài khoảng năm 1900–2199).";

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Dates = new();

    private static PropertyInfo[] DateProperties(Type type) => Dates.GetOrAdd(type, t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.GetIndexParameters().Length == 0 && (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) is var u
            && (u == typeof(DateOnly) || u == typeof(DateTimeOffset) || u == typeof(DateTime)))
        .ToArray());

    public static bool InRange(int year) => year is >= FirstYear and <= LastYear;

    public static IEnumerable<ValidationFailure> Check(object request)
    {
        foreach (var p in DateProperties(request.GetType()))
        {
            var year = p.GetValue(request) switch
            {
                DateOnly d => d.Year,
                DateTimeOffset o => o.Year,
                DateTime dt => dt.Year,
                _ => (int?)null,
            };
            if (year is { } y && !InRange(y)) yield return new ValidationFailure(p.Name, Message);
        }
    }
}
