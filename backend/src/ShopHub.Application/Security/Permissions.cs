namespace ShopHub.Application.Security;

// Platform admin permission tree: MODULE.ENTITY.ACTION
public static class Permissions
{
    // Super admin wildcard
    public const string All = "*";

    public const string SystemParameterView = "SYS.PARAMETER.VIEW";
    public const string SystemParameterUpdate = "SYS.PARAMETER.UPDATE";
    public const string AuditLogView = "SYS.AUDIT.VIEW";
    public const string JobDashboardView = "SYS.JOB.VIEW";
    public const string SearchReindex = "SYS.SEARCH.REINDEX";
    public const string JobRun = "SYS.JOB.RUN";

    public const string UserView = "IAM.USER.VIEW";
    public const string UserLock = "IAM.USER.LOCK";
    public const string UserAssignRole = "IAM.USER.ASSIGN_ROLE";
    public const string RoleView = "IAM.ROLE.VIEW";
    public const string RoleManage = "IAM.ROLE.MANAGE";
    // UC40: cây tổ chức công đoàn, xác minh đoàn viên
    public const string MemberManage = "IAM.MEMBER.MANAGE";

    public const string CategoryManage = "CATALOG.CATEGORY.MANAGE";
    public const string BrandManage = "CATALOG.BRAND.MANAGE";
    public const string ProductReview = "CATALOG.PRODUCT.REVIEW";
    public const string ProductBan = "CATALOG.PRODUCT.BAN";
    public const string ShopView = "SHOP.SHOP.VIEW";
    public const string ShopReview = "SHOP.SHOP.REVIEW";
    public const string ShopLock = "SHOP.SHOP.LOCK";
    public const string ShopLabel = "SHOP.SHOP.LABEL";

    public const string VoucherManage = "PROMO.VOUCHER.MANAGE";
    public const string CoinGrant = "PROMO.COIN.GRANT";
    public const string OrderView = "SALES.ORDER.VIEW";
    public const string DisputeResolve = "SALES.DISPUTE.RESOLVE";
    public const string ReviewModerate = "CATALOG.REVIEW.MODERATE";

    public const string FinanceLedgerView = "FINANCE.LEDGER.VIEW";
    public const string FinanceFeeManage = "FINANCE.FEE.MANAGE";
    public const string FinanceWithdrawalApprove = "FINANCE.WITHDRAWAL.APPROVE";
    public const string FinanceReconcile = "FINANCE.RECONCILE";
    public const string MarketingManage = "PROMO.MARKETING.MANAGE";
    // Từ khoá hot thủ công (VI.6, F8): its own screen, without access to every system parameter
    public const string HotKeywordManage = "PROMO.HOT_KEYWORD.MANAGE";
    public const string UserResetPassword = "IAM.USER.RESET_PASSWORD";
    public const string ShopPenalty = "SHOP.SHOP.PENALTY";
    public const string OrderIntervene = "SALES.ORDER.INTERVENE";
    public const string ReportView = "REPORT.REPORT.VIEW";
    public const string ContentManage = "SYS.CONTENT.MANAGE";
    public const string ProviderManage = "SYS.PROVIDER.MANAGE";
    public const string ChatReview = "ENGAGE.CHAT.REVIEW";
    // UC55: answer buyers in the "Chat với CSKH" inbox
    public const string SupportChat = "ENGAGE.SUPPORT.CHAT";
    // SPEC 7.1 phiếu quà tặng Công đoàn
    public const string GiftView = "PROMO.GIFT.VIEW";
    public const string GiftManage = "PROMO.GIFT.MANAGE";
    // SPEC 7.2 giám sát SMS
    public const string SmsMonitor = "SYS.SMS.VIEW";
    // Spec 11: xuất dữ liệu bàn giao (TLĐ, end of contract)
    public const string DataHandover = "SYS.DATA.HANDOVER";
    // UC60–UC62 CRM: khách hàng, trạng thái, hạng
    public const string CrmCustomerView = "CRM.CUSTOMER.VIEW";
    public const string CrmCustomerManage = "CRM.CUSTOMER.MANAGE";
    // ATTT cấp độ 2: admin address whitelist, per-user permissions overview
    public const string SecurityManage = "SYS.SECURITY.MANAGE";
    // HSMT 3.1: TLĐ searches the server / database / software logs ("Nhật ký hệ thống")
    public const string SystemLogView = "SYS.LOG.VIEW";
    // SPEC 7.2 totals only (no phone numbers, no message text): the operator's technical staff watch delivery with it
    public const string SmsStats = "SYS.SMS.STATS";
    // HSMT 3.1 break-glass: the operator's technical staff ask for temporary access to data, TLĐ approves
    public const string BreakGlassRequest = "SYS.BREAKGLASS.REQUEST";
    public const string BreakGlassApprove = "SYS.BREAKGLASS.APPROVE";
    // NĐ 13/2023: see phone numbers in full on back-office lists (everyone else sees 0912***678)
    // TODO-CONFIRM: Q47 — granted to SUPER_ADMIN (*) and TLD_ADMIN only; should operators / CSKH (TLD_OPERATOR) see full numbers?
    public const string PiiViewFull = "IAM.PII.VIEW_FULL";

