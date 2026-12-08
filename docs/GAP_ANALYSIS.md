# GAP ANALYSIS — Chợ Tết Công đoàn 2027 trên nền ShopHub

> Phase 0 của `docs/SPEC.md` (bản sao `PROMPT_ChoTetCongDoan2027.md`). Khảo sát trên nhánh `chotet-congdoan-2027`,
> tách từ ShopHub `main` @ `c0027f2` (ShopHub đã xong Phase 0–13, đang Phase 14 rà soát).
> Ước lượng = giờ công của 1 senior dev, đã tính việc tái sử dụng code ShopHub; chưa gồm test E2E/ảnh minh hoạ (tính riêng ở mục 3).

Ký hiệu đường dẫn: `Dom/` = `backend/src/ShopHub.Domain/`, `App/` = `backend/src/ShopHub.Application/`,
`Infra/` = `backend/src/ShopHub.Infrastructure/`, `Api/` = `backend/src/ShopHub.Api/Controllers/`,
`Rep/` = `backend/src/ShopHub.Reporting/`, `web/ seller/ admin/` = `<app>/src/pages/`.

## 1. Tổng quan

| | Có | Một phần | Chưa | Tổng UC | Giờ |
|---|---|---|---|---|---|
| A. Quản trị hệ thống (UC01–05) | 0 | 4 | 1 | 5 | 114 |
| B. Quản lý cửa hàng (UC06–27, không có UC12) | 0 | 9 | 12 | 21 | 472 |
| C. Sàn thương mại (UC28–56) | 17 | 9 | 3 | 29 | 205 |
| D. CRM (UC57–64) | 0 | 7 | 1 | 8 | 152 |
| **Cộng UC** | **17** | **29** | **17** | **63** | **943** |
| E. Ngoài bảng UC (ATTT, e-gift, OTP, import, ảnh, mobile, hạ tầng, tài liệu) — mục 3 | | | | | 818 |
| **Tổng ước lượng** | | | | | **≈ 1.760 giờ** (≈ 11 người-tháng) |

