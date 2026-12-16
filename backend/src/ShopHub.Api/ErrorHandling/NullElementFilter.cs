using System.Collections;
using System.Reflection;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ShopHub.Api.ErrorHandling;

/// <summary>
/// L301: a null inside a list of a request body (<c>"tags": [null]</c>, <c>"skus": [null]</c>) reached validators and
/// handlers that read every element — a 500 on seven endpoints. No request accepts an empty element, so every body is
/// checked once here, before the action: a clear 400 naming the list, for every endpoint at once.
/// </summary>
public sealed class NullElementFilter : IActionFilter
{
    public const string Message = "Danh sách không được có phần tử rỗng.";
    private const int MaxDepth = 6;

    public void OnActionExecuting(ActionExecutingContext context)
    {
        foreach (var (name, value) in context.ActionArguments)
        {
            if (value is null || !IsRequestType(value.GetType())) continue;
            var path = Find(value, "", 0);
            if (path is not null)
                throw new ValidationException([new ValidationFailure(path.Length == 0 ? name : path, Message)]);
        }
    }

    public void OnActionExecuted(ActionExecutedContext context) { }

    // Request DTOs are the application's own records / classes (not framework types, strings or streams)
    private static bool IsRequestType(Type t) =>
        t.IsClass && t != typeof(string) && t.Namespace?.StartsWith("ShopHub", StringComparison.Ordinal) == true;

    /// <summary>Path of the first list holding a null ("Skus", "Blocks.Items"), or null when there is none.</summary>
    private static string? Find(object value, string path, int depth)
    {
        if (depth > MaxDepth) return null;
        foreach (var p in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !p.CanRead) continue;
            var v = p.GetValue(value);
            var here = path.Length == 0 ? p.Name : $"{path}.{p.Name}";
            switch (v)
            {
                case null or string:
                    continue;
                // Maps, and free-form JSON (a null there is data)
                case IDictionary:
                case System.Text.Json.Nodes.JsonNode:
                    continue;
                case IEnumerable list:
                    foreach (var item in list)
                    {
                        if (item is null) return here;
                        if (IsRequestType(item.GetType()) && Find(item, here, depth + 1) is { } inner) return inner;
                    }
                    break;
                default:
                    if (IsRequestType(v.GetType()) && Find(v, here, depth + 1) is { } nested) return nested;
                    break;
            }
        }
        return null;
    }
}
