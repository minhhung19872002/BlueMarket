using System.Collections;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Wave 6 — hostile input on every route, discovered from the running API so a new endpoint is covered the day it is added.
/// Each body / query is built from the action's own parameter types and filled with what a hostile or careless client
/// sends: 5,000-character strings with markup, quotes and a NUL byte, the largest and smallest numbers, year 1 and year
/// 9999, enum numbers that name no value, malformed JSON, files that lie about their type. Whatever the route, the answer
/// is a 2xx or a 4xx with a message — never a 5xx.
/// </summary>
[Collection(ApiCollection.Name)]
public class HostileInputTests(ApiFactory factory, ITestOutputHelper output)
{
    private sealed record Route(string Method, string Template, ControllerActionDescriptor Action);

    private IReadOnlyList<Route> Routes() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } t && t.StartsWith("api/", StringComparison.Ordinal)
                && e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(m => new Route(m, e.RoutePattern.RawText!, e.Metadata.GetMetadata<ControllerActionDescriptor>()!)))
            .OrderBy(r => r.Template, StringComparer.Ordinal).ThenBy(r => r.Method, StringComparer.Ordinal).ToList();

    private static readonly Regex Parameter = new(@"\{(\*?\*?)([A-Za-z]+)(:[^}]*)?\}");

    private enum Variant { Large, Small, Undefined }

    private const string Nasty = "<script>alert(1)</script><img src=x onerror=alert(2)>' OR 1=1;-- \"\\ ‮đ\u0000 %s %n {0} ${x} ../../etc/passwd ";

    private static string LongText(Variant v) => v switch
    {
        Variant.Large => string.Concat(Enumerable.Repeat(Nasty, 5000 / Nasty.Length + 1))[..5000],
        Variant.Small => "",
        _ => Nasty,
    };

    /// <summary>A JSON-ready value of the given type, hostile in the variant's way.</summary>
    private static object? Value(Type type, Variant v, int depth)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        if (t == typeof(string)) return LongText(v);
        if (t == typeof(bool)) return v != Variant.Small;
        if (t == typeof(int)) return v == Variant.Small ? int.MinValue : int.MaxValue;
        if (t == typeof(long)) return v == Variant.Small ? long.MinValue : long.MaxValue;
        if (t == typeof(short)) return v == Variant.Small ? short.MinValue : short.MaxValue;
        if (t == typeof(byte)) return v == Variant.Small ? byte.MinValue : byte.MaxValue;
        if (t == typeof(decimal)) return v == Variant.Small ? -79228162514264337593543950335m : 79228162514264337593543950335m;
        if (t == typeof(double) || t == typeof(float)) return v == Variant.Small ? -1e38 : 1e38;
        if (t == typeof(Guid)) return Guid.NewGuid();
        if (t == typeof(DateTimeOffset) || t == typeof(DateTime)) return v == Variant.Small ? "0001-01-01T00:00:00Z" : "9999-12-31T23:59:59Z";
        if (t == typeof(DateOnly)) return v == Variant.Small ? "0001-01-01" : "9999-12-31";
        if (t == typeof(TimeOnly)) return v == Variant.Small ? "00:00:00" : "23:59:59";
        if (t == typeof(TimeSpan)) return v == Variant.Small ? "-10675199.02:48:05" : "10675199.02:48:05";
        if (t.IsEnum)
        {
            if (v == Variant.Undefined) return 999;
            var names = Enum.GetNames(t);
            return v == Variant.Small ? names[0] : names[^1];
        }
        if (t == typeof(JsonElement) || t == typeof(object)) return new Dictionary<string, object?> { ["a"] = LongText(v) };
        if (typeof(IFormFile).IsAssignableFrom(t) || t == typeof(Stream)) return null;
        if (depth > 4) return null;
        if (t.IsGenericType && t.GetGenericArguments() is [var key, var item] && typeof(IDictionary).IsAssignableFrom(t)
            || t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)))
        {
            var valueType = t.GetGenericArguments().Last();
            return new Dictionary<string, object?> { [LongText(Variant.Undefined)[..40]] = Value(valueType, v, depth + 1) };
        }
        var element = t.IsArray ? t.GetElementType()
            : t != typeof(string) && typeof(IEnumerable).IsAssignableFrom(t)
                ? t.GetInterfaces().Concat([t]).FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0]
                : null;
        if (element is not null)
            return Enumerable.Range(0, v == Variant.Large ? 3 : 1).Select(_ => Value(element, v, depth + 1)).ToList();
        if (t.IsClass || t.IsValueType && !t.IsPrimitive)
        {
            var body = new Dictionary<string, object?>();
            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0))
                body[JsonNamingPolicy.CamelCase.ConvertName(p.Name)] = Value(p.PropertyType, v, depth + 1);
            return body;
        }
        return null;
    }

    private static string QueryValue(object? value) => value switch
    {
        null => "",
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private static bool IsSimple(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(Guid) || t == typeof(DateTimeOffset)
            || t == typeof(DateTime) || t == typeof(DateOnly) || t == typeof(TimeOnly) || t == typeof(TimeSpan);
    }

    private static string Query(ControllerActionDescriptor action, Variant v)
    {
        var pairs = new List<string>();
        foreach (var p in action.Parameters)
        {
            var source = p.BindingInfo?.BindingSource;
            if (source == BindingSource.Body || source == BindingSource.Path || source == BindingSource.Services || source == BindingSource.Header
                || source == BindingSource.Form || source == BindingSource.FormFile || p.ParameterType == typeof(CancellationToken)
                || typeof(IFormFile).IsAssignableFrom(p.ParameterType) || typeof(IFormFileCollection).IsAssignableFrom(p.ParameterType)) continue;
            if (IsSimple(p.ParameterType))
            {
                if (!action.AttributeRouteInfo!.Template!.Contains("{" + p.Name, StringComparison.OrdinalIgnoreCase))
                    pairs.Add($"{p.Name}={Uri.EscapeDataString(QueryValue(Value(p.ParameterType, v, 0)))}");
                continue;
            }
            foreach (var prop in p.ParameterType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!IsSimple(prop.PropertyType)) continue;
                if (action.AttributeRouteInfo!.Template!.Contains("{" + prop.Name, StringComparison.OrdinalIgnoreCase)) continue;
                pairs.Add($"{prop.Name}={Uri.EscapeDataString(QueryValue(Value(prop.PropertyType, v, 0)))}");
            }
        }
        return pairs.Count == 0 ? "" : "?" + string.Join('&', pairs);
    }

    private static Type? BodyType(ControllerActionDescriptor action) =>
        action.Parameters.FirstOrDefault(p => p.BindingInfo?.BindingSource == BindingSource.Body)?.ParameterType;

    private static bool TakesForm(ControllerActionDescriptor action) =>
        action.Parameters.Any(p => p.BindingInfo?.BindingSource == BindingSource.Form || p.BindingInfo?.BindingSource == BindingSource.FormFile
            || typeof(IFormFile).IsAssignableFrom(p.ParameterType) || typeof(IFormFileCollection).IsAssignableFrom(p.ParameterType));

    /// <summary>Files that lie: an SVG script named .png, an empty .xlsx, a name that climbs directories.</summary>
    private static MultipartFormDataContent HostileForm(ControllerActionDescriptor action, Variant v)
    {
        var form = new MultipartFormDataContent();
        var (bytes, name, type) = v switch
        {
            Variant.Large => ("<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>"u8.ToArray(), "../../../etc/anh.png", "image/png"),
            Variant.Small => (Array.Empty<byte>(), "rong.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            _ => (Encoding.UTF8.GetBytes(LongText(Variant.Large)), new string('a', 300) + ".csv", "text/csv"),
        };
        foreach (var p in action.Parameters)
        {
            if (typeof(IFormFile).IsAssignableFrom(p.ParameterType) || typeof(IFormFileCollection).IsAssignableFrom(p.ParameterType)
                || p.BindingInfo?.BindingSource == BindingSource.FormFile)
            {
                var file = new ByteArrayContent(bytes);
                file.Headers.ContentType = new MediaTypeHeaderValue(type);
                form.Add(file, p.BindingInfo?.BinderModelName ?? p.Name, name);
            }
            else if (p.BindingInfo?.BindingSource == BindingSource.Form)
            {
                if (IsSimple(p.ParameterType)) form.Add(new StringContent(QueryValue(Value(p.ParameterType, v, 0))), p.Name);
                else
                    foreach (var prop in p.ParameterType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (typeof(IFormFile).IsAssignableFrom(prop.PropertyType))
                        {
                            var file = new ByteArrayContent(bytes);
                            file.Headers.ContentType = new MediaTypeHeaderValue(type);
                            form.Add(file, prop.Name, name);
                        }
                        else if (IsSimple(prop.PropertyType)) form.Add(new StringContent(QueryValue(Value(prop.PropertyType, v, 0))), prop.Name);
                    }
            }
        }
        if (!form.Any()) form.Add(new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue(type) } }, "file", name);
        return form;
    }

    private static readonly string[] Malformed = ["{\"a\":", "[]", "null", "\"\"", "{\"a\":1e999999}", "{" + new string('[', 2000) + new string(']', 2000) + "}"];

    private sealed class Callers(ApiFactory factory)
    {
        public TestUser? Admin, Seller, Buyer;
        public TestStore? Store;

        public async Task EnsureAsync()
        {
            Store ??= await factory.CreateStoreAsync("01", products: [new("Ấm Dò Lỗi", "Đèn Bàn", 90_000, 5, "Việt Nam")]);
            Admin ??= await factory.CreateUserAsync(PermissionCatalog.All.Select(p => p.Code).ToArray());
            Buyer ??= await factory.CreateUserAsync();
            if (Seller is null)
            {
                var seller = await factory.CreateUserAsync();
                var shopId = Store.ShopId;
                await factory.WithDbAsync(async db =>
                {
                    db.ShopStaff.Add(new Domain.Shops.ShopStaff(shopId, seller.Id, Domain.Shops.ShopStaffRole.Manager, ShopPermissions.All));
                    await db.SaveChangesAsync();
                    return 0;
                });
                Seller = seller;
            }
        }

        public HttpClient For(string template) =>
            template.StartsWith("api/admin/", StringComparison.Ordinal) ? Admin!.Client
            : template.StartsWith("api/seller/", StringComparison.Ordinal) ? Seller!.Client
            : Buyer!.Client;

        /// <summary>A route that signs the caller out (logout, delete account, change password) leaves a fresh caller for the next.</summary>
        public void Forget(string template)
        {
            if (template.StartsWith("api/admin/", StringComparison.Ordinal)) Admin = null;
            else if (template.StartsWith("api/seller/", StringComparison.Ordinal)) { Seller = null; Store = null; }
            else Buyer = null;
        }
    }

    private async Task<List<string>> ProbeAsync(Func<Route, bool> which)
    {
        var callers = new Callers(factory);
        var failures = new List<string>();
        var probed = 0;
        foreach (var r in Routes().Where(which))
        {
            foreach (var attempt in Attempts(r))
            {
                await callers.EnsureAsync();
                var values = new Dictionary<string, string> { ["shopId"] = callers.Store!.ShopId.ToString() };
                var url = "/" + Parameter.Replace(r.Template, m => values.TryGetValue(m.Groups[2].Value, out var known) ? known
                    : m.Groups[3].Value.Contains("guid", StringComparison.Ordinal) ? Guid.NewGuid().ToString()
                    : m.Groups[3].Value.Contains("int", StringComparison.Ordinal) || m.Groups[3].Value.Contains("long", StringComparison.Ordinal) ? "2147483647"
                    : Uri.EscapeDataString(LongText(Variant.Undefined)[..60]));
                using var msg = new HttpRequestMessage(new HttpMethod(r.Method), url + attempt.Query) { Content = attempt.Content };
                msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                HttpResponseMessage res;
                try
                {
                    res = await callers.For(r.Template).SendAsync(msg);
                }
                catch (Exception e)
                {
                    failures.Add($"{r.Method} {r.Template} [{attempt.Name}] → {e.GetType().Name}: {e.Message}");
                    continue;
                }
                probed++;
                if ((int)res.StatusCode >= 500)
                {
                    var text = await res.Content.ReadAsStringAsync();
                    failures.Add($"{r.Method} {r.Template} [{attempt.Name}] → {(int)res.StatusCode} {text[..Math.Min(200, text.Length)]}");
                }
                if (res.StatusCode == HttpStatusCode.Unauthorized || r.Template.Contains("logout", StringComparison.Ordinal)
                    || r.Template.Contains("password", StringComparison.Ordinal) || r.Template.Contains("account/delete", StringComparison.Ordinal))
                    callers.Forget(r.Template);
            }
        }
        output.WriteLine($"probed {probed} requests");
        foreach (var f in failures) output.WriteLine(f);
        return failures;
    }

    private sealed record Attempt(string Name, string Query, HttpContent? Content);

    private static IEnumerable<Attempt> Attempts(Route r)
    {
        var bodyType = BodyType(r.Action);
        var form = TakesForm(r.Action);
        foreach (var v in Enum.GetValues<Variant>())
        {
            HttpContent? content = null;
            if (r.Method is "POST" or "PUT" or "PATCH")
                content = form ? HostileForm(r.Action, v)
                    : new StringContent(bodyType is null ? "{}" : JsonSerializer.Serialize(Value(bodyType, v, 0)), Encoding.UTF8, "application/json");
            yield return new Attempt(v.ToString(), Query(r.Action, v), content);
        }
        if (bodyType is not null)
            foreach (var raw in Malformed)
                yield return new Attempt("malformed " + raw[..Math.Min(12, raw.Length)], "", new StringContent(raw, Encoding.UTF8, "application/json"));
    }

    [Fact]
    public async Task Every_write_route_answers_hostile_input_with_a_4xx_never_a_5xx()
    {
        var failures = await ProbeAsync(r => r.Method is "POST" or "PUT" or "PATCH");
        failures.Should().BeEmpty("dữ liệu xấu phải bị từ chối bằng 4xx có lời nhắn, không phải 5xx: " + string.Join("\n", failures));
    }

    [Fact]
    public async Task Every_read_route_answers_hostile_query_values_with_a_4xx_never_a_5xx()
    {
        var failures = await ProbeAsync(r => r.Method is "GET" && !r.Template.Contains("stream", StringComparison.Ordinal)
            && !r.Template.Contains("sse", StringComparison.Ordinal));
        failures.Should().BeEmpty("tham số truy vấn xấu phải bị từ chối bằng 4xx, không phải 5xx: " + string.Join("\n", failures));
    }
}
