using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using ShopHub.Api.Security;
using ShopHub.Application.Security;

namespace ShopHub.UnitTests.SourceScan;

/// <summary>
/// HSMT 3.1 / NĐ 13: an admin endpoint that opens one record's personal data (a route with an id) or exports it is
/// journaled by [PersonalData] — the attribute, not code in each action. A new endpoint of that kind fails here until it
/// carries the attribute or states why it holds no personal data.
/// </summary>
public class PersonalDataAuditCoverageTests
{
    // Permissions that open members', buyers' and customers' data
    private static readonly HashSet<string> PersonalPermissions =
    [
        Permissions.UserView, Permissions.OrderView, Permissions.GiftView, Permissions.CrmCustomerView, Permissions.ChatReview,
        Permissions.SupportChat, Permissions.MemberManage, Permissions.SmsMonitor, Permissions.DataHandover,
    ];

    // Routes of that kind which hold no personal data (why)
    private static readonly Dictionary<string, string> NoPersonalData = new()
    {
        ["GET api/admin/users/{id:guid}/permissions"] = "the account's permissions, no personal data",
        ["GET api/admin/crm/campaigns/{id:guid}"] = "a campaign and its totals (recipients counted, not listed)",
        ["GET api/admin/members/import/{id:guid}"] = "progress of an import run (row counts)",
        ["GET api/admin/members/import/template"] = "the empty Excel template",
        ["GET api/admin/crm/customers/template"] = "the empty Excel template",
    };

    private static IEnumerable<(string Key, MethodInfo Action, Type Controller)> AdminReads() =>
        typeof(RequirePermissionAttribute).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public).SelectMany(m =>
                m.GetCustomAttributes<HttpMethodAttribute>().SelectMany(h => h.HttpMethods.Select(verb =>
                {
                    var prefix = t.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty;
                    var template = string.IsNullOrEmpty(h.Template) ? prefix : $"{prefix}/{h.Template}";
                    return ($"{verb} {template}", m, t);
                }))))
            .Where(e => e.Item1.StartsWith("GET api/admin/", StringComparison.Ordinal));

    private static bool NeedsAudit(string key, MethodInfo action, Type controller)
    {
        var perms = action.GetCustomAttributes<RequirePermissionAttribute>().Concat(controller.GetCustomAttributes<RequirePermissionAttribute>())
            .Select(p => p.Permission);
        if (!perms.Any(PersonalPermissions.Contains)) return false;
        var template = key[4..];
        return template.Contains('{') || template.Contains("export", StringComparison.OrdinalIgnoreCase)
               || template.EndsWith("/errors", StringComparison.Ordinal);
    }

    [Fact]
    public void Every_admin_detail_or_export_of_personal_data_is_journaled()
    {
        var candidates = AdminReads().Where(e => NeedsAudit(e.Key, e.Action, e.Controller)).ToList();
        candidates.Should().HaveCountGreaterThan(8);
        var missing = candidates
            .Where(e => !NoPersonalData.ContainsKey(e.Key) && e.Action.GetCustomAttribute<PersonalDataAttribute>() is null)
            .Select(e => e.Key).ToList();
        missing.Should().BeEmpty("xem chi tiết / xuất dữ liệu cá nhân phải ghi nhật ký VIEW_PERSONAL_DATA / EXPORT_PERSONAL_DATA");
    }

    [Fact]
    public void The_exemption_list_only_names_routes_that_exist()
    {
        var keys = AdminReads().Select(e => e.Key).ToHashSet();
        NoPersonalData.Keys.Where(k => !keys.Contains(k)).Should().BeEmpty();
    }

    [Fact]
    public void A_personal_data_marker_names_an_existing_route_value()
    {
        var wrong = AdminReads()
            .Where(e => e.Action.GetCustomAttribute<PersonalDataAttribute>() is { IdRouteValue: { } id } && !e.Key.Contains("{" + id, StringComparison.Ordinal))
            .Select(e => e.Key).ToList();
        wrong.Should().BeEmpty();
    }
}