    public const string ClaimType = "perm";
}

public record PermissionDefinition(string Code, string Module, string Name);

public static class PermissionCatalog
{
    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(Permissions.SystemParameterView, "Hệ thống", "Xem tham số hệ thống"),
        new(Permissions.SystemParameterUpdate, "Hệ thống", "Sửa tham số hệ thống"),
        new(Permissions.AuditLogView, "Hệ thống", "Xem nhật ký thao tác"),
        new(Permissions.JobDashboardView, "Hệ thống", "Xem bảng việc nền"),
        new(Permissions.SearchReindex, "Hệ thống", "Lập lại chỉ mục tìm kiếm"),
        new(Permissions.JobRun, "Hệ thống", "Chạy ngay một việc nền"),
        new(Permissions.UserView, "Người dùng", "Xem người dùng"),
        new(Permissions.MemberManage, "Người dùng", "Quản lý đơn vị công đoàn, xác minh đoàn viên"),
        new(Permissions.GiftView, "Phiếu quà tặng", "Xem đợt phát hành, phiếu quà tặng, đối soát và báo cáo phiếu quà tặng Công đoàn"),
        new(Permissions.GiftManage, "Phiếu quà tặng", "Tạo, phát hành, thu hồi phiếu quà tặng Công đoàn; lập và đánh dấu thanh toán kỳ đối soát"),
        new(Permissions.UserLock, "Người dùng", "Khoá / mở khoá người dùng"),
        new(Permissions.UserAssignRole, "Người dùng", "Gán vai trò quản trị"),
        new(Permissions.RoleView, "Phân quyền", "Xem vai trò"),
        new(Permissions.RoleManage, "Phân quyền", "Tạo / sửa / xoá vai trò"),
        new(Permissions.CategoryManage, "Ngành hàng", "Quản lý danh mục & thuộc tính"),
        new(Permissions.BrandManage, "Ngành hàng", "Quản lý thương hiệu"),
        new(Permissions.ProductReview, "Sản phẩm", "Duyệt sản phẩm"),
        new(Permissions.ProductBan, "Sản phẩm", "Khoá / mở khoá sản phẩm vi phạm"),
        new(Permissions.ShopView, "Shop", "Xem shop & hồ sơ KYC"),
        new(Permissions.ShopReview, "Shop", "Duyệt đăng ký shop"),
        new(Permissions.ShopLock, "Shop", "Khoá / mở khoá shop"),
        new(Permissions.ShopLabel, "Shop", "Cấp nhãn Mall / Yêu thích"),
        new(Permissions.VoucherManage, "Khuyến mãi", "Tạo / sửa / dừng voucher của sàn"),
        new(Permissions.CoinGrant, "Khuyến mãi", "Cộng / trừ Xu Chợ Tết cho người dùng"),
        new(Permissions.OrderView, "Đơn hàng", "Xem đơn hàng toàn sàn"),
        new(Permissions.DisputeResolve, "Đơn hàng", "Phân xử khiếu nại trả hàng"),
        new(Permissions.ReviewModerate, "Sản phẩm", "Xử lý báo cáo đánh giá vi phạm"),
        new(Permissions.FinanceLedgerView, "Tài chính", "Xem sổ cái và số dư"),
        new(Permissions.FinanceFeeManage, "Tài chính", "Đặt biểu phí theo ngành"),
        new(Permissions.FinanceWithdrawalApprove, "Tài chính", "Duyệt / từ chối rút tiền"),
        new(Permissions.FinanceReconcile, "Tài chính", "Đối soát với cổng thanh toán và đơn vị vận chuyển"),
        new(Permissions.MarketingManage, "Khuyến mãi", "Khung Flash Sale, duyệt đăng ký, banner, chiến dịch"),
        new(Permissions.HotKeywordManage, "Từ khoá hot", "Danh sách từ khoá hot hiện dưới ô tìm kiếm khi lượt tìm thật còn ít"),
        new(Permissions.UserResetPassword, "Người dùng", "Đặt lại mật khẩu người dùng"),
        new(Permissions.ShopPenalty, "Shop", "Ghi / gỡ điểm phạt shop"),
        new(Permissions.OrderIntervene, "Đơn hàng", "Can thiệp đơn: huỷ, xử lý hoàn tiền lỗi (bắt buộc lý do)"),
        new(Permissions.ReportView, "Báo cáo", "Xem tổng quan và báo cáo toàn sàn"),
        new(Permissions.ContentManage, "Hệ thống", "Trang tĩnh, trợ giúp, mẫu thư / SMS"),
        new(Permissions.ProviderManage, "Hệ thống", "Bật / tắt đơn vị vận chuyển và cổng thanh toán"),
        new(Permissions.DataHandover, "Hệ thống", "Xuất dữ liệu bàn giao: toàn bộ dữ liệu nghiệp vụ (CSV từng bảng, mô tả cấu trúc, bản dump)"),
        new(Permissions.SmsMonitor, "Hệ thống", "Giám sát SMS: số tin đã gửi / thành công / thất bại, gói còn lại, tra cứu tin theo số điện thoại"),
        new(Permissions.ChatReview, "Chat", "Xem hội thoại bị báo cáo và xử lý (có ghi nhật ký mỗi lần xem)"),
        new(Permissions.SupportChat, "Chat", "Trả lời người mua trong hộp thư Chat với CSKH"),
        new(Permissions.CrmCustomerView, "CRM", "Xem danh sách khách hàng, hồ sơ 360°, lịch sử mua hàng, trạng thái và hạng khách hàng"),
        new(Permissions.CrmCustomerManage, "CRM", "Thêm / import khách hàng, đổi trạng thái, ghi chú; quản lý danh mục trạng thái và hạng khách hàng"),
        new(Permissions.SecurityManage, "Hệ thống", "Chính sách bảo mật: danh sách địa chỉ IP được vào phân hệ quản trị"),
        new(Permissions.SystemLogView, "Hệ thống", "Nhật ký hệ thống: tra cứu nhật ký phần mềm, cơ sở dữ liệu và máy chủ"),
        new(Permissions.SmsStats, "Hệ thống", "Giám sát SMS mức số liệu tổng (không xem số điện thoại, nội dung tin)"),
        new(Permissions.BreakGlassRequest, "Hệ thống", "Yêu cầu truy cập khẩn cấp vào dữ liệu để xử lý sự cố (cần TLĐ duyệt, tối đa 4 giờ)"),
        new(Permissions.BreakGlassApprove, "Hệ thống", "Duyệt / từ chối / thu hồi yêu cầu truy cập khẩn cấp"),
        new(Permissions.PiiViewFull, "Người dùng", "Xem đầy đủ số điện thoại trên các danh sách quản trị (không có quyền này: chỉ thấy dạng 0912***678)"),
    ];
}