Nhận định nhanh:
- **Phía người mua (C) gần như sẵn sàng**: danh mục, tìm kiếm không dấu có facet, chi tiết sản phẩm, giỏ theo shop, checkout tách đơn + idempotency, 6 tab đơn hàng, chat SignalR, đánh giá, trả hàng. Thiếu: tin tức, mua hộ (UC53), bộ đếm truy cập, e-gift voucher.
- **Phía người bán (B) thiếu mảng "kế toán – kho" kiểu phần mềm bán hàng**: đối tác KH/NCC, phiếu thu/chi, công nợ, phiếu nhập/xuất/trả, sổ kho, báo cáo XNT; danh mục màu/size/đơn vị/kệ; bản tin của shop. Đây là khối việc lớn nhất (~470 giờ).
- **Thay đổi kiến trúc lớn nhất:** tồn kho ShopHub là **một con số trên SKU** (`Sku.Stock/Reserved`); UC23–26 cần **tồn theo kho/chi nhánh/kệ** (`StockBalance`) và sổ kho có giá vốn → phải sửa logic giữ hàng khi đặt đơn.
- **ATTT cấp độ 2** có nền tốt (JWT 15', refresh xoay vòng, khoá khi sai N lần, `MustChangePassword`, audit interceptor che trường nhạy cảm, security headers, AES-GCM) nhưng thiếu: captcha, 2FA admin, hết hạn/lịch sử mật khẩu, idle timeout, whitelist IP, secret nhập qua UI, hash PBKDF2-SHA512.
- **Chưa có:** mobile app, dịch vụ tìm kiếm ảnh, Kubernetes/Helm, Prometheus/Grafana/Loki.

## 2. Bảng đối chiếu UC01–UC64

### A. Quản trị hệ thống

| Mã UC | Tên | Đã có trong ShopHub? | File/màn hình liên quan | Việc cần làm | Ước lượng (giờ) |
|---|---|---|---|---|---|
| UC01 | Truy cập hệ thống (QTHT) | Một phần | `App/Features/Auth/AuthCommands.cs` (LoginHandler: phone/email/username, khoá sau `AUTH.MAX_FAILED_LOGIN`), `PasswordChangeGateMiddleware.cs`, `admin/LoginPage.tsx`, `ChangePasswordPage.tsx`; logout thu hồi họ refresh token | Captcha sau 3 lần sai, 2FA (TOTP/OTP SMS) cho admin, cảnh báo "còn x lần", ghi AuditLog đăng nhập thành công/thất bại/đăng xuất (hiện dùng `ExecuteUpdate` nên bỏ qua interceptor), gắn whitelist IP & hết hạn mật khẩu (mục 6) | 24 |
| UC02 | Nhóm quyền hệ thống | Một phần | `Dom/Iam/Credentials.cs` (Role.IsSystem, Permission, RolePermission, UserRole), `App/Security/Permissions.cs` (~37 mã `MODULE.ENTITY.ACTION`, wildcard `*`), `Api/Admin/IamController.cs`, `admin/RolesPage.tsx` | Ma trận cây chức năng × hành động (Xem/Thêm/Sửa/Xóa/Duyệt/In/Xuất) — tách mã quyền mịn hơn; trạng thái + tìm kiếm nhóm quyền; bảng `UserPermission` (cấp thêm/loại trừ) và gộp vào claim JWT; seed 8 vai trò của spec (SUPER_ADMIN…CRM_MANAGER) | 28 |
| UC03 | Quản lý nhân viên | Một phần | `admin/UsersPage.tsx`, `IamController` (danh sách, khoá/mở, gán vai trò), `POST admin/users/{id}/reset-password` (`App/Features/Admin/PlatformAdminFeatures.cs`, hiện mật khẩu tạm trên màn hình) | Thêm mới nhân viên từ admin; trường phòng ban/chức vụ; tìm kiếm nâng cao; gửi mật khẩu tạm qua email/SMS thay vì hiển thị | 20 |
| UC04 | Quản lý cửa hàng | Một phần | `Dom/Shops/Shop.cs` (PendingReview→Active/Rejected kèm lý do, `ShopKyc` bucket riêng, CCCD mã hoá), `Api/Admin/CatalogAdminController.cs`, `admin/ShopsPage.tsx`; nhân viên shop chỉ ở phía seller (`ShopStaff`) | Admin tạo shop + tự tạo tài khoản SHOP_OWNER và gửi thông tin đăng nhập; entity `ShopBranch` (có thể mở rộng `ShopWarehouse`); xem nhân viên của shop; tìm theo MST/tỉnh/ngành; chọn số bản ghi/trang | 26 |
| UC05 | Quản lý shop liên kết | Chưa | — | Entity `LinkedShop`/nhóm shop, màn hình cài đặt (thứ tự, bật/tắt), khối "Shop liên kết" trên trang shop, cho voucher dùng chung trong `VoucherRules` | 16 |

### B. Quản lý cửa hàng

| Mã UC | Tên | Đã có trong ShopHub? | File/màn hình liên quan | Việc cần làm | Ước lượng (giờ) |
|---|---|---|---|---|---|
| UC06 | Truy cập hệ thống (người bán) | Một phần | `seller/LoginPage.tsx` (mật khẩu), `Api/AuthController.cs` (login, login-otp, refresh, logout) | Tab đăng nhập OTP, quên mật khẩu trong app seller, captcha/chính sách như UC01 | 16 |
| UC07 | Đăng ký tài khoản | Một phần | `seller/RegisterShopPage.tsx` → `POST api/seller/shops` (kho, KYC cá nhân/doanh nghiệp), `App/Identity/OtpService.cs` | Một luồng liền: thông tin DN + người đại diện + SĐT OTP + tạo tài khoản; kiểm tra trùng MST; `ShopLegalDocument` dạng danh sách (GPKD, ATTP…); quên mật khẩu phía seller | 24 |
| UC08 | Thông tin tài khoản | Một phần | `seller/ShopSettingsPage.tsx` (mô tả, logo, ảnh bìa), `ShopStatusPage.tsx` (nộp lại KYC khi bị từ chối), `DecorationPage.tsx` | Ảnh đầu trang/chân trang, crop + kiểm tra kích thước; **rich text editor** (chưa có thư viện nào); cập nhật hồ sơ pháp lý khi đã duyệt → chờ duyệt lại; đổi mật khẩu trong app seller | 20 |
| UC09 | Danh mục hàng hóa | Một phần (mạnh) | `Dom/Catalog/Product.cs` (2 tầng biến thể, `Sku`, tối đa 9 ảnh, video, trạng thái Draft/PendingReview/Active/Hidden), `seller/ProductEditorPage.tsx`, `ProductsPage.tsx`, `BulkPage.tsx` + `Rep/ProductSheets.cs` (import Excel chạy nền) | Thêm trường: mã hàng, cờ "Hàng Việt Nam" + xuất xứ, đơn vị tính, giá ưu đãi Chợ Tết, barcode, kệ, tồn tối thiểu, bảo hành; sinh mã SKU tự động; **QR code** PNG/PDF in hàng loạt (chưa có thư viện QR, `Rep/Barcode.cs` chỉ Code39); import kèm ảnh URL/zip; cấu hình bắt buộc duyệt | 40 |
| UC10 | Danh mục khách hàng / nhà cung cấp | Chưa | — | Entity `Partner` + `PartnerAddress`, CRUD, import Excel, hạn mức công nợ, màn hình seller | 28 |
| UC11 | Danh mục loại hàng | Một phần | `Dom/Catalog/Category.cs` (cây 3 cấp của sàn), `ShopCategory` phẳng (`Dom/Shops/ShopStorefront.cs`), `seller/ShopCategoriesPage.tsx` | Loại hàng của shop dạng cây (`ParentId`), ánh xạ sang danh mục sàn, đổi trạng thái, tìm kiếm | 12 |
| UC13 | Danh mục màu | Một phần (yếu) | `VariantTier`/`VariantOption` (chữ tự do theo từng sản phẩm) | `Color` + `SystemColor` (HEX, ô màu), popup "Thêm từ dữ liệu có sẵn", editor sản phẩm chọn từ danh mục. Dựng **một khuôn chung** cho UC13–16 | 12 |
| UC14 | Danh mục đơn vị tính | Chưa | — | `Unit` + `SystemUnit` (quy đổi), gắn vào sản phẩm (dùng khuôn chung) | 10 |
| UC15 | Danh mục kệ hàng | Chưa | `ShopWarehouse` (dùng làm chi nhánh) | `Shelf` (mã, tên, chi nhánh, vị trí), `SystemShelfTemplate` | 10 |
| UC16 | Danh mục size | Một phần (yếu) | như UC13 | `Size` + `SystemSize` theo nhóm (khuôn chung) | 6 |
| UC17 | Bài viết tin tức | Chưa | `CmsPage` (`Dom/SystemConfig/Content.cs`, chỉ của sàn), `Banner` (`Dom/Promo/Content.cs`) | Entity `Post` (sàn hoặc shop sở hữu; slug, ảnh, tóm tắt, tag, hẹn giờ, Nổi bật/Banner, SEO), `PostComment`, `PostView`; rich text; trang quản lý ở seller + admin | 32 |
| UC18 | Bài viết hàng hóa | Chưa | — | Mở rộng `Post` gắn sản phẩm, hiển thị ở trang sản phẩm/shop | 8 |
| UC19 | Bài viết chân trang | Chưa | `CmsPage` (Kind=Page, SortOrder) đã nuôi footer của sàn | Trang chân trang cấp shop có thứ tự (dùng chung `Post`) | 6 |
| UC20 | Phiếu thu | Chưa | `Dom/Finance/Ledger.cs` (sổ cái ký quỹ của sàn — khác nghiệp vụ), `Rep/FinanceDocuments.cs` (mẫu PDF có thể dựa vào) | `CashReceipt`: số tự sinh, duyệt, đính kèm, liên kết chứng từ gốc, in PDF mẫu TT133/200, thống kê; duyệt → ghi `DebtLedger` | 28 |
| UC21 | Phiếu chi | Chưa | như UC20 | `CashPayment` (dùng chung ~80% code UC20) | 12 |
| UC22 | Tổng hợp công nợ | Chưa | — | `DebtLedger`; nợ đầu kỳ/phát sinh/cuối kỳ, sổ chi tiết theo đối tác, top nợ/quá hạn, xuất Excel | 28 |
| UC23 | Nhập hàng | Chưa | `InventoryMovement` (`Dom/Catalog/Product.cs`, có `RefType/RefId`), điều chỉnh tồn thủ công `skus/{id}/stock-adjustments` | `StockReceipt` + dòng (NCC, chi nhánh, kệ, CK, VAT), duyệt → cộng tồn + công nợ NCC; **`StockBalance` theo kho/kệ/SKU** (đụng logic giữ hàng); in phiếu PDF; in tem barcode | 48 |
| UC24 | Xuất bán | Chưa | Đơn online (`Dom/Sales/Order.cs`), xuất Excel đơn (`Rep/ShippingDocuments.cs`) | `SalesInvoice` bán tại quầy/bán sỉ; đơn online tự sinh phiếu xuất khi shop xác nhận; duyệt → trừ tồn + công nợ KH; cấu hình cấm xuất âm; Excel/PDF/barcode | 44 |
| UC25 | Trả hàng | Một phần (chỉ online) | `Dom/Sales/ReturnRequest.cs`, `seller/ReturnsPage.tsx` (chấp nhận → nhập lại kho) | `ReturnReceipt` (KH trả / trả NCC, liên kết phiếu gốc, duyệt, in); trả hàng trên sàn sinh phiếu trả | 28 |
| UC26 | Báo cáo xuất nhập tồn | Chưa | `Rep/ReportDocuments.cs` (bảng báo cáo chung → Excel/PDF) | `StockLedger` có giá vốn (bình quân gia quyền), bảng tổng hợp chạy job đêm; 4 báo cáo: tổng hợp / theo NCC / theo loại hàng / theo hàng hóa | 36 |
| UC27 | Thống kê | Một phần | `seller/AnalyticsPage.tsx` (Recharts: doanh số, đơn, top SP), `DashboardPage.tsx` (việc cần làm), `App/Features/Reports/Dashboards.cs` | Doanh thu theo nhân viên (gắn nhân viên vào đơn/phiếu), lọc chi nhánh, thống kê đơn cảnh báo (quá hạn xác nhận/giao, khiếu nại, huỷ nhiều) | 24 |

### C. Sàn thương mại

| Mã UC | Tên | Đã có trong ShopHub? | File/màn hình liên quan | Việc cần làm | Ước lượng (giờ) |
|---|---|---|---|---|---|
| UC28 | Danh mục hàng hóa | Có | `Api/CatalogControllers.cs` (categories, top-categories), `web/SearchResults.tsx`, facet ở `Infra/Search/ProductSearchServices.cs` | Bổ sung facet "xuất xứ / Hàng Việt Nam" và "tỉnh của shop" nếu thiếu | 6 |
| UC29 | Tìm kiếm hàng hóa | Một phần | Meilisearch (`Infra/Search/MeiliClient.cs`) + dự phòng PostgreSQL unaccent/trigram, `search/suggest`, `search/hot-keywords`, `admin/HotKeywordsPage.tsx`, lịch sử ở trình duyệt | Đồng bộ lịch sử tìm kiếm lên server (cho app); **tìm theo ảnh** — xem mục 3 (7.3) | 4 |
| UC30 | Sản phẩm nổi bật | Một phần | `home/recommendations`, `home/mall` (tự động) | Danh sách nổi bật do QTHT/CRM chọn + màn hình quản lý + cache Redis | 10 |
| UC31 | Sản phẩm hàng hóa | Có | `web/ProductDetail.tsx` (biến thể đổi ảnh/giá/tồn, gallery, Mua ngay, chat kèm thẻ SP), reviews, wishlist | Hiển thị video, chính sách bảo hành, giá niêm yết/giá Chợ Tết | 4 |
| UC32 | Sản phẩm liên quan | Có | `products/{id}/related` | — | 1 |
| UC33 | Sản phẩm khác | Có | `products/{id}/shop-products` | — | 1 |
| UC34 | Trang shop | Một phần | `web/ShopPage.tsx` (theo dõi, số người theo dõi, đánh giá, danh mục shop, tỷ lệ phản hồi) | Khối "Shop liên kết" (phụ thuộc UC05) | 8 |
| UC35 | Voucher | Một phần | `GET api/vouchers`, `account/vouchers/{id}/claim`, `web/components/ShopVouchers.tsx` | Trang tổng hợp voucher có tìm kiếm + đếm ngược, "Mua ngay" tới sản phẩm áp dụng | 12 |
| UC36 | Tin tức | Chưa | chỉ `CmsPage` | Trang danh sách/chi tiết tin (tác giả, giờ đăng, lượt xem, bình luận), bình luận có lọc từ cấm, admin ẩn/xoá (dùng `Post` của UC17) | 16 |
| UC37 | Bài viết nổi bật | Chưa | — | Cờ nổi bật trên `Post` + khối trang chủ | 6 |
| UC38 | Bài viết banner | Có | `Banner` (StartAt/EndAt, link, vị trí), `home/banners` | Loại link tới bài viết / landing page | 2 |
| UC39 | Truy cập hệ thống (người mua) | Có (web) | `auth/login`, `auth/login-otp`, `web/Login.tsx` (tab OTP) | Đăng nhập bằng mã đoàn viên; sinh trắc học thuộc mobile (mục 3) | 6 |
| UC40 | Đăng ký tài khoản | Một phần | `auth/otp/send`, `auth/register`, `forgot-password`, `web/Register.tsx`, `ForgotPassword.tsx` | Chọn đơn vị công đoàn (cây tổ chức), luồng **kích hoạt** tài khoản đã import, trạng thái "Chưa xác minh đoàn viên" + xác minh, trang đồng ý xử lý DLCN | 24 |
| UC41 | Thông tin tài khoản | Có | `account/me`, `profile`, `password`, `account/avatar`, `web/account/ProfilePage.tsx` | Thêm trường đoàn viên (đơn vị CĐ, mã đoàn viên) | 3 |
| UC42 | Quản lý địa chỉ | Có | `api/account/addresses` (mặc định), `api/admin-divisions`, `AdminDivision` đã theo mô hình 2 cấp tỉnh–xã (cấp huyện đánh dấu bỏ từ 01/07/2025) | Rà dữ liệu hành chính mới nhất | 1 |
| UC43 | Kho voucher | Một phần | `web/account/CommercePages.tsx` (VouchersPage) | Thêm e-gift voucher Công đoàn (mục 7.1), thời gian còn lại, Mua ngay | 8 |
| UC44 | Đơn chờ xác nhận | Có | `api/orders`, `orders/{code}/cancel` (`Api/FulfilmentControllers.cs`), `OrderStateMachine.cs`, `web/account/CommercePages.tsx` | Đối chiếu tên trạng thái với spec, kiểm tra hoàn voucher khi huỷ | 1 |
| UC45 | Đơn chờ lấy hàng | Có | `cancel-request` (shop chấp thuận) | như UC44 | 1 |
| UC46 | Đơn đang giao | Có | hành trình vận chuyển, `received` | như UC44 | 1 |
| UC47 | Đơn đã giao | Có | `buy-again`, đánh giá, yêu cầu trả hàng (`Api/AftercareControllers.cs`) | như UC44 | 1 |
| UC48 | Đơn đã hủy | Có | `buy-again` | như UC44 | 1 |
| UC49 | Trả hàng | Có | `web/account/AftercarePages.tsx`, `ReturnRequest` | Liên kết sinh phiếu trả hàng (UC25) | 1 |
| UC50 | Sản phẩm yêu thích | Có | `account/wishlist*`, `web/Wishlist.tsx` | — | 1 |
| UC51 | Giỏ hàng | Có | `api/cart`, `web/CartPage.tsx` (nhóm theo shop) | Kiểm tra cảnh báo hết hàng/đổi giá | 2 |
| UC52 | Mua hàng (checkout) | Một phần | `checkout/quote`, `checkout` (idempotency, `CheckoutFeatures.cs`), tách đơn theo shop, `ShippingRate` theo vùng, cổng giả lập VNPay/MoMo/ZaloPay, COD | Thanh toán e-gift voucher + **OTP bắt buộc**; giới hạn mua/người; hiển thị thời gian dự kiến gửi hàng | 16 |
| UC53 | Mua hàng hộ, nhận hàng hộ | Chưa | — | `OrderProxyInfo`; vai trò UNION_OFFICER; tìm đoàn viên trong đơn vị mình quản lý; OTP gửi SĐT người được mua hộ; đặt hộ gộp (mỗi đoàn viên một đơn); log | 40 |
| UC54 | Giới thiệu | Có | `api/cms/{slug}`, `web/ContentPages.tsx` (`/trang/:slug`) | Nhập nội dung (tuyển dụng, chính sách bảo mật) | 2 |
| UC55 | Chăm sóc khách hàng | Một phần | `api/help`, `web/ContentPages.tsx` (`/tro-giup`) | Tìm kiếm FAQ, nút hotline, **chat với CSKH (operator)** — chat hiện chỉ người mua↔shop | 16 |
| UC56 | Liên hệ | Một phần | `site/info` (thông tin liên hệ từ tham số hệ thống) | Bộ đếm truy cập: Redis HyperLogLog + đang online + job flush DB | 10 |

### D. CRM

| Mã UC | Tên | Đã có trong ShopHub? | File/màn hình liên quan | Việc cần làm | Ước lượng (giờ) |
|---|---|---|---|---|---|
| UC57 | Truy cập hệ thống (CRM) | Một phần | Đăng nhập admin + RBAC (`admin/RolesPage.tsx`) | Vai trò CRM_MANAGER, menu CRM trong admin (gộp app admin, phân quyền theo route) | 4 |
| UC58 | Khuyến mãi (voucher) | Một phần | `Api/Admin/CommerceAdminControllers.cs` (`api/admin/vouchers`), `Dom/Promo/Voucher.cs`, `VoucherUsage`, `VoucherClaim`, `admin/VouchersPage.tsx`, voucher shop ở seller | Xem người đã dùng voucher, xoá, tìm kiếm; đối tượng theo đơn vị công đoàn/tỉnh/danh mục; khoá sửa giá trị khi đã có lượt dùng | 20 |
| UC59 | Chương trình Flash Sale | Một phần | admin `flash-slots`, seller `flash-sales`, `RedisFlashSaleCounter.cs` (Lua), `web/FlashSalePage.tsx` | Sao chép, xoá, tìm kiếm, đổi trạng thái; CRM tự chọn danh sách sản phẩm (hiện là shop đăng ký vào slot) | 12 |
| UC60 | Danh sách khách hàng | Một phần | `admin/users`, `UserDetailDrawer.tsx` | Hồ sơ 360°, lịch sử mua, voucher đã dùng, import Excel, lọc hạng/trạng thái/đơn vị CĐ/tỉnh/tổng chi tiêu | 28 |
| UC61 | Trạng thái khách hàng | Chưa | — | Entity `CustomerStatus` (có màu) + CRUD | 8 |
| UC62 | Hạng khách hàng | Một phần | Enum cứng `MemberTier` Silver/Gold/Diamond (`App/Features/Marketing/LoyaltyFeatures.cs`) | Entity `CustomerTier` cấu hình (điều kiện, quyền lợi, icon) + CRUD + job đêm xếp hạng | 16 |
| UC63 | Danh sách chiến dịch | Một phần | `Broadcast` (in-app/push, 4 phân khúc cố định), `api/admin/marketing/broadcasts` | Entity `Campaign` CRM: mục tiêu, thời gian, tập KH theo bộ lọc, kênh SMS/email, voucher + landing page gắn kèm, thống kê nhận/mở/click/đơn | 32 |
| UC64 | Landing page | Một phần | `Campaign.Blocks` JSON (Banner, Vouchers, Products…), `web/CampaignPage.tsx` (`/su-kien/:slug`) | Trình dựng khối trực quan (thêm flash sale, văn bản, ảnh, CTA), xem trước desktop/mobile, route `/lp/{slug}`, đếm lượt xem | 32 |

## 3. Phần ngoài bảng UC (nhóm E và yêu cầu chung)

| Hạng mục | Mục spec | Hiện trạng | Việc cần làm | Giờ |
|---|---|---|---|---|
| Khuôn CRUD dùng chung (bảng, bộ lọc trên URL, xoá/đổi trạng thái hàng loạt, drawer lịch sử AuditLog, import/in) | 4 | Mỗi trang tự làm | Bộ component AntD + endpoint chuẩn; làm trước UC10–UC25 | 24 |
| ATTT 1.1 xác thực/phân quyền | 6 | Có phần lớn (JWT + `perm`, `[RequirePermission]`, cách ly shop) | Ánh xạ vai trò mới, mã quyền mịn | 4 |
| ATTT 1.2 hash mật khẩu | 6 | BCrypt cost 12 (quyết định #22 của ShopHub) | PBKDF2-HMAC-SHA512 ≥ 210.000 vòng, rehash khi đăng nhập | 6 |
| ATTT 1.3a đổi mật khẩu lần đầu | 6 | Có (`MustChangePassword`, gate middleware) | Bật cờ cho tài khoản import/do admin tạo | 1 |
| ATTT 1.3b quy tắc mật khẩu | 6 | Cứng: ≥ 8, chữ + số | Cấu hình được + `PasswordHistory` (không trùng N lần gần nhất) | 8 |
| ATTT 1.3c–e hết hạn mật khẩu | 6 | Chưa | `PasswordChangedAt`, số ngày hiệu lực/nhắc trước, trạng thái `PasswordExpired` → chỉ cho đổi mật khẩu | 9 |
| ATTT 1.4 đăng nhập sai | 6 | Khoá sau N lần; rate limit IP + định danh | Cửa sổ N lần/M phút, "còn x lần", captcha Turnstile/reCAPTCHA cấu hình | 10 |
| ATTT 2.1 timeout phiên | 6 | Access 15', refresh 30 ngày | Idle timer 3 app + hộp cảnh báo, sliding expiration có trần | 6 |
| ATTT 2.2 whitelist IP quản trị | 6 | Chưa | Entity + màn hình IP/CIDR, middleware `/api/admin/*`, snippet Nginx | 8 |
| ATTT 3.1 nhật ký | 6 | Mạnh: `AuditLog` + interceptor che trường, `admin/AuditLogsPage.tsx`, xuất Excel | Log đăng nhập/đăng xuất, quyền chỉ xem cho TLD_ADMIN, giữ ≥ 12 tháng, log truy vấn dữ liệu của tài khoản kỹ thuật, Serilog → Loki | 12 |
| ATTT 4.1 kiểm tra đầu vào | 6 | Có (FluentValidation, HtmlSanitizer, EF) | Kiểm tra magic bytes file upload | 3 |
| ATTT 4.4 bí mật | 6 | Khoá nhà cung cấp lấy từ env; có `AesGcmDataEncryptor` | Màn hình cấu hình khoá SMS/SMTP… lưu mã hoá; gitleaks trong CI | 10 |
| HTTPS / security headers | 6 | Có (`deploy/nginx/security-headers.inc`, TLS 1.2/1.3) | Thêm allow/deny `/admin` | 1 |
| Dữ liệu cá nhân (NĐ 13/2023) | 6 | `ConsentedAt`, CCCD trong KYC mã hoá | Bảng `ConsentRecord`, mã hoá CCCD/ngày sinh đoàn viên, che SĐT/CCCD theo quyền, bước đồng ý khi kích hoạt | 10 |
| E-gift voucher Công đoàn | 7.1 | Chưa (tái dùng: `Voucher`, `Wallet`, sổ cái kép, `PricingEngine`) | `GiftVoucherBatch/GiftVoucher/GiftVoucherTransaction`, mã có checksum, số dư, OTP + `FOR UPDATE`, hoàn khi huỷ/trả, `ShopSettlement` đối soát, báo cáo TLĐ | 50 |
| OTP qua SMS | 7.2 | Một phần: `OtpService` (6 số, hash HMAC, TTL 300s, 5 lần sai, cooldown 60s, 5/giờ/SĐT), `SimulatedSmsSender`, `EsmsSmsSender` | Provider thứ 2, `SmsMessage` + webhook `/api/sms/callback/{provider}`, hạn mức theo IP/hệ thống/ngày cấu hình, captcha trước khi gửi, hàng đợi + đo độ trễ, màn hình Giám sát SMS (so với gói 600.000 tin), mục đích Gift/Activate | 32 |
| Tìm kiếm theo ảnh | 7.3 | Chưa | Service FastAPI + open_clip ViT-B/32 + FAISS, job Hangfire reindex, endpoint proxy .NET, UI tải ảnh | 40 |
| Chat | 7.4 | Có (SignalR hub, thẻ SP/đơn/voucher, đã đọc, hộp thư chung của shop, báo cáo) | Lọc từ cấm, kênh CSKH | 8 |
| Thông báo | 7.5 | Một phần (chuông, FCM, `MessageTemplate`, SMTP, SMS) | Token Expo push cho app | 6 |
| Import 300.000 tài khoản | 8 | Chưa (có `BackgroundTask`, `PerfSeeder` dùng binary COPY) | `UnionOrganization`, `MemberProfile`, `ImportJob/ImportJobError`, COPY → bảng tạm → merge theo lô 5.000, tiến độ realtime, file lỗi, SMS mời kích hoạt | 32 |
| Cây tổ chức công đoàn + hồ sơ đoàn viên | 3, 8 | Chưa | Entity, màn hình quản lý cây, import danh mục | 16 |
| Lệnh seed Bogus (`seed --members 300000 …`) | 8 | Có `PerfSeeder` (1 triệu SP) | Mở rộng cho đoàn viên/shop/sản phẩm Chợ Tết | 12 |
| Báo cáo TLĐ + xuất dữ liệu bàn giao | 11 | Một phần (`App/Features/Reports/AdminReports.cs`, `admin/ReportsPage.tsx`) | Báo cáo đoàn viên/e-gift/mua hộ/SMS theo tỉnh & đơn vị; xuất CSV từng bảng + mô tả cấu trúc + SQL dump | 24 |
| Mobile app Expo | 9 | Chưa | Toàn bộ phân hệ C + UC53, OTP + sinh trắc học, deep link, quét QR, chụp ảnh tìm kiếm, cache offline, EAS build | 350 |
| Hiệu năng / k6 | 2.5 | Một phần (`e2e/load/perf.js`, `flash-sale.js`, `docker-compose.perf.yml`, Lua Flash Sale, ảnh WebP 3 cỡ) | Kịch bản thêm giỏ/đặt hàng/gửi OTP, Lua cho voucher giới hạn, đo theo mục tiêu 500 RPS / 5.000 đồng thời | 24 |
| K8s/Helm, Prometheus/Grafana/Loki, OTel, backup/DR | 10 | Có compose + script backup/restore/deploy VM; chưa có K8s và giám sát | Helm chart (HPA, PDB, probe, profile Cao điểm/Thường), `/metrics`, dashboard Grafana, Loki, DR runbook | 60 |
| Đổi thương hiệu + nhãn mã UC ở môi trường Demo | 5 | — | Tên/logo/màu Chợ Tết Công đoàn, badge UCxx khi `Demo` | 12 |
| Ảnh minh hoạ tự động + tài liệu dự thầu | 13 | Có hạ tầng Playwright (35+ spec) và tài liệu HDSD cũ | `tools/screenshots` UC01–UC64 + `INDEX.md`, HDSD 3 phân hệ, KIEN_TRUC, ATTT_CAP_DO_2, API, VAN_HANH | 40 |
| **Cộng** | | | | **818** |

## 4. Khác biệt stack ShopHub so với spec mục 0 — đề xuất

| # | Điểm | ShopHub hiện tại | Spec | Đề xuất |
|---|---|---|---|---|
| 1 | Tên solution/project | `ShopHub.sln`, `ShopHub.*` | `ChoTet.*` | **Giữ `ShopHub.*`** trong code (đổi tên ~300 file, mất khả năng kéo bản sửa từ ShopHub về). Chỉ đổi thương hiệu ở giao diện, cấu hình, tài liệu. |
| 2 | Cấu trúc thư mục | `backend/ web/ seller/ admin/ e2e/ deploy/` | `/src/backend`, `/src/web/{marketplace,seller,admin,shared}`, `/mobile`, `/image-search` | **Giữ cấu trúc cũ**, thêm `mobile/`, `image-search/`, `shared/` (types sinh từ OpenAPI), `deploy/k8s/`, `tests/load/` (chuyển từ `e2e/load`). |
| 3 | Tìm kiếm | **Meilisearch** + dự phòng PostgreSQL unaccent/trigram | Chỉ PostgreSQL (`unaccent` + `pg_trgm`) | **Giữ Meilisearch** cho trải nghiệm (gõ sai, facet, tốc độ), đường dự phòng PostgreSQL đã có. Meilisearch không chạm FEP. Nếu HSMT cấm thành phần ngoài danh sách → tắt bằng cấu hình. `TODO-CONFIRM` |
| 4 | Extension PostgreSQL | `pg_trgm`, `unaccent`, `pgcrypto`, **`btree_gist`** (ràng buộc EXCLUDE chống trùng khung giờ khuyến mãi, migration `Marketing`) | Chỉ `pgcrypto, pg_trgm, unaccent, uuid-ossp, pg_stat_statements` | Thay EXCLUDE bằng kiểm tra trong transaction + advisory lock (hoặc xác nhận FEP có `btree_gist` — là contrib chuẩn). Collation `vi-VN-x-icu` cần FEP build có ICU. Viết `deploy/db/check-compat.sql`. `TODO-CONFIRM` |
| 5 | Hash mật khẩu | BCrypt cost 12 | PBKDF2-HMAC-SHA512 / Argon2id | **Chuyển** sang PBKDF2-SHA512 210k, rehash dần khi đăng nhập. |
| 6 | Background job | Hangfire chạy trong process API | Project `Worker` riêng | **Tách vai trò bằng cấu hình** (cùng image, `SH_ROLE=api|worker`) để scale API độc lập trên K8s. |
| 7 | Định tuyến API | `/api/...` | `/api/v1/...` | Thêm tiền tố `v1` qua convention, giữ `/api` làm alias trong giai đoạn chuyển. |
| 8 | Soft delete / concurrency | `DeletedAt` (thay `IsDeleted`), RowVersion (`xmin`) chỉ ở bảng cần | `IsDeleted` + `RowVersion` mọi bảng | **Giữ** `DeletedAt` (tương đương, giàu thông tin hơn); RowVersion thêm cho bảng mới có sửa đồng thời (phiếu, voucher, tồn kho). |
| 9 | Form frontend | AntD Form (seller/admin), CSS riêng (web), không có react-hook-form/zod | react-hook-form + zod, Tailwind cho marketplace | **Giữ** UI kit của ShopHub (spec cho phép); zod dùng cho schema dùng chung web + mobile. |
| 10 | Mail dev | Mailpit | MailHog | Giữ Mailpit (tương đương, còn bảo trì). |
| 11 | Giám sát | Serilog → file + PostgreSQL; health checks | Prometheus + Grafana + Loki + OTel | **Bổ sung** (mục 10 của spec). |
| 12 | Triển khai | Docker Compose + script deploy VM | Compose dev + K8s/Helm prod | **Bổ sung** Helm chart; giữ compose cho dev/demo. |
| 13 | Mobile, tìm ảnh | Chưa có | Expo RN, FastAPI | Làm mới (Phase 7, 8). |

## 5. Rủi ro chính

1. **Tồn kho đa kho/kệ (UC23–26)** đụng đến đặt hàng, Flash Sale, huỷ/trả — cần test song song thật để không bán vượt.
2. **Nghiệp vụ e-gift voucher chưa được chủ đầu tư xác nhận** (một lần hay nhiều lần, hoàn khi trả, đối soát) — xem `docs/QUESTIONS.md`.
3. **FEP**: chưa có môi trường để thử `btree_gist`, ICU collation, hiệu năng COPY.
4. **Mobile app** (~350 giờ) là hạng mục đơn lẻ lớn nhất; phát hành lên store cần tài khoản Apple/Google của đơn vị.
5. **Ảnh minh hoạ dự thầu** phụ thuộc toàn bộ UC xong; nên làm dần sau mỗi phase.
