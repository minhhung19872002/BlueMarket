using FluentAssertions;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Security;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;

namespace ShopHub.UnitTests;

/// <summary>HSMT 3.1: the TECH_OPS role, break-glass grants and the log query builder.</summary>
public class OperatorAccessUnitTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 20, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Tech_ops_holds_only_operational_permissions()
    {
        var role = RoleCatalog.All.Single(r => r.Code == RoleCatalog.TechOps);
        role.Permissions.Should().BeEquivalentTo(RoleCatalog.TechOpsPermissions);
        role.Permissions.Should().NotContain([
            Permissions.All, Permissions.UserView, Permissions.OrderView, Permissions.GiftView, Permissions.CrmCustomerView, Permissions.ChatReview,
            Permissions.SupportChat, Permissions.MemberManage, Permissions.SmsMonitor, Permissions.DataHandover, Permissions.AuditLogView,
            Permissions.SystemLogView, Permissions.FinanceLedgerView, Permissions.ReportView, Permissions.BreakGlassApprove,
        ]);
    }

    [Fact]
    public void Only_tld_reads_the_system_logs_and_approves_break_glass()
    {
        RoleCatalog.All.Where(r => r.Permissions.Contains(Permissions.SystemLogView)).Select(r => r.Code).Should().Equal(RoleCatalog.TldAdmin);
        RoleCatalog.All.Where(r => r.Permissions.Contains(Permissions.BreakGlassApprove)).Select(r => r.Code).Should().Equal(RoleCatalog.TldAdmin);
        BreakGlassCatalog.Grantable.Should().NotContain([Permissions.All, Permissions.RoleManage, Permissions.UserAssignRole, Permissions.SecurityManage,
            Permissions.DataHandover, Permissions.SystemLogView, Permissions.BreakGlassApprove, Permissions.BreakGlassRequest]);
    }

    [Fact]
    public void A_grant_is_active_only_between_approval_and_expiry()
    {
        var ops = Guid.NewGuid();
        var grant = new BreakGlassGrant(ops, "Sự cố thanh toán", [Permissions.OrderView], 60, Now);
        grant.IsActive(Now).Should().BeFalse("chờ duyệt");
        grant.StatusAt(Now.AddMinutes(61)).Should().Be(BreakGlassStatus.Expired, "không ai duyệt kịp");

        var approveAt = Now.AddMinutes(10);
        FluentActions.Invoking(() => grant.Approve(ops, null, approveAt)).Should().Throw<BusinessRuleException>("không tự duyệt");
        grant.Approve(Guid.NewGuid(), "OK", approveAt);
        grant.ExpiresAt.Should().Be(approveAt.AddMinutes(60), "thời hạn tính từ lúc duyệt");
        grant.IsActive(approveAt.AddMinutes(59)).Should().BeTrue();
        grant.IsActive(approveAt.AddMinutes(60)).Should().BeFalse("hết hạn đúng giờ, không chờ việc nền");
        grant.Expire(approveAt.AddMinutes(30)).Should().BeFalse();
        grant.Expire(approveAt.AddMinutes(60)).Should().BeTrue();
        grant.Status.Should().Be(BreakGlassStatus.Expired);
        grant.Expire(approveAt.AddMinutes(61)).Should().BeFalse("chỉ ghi một lần");
    }

    [Theory]
    [InlineData(14)]
    [InlineData(241)]
    public void A_grant_lasts_at_most_four_hours(int minutes) =>
        FluentActions.Invoking(() => new BreakGlassGrant(Guid.NewGuid(), "Sự cố", [Permissions.OrderView], minutes, Now))
            .Should().Throw<BusinessRuleException>();

    [Fact]
    public void Revoking_ends_the_grant_now_and_notices_are_throttled()
    {
        var grant = new BreakGlassGrant(Guid.NewGuid(), "Sự cố", [Permissions.OrderView], 240, Now);
        grant.Approve(Guid.NewGuid(), null, Now);
        grant.RecordUse(Now, TimeSpan.FromMinutes(10)).Should().BeTrue("báo ngay lần đầu");
        grant.RecordUse(Now.AddMinutes(5), TimeSpan.FromMinutes(10)).Should().BeFalse();
        grant.RecordUse(Now.AddMinutes(11), TimeSpan.FromMinutes(10)).Should().BeTrue();
        grant.UseCount.Should().Be(3);

        grant.Revoke(Guid.NewGuid(), "Xong", Now.AddMinutes(20));
        grant.IsActive(Now.AddMinutes(20)).Should().BeFalse();
        grant.StatusAt(Now.AddMinutes(21)).Should().Be(BreakGlassStatus.Revoked);
    }

    [Fact]
    public void Log_queries_come_from_filters_and_quote_free_text()
    {
        LogQl.Build(SystemLogSource.Db, null, null, null).Should().Be("{source=\"db\"}");
        LogQl.Build(SystemLogSource.Host, "hung", SystemLogLevel.Warning, "sudo").Should()
            .Be("{source=~\"host|gateway\"} |= \"hung\" |~ \"(?i)(warn|error|fatal|panic|crit|fail|denied|invalid)\" |= \"sudo\"");
        LogQl.Build(SystemLogSource.Db, "app", null, "a\"} or {x=\"\\").Should()
            .Be("{source=\"db\"} |= \"user=app\" |= \"a\\\"} or {x=\\\"\\\\\"");
    }
}