public record RoleDefinition(string Code, string Name, string Description, IReadOnlyList<string> Permissions);

// Seeded system roles (spec VI.9). Later phases extend their permission lists.
public static class RoleCatalog
{
    public const string SuperAdmin = "SUPER_ADMIN";
    // Chợ Tết Công đoàn 2027 (SPEC 2.3)
    public const string TldAdmin = "TLD_ADMIN";
    public const string TldOperator = "TLD_OPERATOR";
    public const string CrmManager = "CRM_MANAGER";
    // HSMT 3.1: the operator's technical staff — run the platform, never read TLĐ's data
    public const string TechOps = "TECH_OPS";

    /// <summary>
    /// Everything TECH_OPS may hold: background jobs, search index, SMS totals, technical parameters (read), backups
    /// (SYS.JOB.VIEW) and asking for break-glass access. Nothing that opens orders, members, gift vouchers, CRM, chat or the
    /// handover export. TechOpsAccessTests holds the role to this list.
    /// </summary>
    public static readonly IReadOnlyList<string> TechOpsPermissions =
    [
        Permissions.JobDashboardView, Permissions.JobRun, Permissions.SearchReindex, Permissions.SmsStats, Permissions.SystemParameterView,
        Permissions.BreakGlassRequest,
    ];

    public static readonly IReadOnlyList<RoleDefinition> All =
    [
        new(SuperAdmin, "Quản trị cao nhất", "Toàn quyền trên sàn.", [Permissions.All]),
        new("OPERATIONS", "Vận hành", "Vận hành đơn hàng, người dùng, shop.",
            [Permissions.UserView, Permissions.UserLock, Permissions.AuditLogView, Permissions.SystemParameterView,
             Permissions.ShopView, Permissions.ShopReview, Permissions.ShopLock, Permissions.ShopLabel, Permissions.OrderView,
             Permissions.JobRun, Permissions.UserResetPassword, Permissions.ShopPenalty, Permissions.OrderIntervene, Permissions.ReportView,
             Permissions.ContentManage, Permissions.ProviderManage, Permissions.MemberManage, Permissions.SmsMonitor, Permissions.SmsStats]),
        new("CONTENT_REVIEW", "Duyệt nội dung", "Duyệt sản phẩm, xử lý vi phạm.",
            [Permissions.UserView, Permissions.ProductReview, Permissions.ProductBan, Permissions.ShopView,
             Permissions.CategoryManage, Permissions.BrandManage, Permissions.ShopPenalty, Permissions.ContentManage, Permissions.ChatReview]),
        new("CUSTOMER_SERVICE", "Chăm sóc khách hàng", "Hỗ trợ người mua và người bán.",
            [Permissions.UserView, Permissions.OrderView, Permissions.DisputeResolve, Permissions.ReviewModerate, Permissions.UserResetPassword,
             Permissions.ChatReview, Permissions.SupportChat]),
        new("ACCOUNTING", "Kế toán", "Đối soát, giải ngân, báo cáo tài chính.",
            [Permissions.AuditLogView, Permissions.OrderView, Permissions.FinanceLedgerView, Permissions.FinanceFeeManage,
             Permissions.FinanceWithdrawalApprove, Permissions.FinanceReconcile, Permissions.JobRun, Permissions.ReportView, Permissions.OrderIntervene,
             Permissions.GiftView]),
        new("MARKETING", "Marketing", "Voucher, Flash Sale, chiến dịch.",
            [Permissions.SystemParameterView, Permissions.VoucherManage, Permissions.CoinGrant, Permissions.MarketingManage, Permissions.ReportView,
             Permissions.HotKeywordManage, Permissions.CrmCustomerView, Permissions.CrmCustomerManage]),
        new(TldAdmin, "Cán bộ TLĐ", "Chủ trì thuê dịch vụ: xem toàn bộ dữ liệu, báo cáo và nhật ký hệ thống (chỉ xem).",
            [Permissions.UserView, Permissions.RoleView, Permissions.AuditLogView, Permissions.SystemParameterView, Permissions.JobDashboardView,
             Permissions.ShopView, Permissions.OrderView, Permissions.FinanceLedgerView, Permissions.ReportView, Permissions.GiftView,
             Permissions.SmsMonitor, Permissions.CrmCustomerView, Permissions.DataHandover, Permissions.SystemLogView, Permissions.SmsStats,
             Permissions.BreakGlassApprove, Permissions.PiiViewFull]),
        new(TldOperator, "Vận hành / CSKH", "Tra cứu đơn hàng, tài khoản và hỗ trợ đoàn viên, cửa hàng.",
            [Permissions.UserView, Permissions.OrderView, Permissions.ShopView, Permissions.UserResetPassword, Permissions.DisputeResolve,
             Permissions.ReviewModerate, Permissions.ChatReview, Permissions.MemberManage, Permissions.SupportChat]),
        new(CrmManager, "Cán bộ CRM", "Khuyến mãi, Flash Sale, khách hàng, chiến dịch, landing page.",
            [Permissions.UserView, Permissions.VoucherManage, Permissions.CoinGrant, Permissions.MarketingManage, Permissions.HotKeywordManage,
             Permissions.ReportView, Permissions.CrmCustomerView, Permissions.CrmCustomerManage]),
        // TODO-CONFIRM: TECH_OPS reads technical parameters but does not change them (SYS.PARAMETER.UPDATE covers business
        // rules too); a change goes through TLĐ / SUPER_ADMIN
        new(TechOps, "Kỹ thuật vận hành", "Kỹ thuật của đơn vị vận hành: việc nền, giám sát, sao lưu — không xem dữ liệu nghiệp vụ, dữ liệu cá nhân.",
            TechOpsPermissions),
    ];
}
