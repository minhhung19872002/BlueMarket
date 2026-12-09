# PROMPT CHO CLAUDE CODE — Hệ thống "Chợ Tết Công đoàn 2027" trực tuyến

> Dán toàn bộ file này vào Claude Code (hoặc lưu thành `docs/SPEC.md` trong repo rồi bảo Claude Code: "Đọc docs/SPEC.md và làm theo từ Phase 0").

---

## 0. VAI TRÒ & BỐI CẢNH

Bạn là senior full-stack engineer / solution architect. Nhiệm vụ: xây dựng hệ thống **sàn thương mại điện tử đa cửa hàng (multi-vendor marketplace)** phục vụ Chương trình **"Chợ Tết Công đoàn năm 2027" trực tuyến và Phiếu quà tặng (e-gift voucher)** của **Tổng Liên đoàn Lao động Việt Nam (TLĐ)**, theo Chương V – Yêu cầu kỹ thuật của HSMT gói thầu "Dịch vụ thuê và vận hành website".

**Không viết từ đầu.** Hệ thống phải được phát triển **dựa trên source code ShopHub** (sàn TMĐT kiểu Shopee của Bluestar, đang chạy tại https://shophub.bluestar.com.vn). Đường dẫn source: `D:\Source\Marketplace` (fork: `D:\Source\BlueMarket`, nhánh `chotet-congdoan-2027`). Tái sử dụng tối đa những gì ShopHub đã có, chỉ bổ sung/sửa phần còn thiếu.

### Stack bắt buộc
| Lớp | Công nghệ |
|---|---|
| Backend | .NET 8 (ASP.NET Core Web API), C#, EF Core 8 + Npgsql |
| Database | PostgreSQL 16 — **code phải tương thích Fujitsu Enterprise PostgreSQL** (xem mục 2.4) |
| Frontend web | React 18 + TypeScript + Vite — **giữ React** dù HSMT 3.2.2 ghi "Angular, C#, Python" (quyết định 09/12/2026, Q36): hồ sơ giải trình là giải pháp tương đương (SPA TypeScript); C#, Python đúng yêu cầu |
| Mobile app (iOS/Android) | React Native (Expo) + TypeScript — dùng chung API, chung type definitions |
| Dịch vụ phụ | Python 3.12 + FastAPI (tìm kiếm theo ảnh) |
| Cache / queue | Redis 7 |
| Lưu trữ file | MinIO (S3-compatible) |
| Background job | Hangfire (PostgreSQL storage) |
| Realtime | SignalR (chat với shop, thông báo đơn hàng) |
| Reverse proxy | Nginx |
| Đóng gói | Docker, docker-compose (dev), Kubernetes manifests/Helm (prod) |
| Giám sát | Prometheus + Grafana + Loki, OpenTelemetry |

Ngôn ngữ giao diện: **tiếng Việt** (vi-VN) là mặc định, chuẩn bị sẵn i18n. Tiền tệ VND, múi giờ Asia/Ho_Chi_Minh, định dạng ngày dd/MM/yyyy.

---

## 1. PHASE 0 — KHẢO SÁT SHOPHUB (BẮT BUỘC LÀM TRƯỚC)

Trước khi viết bất kỳ dòng code nào:

1. Đọc toàn bộ cấu trúc source ShopHub: solution/project, entity, migration, controller, service, các trang React, cơ chế auth, cách lưu ảnh, cách deploy.
2. Tạo file `docs/GAP_ANALYSIS.md` gồm bảng cho **từng use-case UC01–UC64** ở mục 5:
   `| Mã UC | Tên | Đã có trong ShopHub? (Có / Một phần / Chưa) | File/màn hình liên quan | Việc cần làm | Ước lượng (giờ) |`
3. Liệt kê các điểm stack ShopHub khác với stack ở mục 0 (ví dụ khác version .NET, khác ORM, khác UI lib) và đề xuất có nên chuyển hay giữ.
4. Tạo `docs/PLAN.md`: kế hoạch theo phase (mục 12), thứ tự làm, rủi ro.
5. **Dừng lại, tóm tắt GAP_ANALYSIS cho tôi và chờ tôi xác nhận** rồi mới code.

Nguyên tắc tái sử dụng:
- Giữ nguyên các module đã chạy tốt (catalog, giỏ hàng, đơn hàng, shop page…), chỉ refactor khi cản trở yêu cầu mới.
- Mọi thay đổi DB đi qua EF Core migration, không sửa tay.
- Không phá dữ liệu demo hiện có của ShopHub; repo mới là fork/nhánh riêng: `chotet-congdoan-2027`.

---

## 2. KIẾN TRÚC TỔNG THỂ

### 2.1 Cấu trúc solution (gợi ý — điều chỉnh theo ShopHub)
```
/src
  /backend
    ChoTet.sln
    ChoTet.Api            # REST API cho web/mobile/sàn
    ChoTet.Admin.Api      # (có thể gộp) API quản trị, tách route /api/admin
    ChoTet.Application    # use-case, DTO, validator (FluentValidation), MediatR
    ChoTet.Domain         # entity, enum, domain rule
    ChoTet.Infrastructure # EF Core, Redis, MinIO, SMS, Hangfire, email
    ChoTet.Worker         # Hangfire server, import job, report job
    ChoTet.Tests          # xUnit + Testcontainers (PostgreSQL, Redis)
  /web
    /marketplace          # React – sàn TMĐT cho đoàn viên (người mua)
    /seller               # React – trang quản lý cửa hàng (người bán)
    /admin                # React – quản trị hệ thống + CRM (TLĐ)
    /shared               # UI kit, API client (generate từ OpenAPI), types
  /mobile                 # Expo React Native – app người mua
  /image-search           # Python FastAPI – tìm kiếm theo ảnh
/deploy
  docker-compose.yml
  docker-compose.prod.yml
  /nginx
  /k8s  (hoặc /helm)
/docs
```
Có thể gộp `seller` và `admin` vào một app React với phân quyền theo route nếu ShopHub đang làm vậy.

### 2.2 Phân hệ (khớp nhóm A–D của HSMT)
- **A. Quản trị hệ thống (QTHT)** — dành cho TLĐ / đơn vị vận hành.
- **B. Quản lý cửa hàng** — dành cho nhà bán hàng (doanh nghiệp tham gia chương trình) và nhân viên của họ.
- **C. Sàn thương mại** — website + app di động cho đoàn viên, người lao động, cán bộ công đoàn.
- **D. CRM** — khuyến mãi, flash sale, khách hàng, chiến dịch, landing page.
- **E. Bổ sung theo HSMT** (không nằm trong bảng use-case nhưng có ở các mục khác): e-gift voucher Công đoàn, OTP qua SMS, import 300.000 tài khoản, ATTT cấp độ 2, nhật ký hệ thống, xuất dữ liệu bàn giao.

### 2.3 Tác nhân & vai trò (RBAC)
| Mã vai trò | Mô tả | Phân hệ |
|---|---|---|
| `SUPER_ADMIN` | Quản trị viên cao nhất của đơn vị vận hành | A, D, E |
| `TLD_ADMIN` | Cán bộ TLĐ – chủ trì thuê, xem toàn bộ dữ liệu, báo cáo, log | A, D, E (chỉ xem log) |
| `TLD_OPERATOR` | Cán bộ vận hành/CSKH (33 người hỗ trợ cao điểm) | Tra cứu đơn, tài khoản, hỗ trợ |
| `SHOP_OWNER` | Chủ cửa hàng (nhà bán hàng) | B |
| `SHOP_STAFF` | Nhân viên cửa hàng, quyền chi tiết do chủ shop gán | B |
| `MEMBER` | Đoàn viên / người lao động (người mua) | C |
| `UNION_OFFICER` | Cán bộ công đoàn cơ sở – hướng dẫn, **mua hộ / nhận hộ** cho đoàn viên | C (+ chức năng mua hộ) |
| `CRM_MANAGER` | Cán bộ marketing/CRM | D |

Phân quyền dạng **Permission-based**: mỗi chức năng (VD `product.create`, `order.approve`) là 1 permission; nhóm quyền = tập permission; người dùng thuộc nhiều nhóm quyền và có thể được gán permission lẻ (đáp ứng UC02 "Phân quyền cho nhóm quyền" và "Phân quyền cho người dùng"). Dữ liệu cửa hàng cách ly theo `ShopId` (global query filter EF Core).

### 2.4 Tương thích Fujitsu Enterprise PostgreSQL (FEP)
Production sẽ chạy FEP; dev dùng PostgreSQL 16 thường. Quy tắc:
- Chỉ dùng tính năng PostgreSQL chuẩn; extension chỉ được dùng: `pgcrypto`, `pg_trgm`, `unaccent`, `uuid-ossp`/`gen_random_uuid()`, `pg_stat_statements`. **Không dùng pgvector, TimescaleDB, PostGIS.**
- Không phụ thuộc tính năng riêng của nhà cung cấp cloud.
- Connection string, schema name cấu hình qua biến môi trường.
- Có script `deploy/db/check-compat.sql` liệt kê extension đang dùng.

### 2.5 Hiệu năng & tải
- Mục tiêu: **300.000 người mua trong tháng cao điểm**; ước tính đỉnh 5.000 người dùng đồng thời, 500 request/giây vào API đọc, 50–200 OTP/giây.
- API stateless (JWT), scale ngang trên Kubernetes (HPA theo CPU/RPS).
- Cache Redis cho: danh mục, trang chủ, sản phẩm nổi bật, chi tiết sản phẩm (TTL 60s + invalidate khi sửa), cấu hình hệ thống.
- Tồn kho flash sale/voucher giới hạn: trừ nguyên tử bằng Redis Lua script + ghi DB qua job, chống bán vượt (oversell).
- Phân trang mọi danh sách (server-side), cho chọn số bản ghi/trang (10/20/50/100).
- Ảnh: resize nhiều kích thước khi upload (thumb 200px, medium 600px, large 1200px, WebP), phục vụ qua Nginx/CDN.
- Viết kịch bản tải bằng **k6** (`/tests/load`) cho: trang chủ, tìm kiếm, chi tiết sản phẩm, thêm giỏ, đặt hàng, gửi OTP.
- Giao diện nhẹ cho người dùng vùng sâu vùng xa: trang chủ < 1MB lần tải đầu, lazy-load ảnh, hoạt động trên 3G.

---

## 3. MÔ HÌNH DỮ LIỆU CHÍNH (tối thiểu — mở rộng từ entity ShopHub)

Mọi bảng có: `Id (uuid)`, `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy`, `IsDeleted` (soft delete), `RowVersion` (concurrency).

**Hệ thống & bảo mật:** `User`, `Role` (nhóm quyền), `Permission`, `RolePermission`, `UserRole`, `UserPermission`, `PasswordHistory`, `LoginAttempt`, `RefreshToken`, `SecurityPolicy` (chính sách mật khẩu, khóa, timeout, IP), `AdminIpWhitelist`, `AuditLog`, `SystemConfig`, `SecretConfig` (mã hóa).

**Đoàn viên:** `MemberProfile` (họ tên, SĐT, email, CCCD *mã hóa*, ngày sinh, giới tính, đơn vị công đoàn cơ sở, tỉnh/thành, dân tộc, đủ điều kiện tham gia Y/N), `UnionOrganization` (cây tổ chức công đoàn: TLĐ → LĐLĐ tỉnh/ngành → CĐ cơ sở), `Address` (theo danh mục hành chính 2 cấp mới tỉnh/xã sau sáp nhập 2025 — có bảng `AdministrativeUnit`).

**Cửa hàng:** `Shop` (tên, mã số thuế, địa chỉ, logo, ảnh bìa, ảnh đầu trang, ảnh chân trang, giới thiệu, trạng thái, hồ sơ pháp lý), `ShopBranch` (chi nhánh), `ShopStaff`, `ShopLegalDocument` (GPKD, giấy chứng nhận ATTP, ...), `LinkedShop` (shop liên kết), `ShopFollower`, `ShopRating`.

**Danh mục hàng:** `ProductCategory` (loại hàng, cây nhiều cấp, trạng thái), `Product`, `ProductVariant` (SKU theo màu/size), `ProductImage`, `Color`, `Size`, `Unit` (đơn vị tính), `Shelf` (kệ hàng), `Barcode`, `ProductQrCode`, `ProductReview`, `Wishlist`.

**Danh mục chung hệ thống** (để chức năng "Thêm mới từ dữ liệu có sẵn của hệ thống"): `SystemColor`, `SystemSize`, `SystemUnit`, `SystemShelfTemplate`.

**Đối tác:** `Partner` (khách hàng/nhà cung cấp của shop, loại = KH / NCC / cả hai), `PartnerAddress`.

**Kho:** `StockReceipt` (phiếu nhập) + `StockReceiptLine`, `SalesInvoice` (phiếu xuất bán) + lines, `ReturnReceipt` (phiếu trả hàng) + lines, `StockLedger` (sổ kho: mọi biến động), `StockBalance` (tồn theo kho/chi nhánh/kệ/SKU).

**Tài chính:** `CashReceipt` (phiếu thu), `CashPayment` (phiếu chi), `DebtLedger` (công nợ theo đối tác).

**Bản tin:** `Post` (loại: tin tức / bài viết hàng hóa / chân trang / nổi bật / banner), `PostComment`, `PostView`.

**Sàn:** `Cart`, `CartItem`, `Order` (theo shop), `OrderItem`, `OrderStatusHistory`, `OrderProxyInfo` (mua hộ/nhận hộ), `Shipment`, `ChatConversation`, `ChatMessage`, `Notification`, `VisitCounter`.

**Khuyến mãi / CRM:** `Voucher` (mã giảm giá của shop hoặc của sàn), `VoucherUsage`, `MemberVoucherWallet` (kho voucher), `FlashSale`, `FlashSaleItem`, `CustomerStatus`, `CustomerTier` (hạng), `Campaign`, `LandingPage`, `CustomerProfile` (khách hàng trong CRM, liên kết MemberProfile).

**E-gift voucher Công đoàn:** `GiftVoucherBatch` (đợt phát hành), `GiftVoucher` (mã, mệnh giá, chủ sở hữu, hạn dùng, trạng thái, số dư nếu cho dùng nhiều lần), `GiftVoucherTransaction`, `ShopSettlement` (đối soát với shop).

**OTP / SMS:** `OtpRequest` (mục đích, SĐT, hash OTP, hết hạn, số lần thử, IP), `SmsMessage` (provider, request_id, client_id, nội dung đã che OTP, trạng thái, delivery report, độ trễ ms), `SmsQuota`.

**Import:** `ImportJob`, `ImportJobError`.

---

## 4. YÊU CẦU CHUNG CHO MỌI MÀN HÌNH DANH SÁCH / CRUD

Áp dụng cho tất cả use-case có "Xem danh sách / Thêm / Xem chi tiết / Sửa / Xóa / Tìm kiếm":
- **Danh sách:** bảng có phân trang server-side, chọn số bản ghi/trang, sắp xếp theo cột, cột thao tác (xem/sửa/xóa), chọn nhiều để xóa/đổi trạng thái hàng loạt, nút Xuất Excel nếu là dữ liệu nghiệp vụ.
- **Tìm kiếm:** ô tìm nhanh (không dấu, dùng `unaccent` + `pg_trgm`) + bộ lọc nâng cao (trạng thái, khoảng ngày, danh mục...). Giữ bộ lọc trên URL query string.
- **Thêm/Sửa:** form có validate cả client (zod/react-hook-form) và server (FluentValidation), báo lỗi tiếng Việt rõ ràng, chống double-submit.
- **Xem chi tiết:** trang/drawer chi tiết, hiển thị lịch sử thay đổi (từ AuditLog).
- **Xóa:** hỏi xác nhận; soft delete; không cho xóa nếu đã phát sinh nghiệp vụ (báo lý do).
- **Chỉnh sửa trạng thái:** toggle Hoạt động/Ngừng hoạt động, ghi log.
- **Import Excel:** tải file mẫu, upload, xem trước, báo lỗi theo dòng, chạy nền nếu > 1.000 dòng, tải file lỗi.
- **In:** tạo PDF (QuestPDF) theo mẫu, có logo shop.
- Mọi API trả lỗi theo chuẩn `ProblemDetails`, có `traceId`.

---

## 5. ĐẶC TẢ CHỨC NĂNG CHI TIẾT (UC01–UC64, giữ đúng số thứ tự HSMT)

> Giữ nguyên mã UC (HSMT không có UC12 – bỏ qua). Mã UC **không hiển thị trên màn hình** (nhãn góc màn hình đã bỏ ngày 09/12/2026 vì vướng giao diện; HSMT không yêu cầu). Mã UC chỉ nằm trong tên tệp ảnh minh họa và `screenshots/INDEX.md` để đối chiếu Chương V (HSMT Mục 3, tiêu chí 2.2).

### A. QUẢN TRỊ HỆ THỐNG (tác nhân: QTHT)

**UC01 – Truy cập hệ thống (QTHT)**
- Đăng nhập bằng tên đăng nhập/email + mật khẩu (+ captcha sau 3 lần sai). Tùy chọn bật 2FA (OTP SMS hoặc TOTP) cho tài khoản quản trị.
- Áp dụng chính sách: khóa khi sai quá N lần, giới hạn IP quản trị, bắt đổi mật khẩu lần đầu/khi hết hạn (mục 6).
- Đăng xuất: thu hồi refresh token, xóa phiên, ghi log.

**UC02 – Nhóm quyền hệ thống**
- Xem danh sách, Thêm mới, Xem chi tiết, Sửa, Xóa, Tìm kiếm nhóm quyền (tên, mã, mô tả, trạng thái).
- **Phân quyền cho nhóm quyền:** màn hình ma trận cây chức năng × hành động (Xem/Thêm/Sửa/Xóa/Duyệt/In/Xuất) với checkbox, chọn tất cả theo phân hệ.
- **Phân quyền cho người dùng:** chọn người dùng → gán nhiều nhóm quyền + permission bổ sung/loại trừ riêng.
- Không cho xóa nhóm quyền hệ thống mặc định.

**UC03 – Quản lý nhân viên (của đơn vị vận hành / TLĐ)**
- CRUD + Tìm kiếm (họ tên, email, SĐT, phòng ban, chức vụ, trạng thái).
- **Sửa:** họ tên, SĐT, email, tên đăng nhập, phòng ban, chức vụ (không trùng với tài khoản khác).
- **Xoá:** xoá mềm — tài khoản không đăng nhập được, mất vai trò, phiên bị cắt; **giữ họ tên** để nhật ký thao tác còn đọc được. Không cho: tự xoá mình, xoá khi còn đơn / số dư / đang là chủ shop, xoá quản trị toàn quyền cuối cùng; tài khoản toàn quyền chỉ người toàn quyền sửa / xoá (Q37).
- Phân quyền (gán nhóm quyền).
- Chỉnh sửa trạng thái (Hoạt động / Khóa).
- **Lấy lại mật khẩu:** quản trị bấm "Đặt lại mật khẩu" → sinh mật khẩu tạm gửi email/SMS, cờ bắt đổi khi đăng nhập lần đầu.

**UC04 – Quản lý cửa hàng**
- CRUD + Tìm kiếm cửa hàng (tên, MST, chủ shop, tỉnh, ngành hàng, trạng thái duyệt).
- **Sửa:** tên cửa hàng, mô tả, tên pháp lý, MST (tên / MST không trùng; đổi tên thì cập nhật chỉ mục tìm kiếm).
- **Xoá:** xoá mềm, **chỉ khi cửa hàng chưa có đơn hàng và chưa có phiếu kho / thu chi**; cửa hàng đã giao dịch dùng "Khoá shop". Xoá kèm sản phẩm, chỗ nhân viên shop, thành viên nhóm shop liên kết; tài khoản chủ shop giữ nguyên (Q37).
- Chọn số bản ghi hiển thị/trang.
- **Duyệt cửa hàng** đăng ký mới (Chờ duyệt → Đã duyệt / Từ chối kèm lý do), xem hồ sơ pháp lý.
- **Thêm shop chi nhánh** của cửa hàng (tên, địa chỉ, SĐT, người quản lý).
- **Xem danh sách nhân viên của cửa hàng.**
- Tạo cửa hàng thì tự tạo tài khoản `SHOP_OWNER` và gửi thông tin đăng nhập.

**UC05 – Quản lý shop liên kết**
- Xem danh sách, Tìm kiếm.
- **Cài đặt shop liên kết:** liên kết 2+ shop (VD cùng tập đoàn) để hiển thị "Shop liên kết" trên trang shop, cho phép dùng chung voucher; cấu hình thứ tự, bật/tắt.

### B. QUẢN LÝ CỬA HÀNG (tác nhân: ND = chủ shop / nhân viên shop)

**I. Quản lý tài khoản**

**UC06 – Truy cập hệ thống:** đăng nhập/đăng xuất trang người bán (chính sách bảo mật như UC01).

**UC07 – Đăng ký tài khoản**
- Đăng ký cửa hàng: thông tin doanh nghiệp, MST (kiểm tra trùng), người đại diện, SĐT (xác thực OTP), email, upload hồ sơ pháp lý → trạng thái Chờ duyệt.
- Quên mật khẩu: nhập email/SĐT → OTP → đặt mật khẩu mới.

**UC08 – Thông tin tài khoản**
- Xem; Sửa thông tin tài khoản; **Sửa thông tin giới thiệu** (rich text editor); **Chọn ảnh đại diện, ảnh đầu trang, ảnh chân trang** (crop, kiểm tra kích thước/định dạng); **Cập nhật thông tin hồ sơ pháp lý** (upload lại → chờ duyệt lại); Đổi mật khẩu.

**II. Danh mục**

**UC09 – Danh mục hàng hóa**
- Xem danh sách, Thêm mới, **Import** (Excel, kèm ảnh qua URL hoặc zip), Xem chi tiết, Sửa, Xóa, Tìm kiếm.
- Trường: mã hàng, tên, loại hàng, thương hiệu, xuất xứ (ưu tiên hàng Việt Nam – có cờ "Hàng Việt Nam"), mô tả (rich text), ảnh (tối đa 9) + video, đơn vị tính, giá niêm yết, giá ưu đãi Chợ Tết, biến thể màu/size (sinh SKU tự động), barcode, kệ hàng, trọng lượng/kích thước (tính phí vận chuyển), tồn kho tối thiểu, bảo hành, trạng thái (Nháp / Chờ duyệt / Đang bán / Ngừng bán).
- **Tải QR code hàng hóa** (PNG/PDF, có thể in hàng loạt, QR trỏ tới link sản phẩm trên sàn).
- Tùy chọn cấu hình: sản phẩm mới phải được QTHT duyệt trước khi hiển thị trên sàn.

**UC10 – Danh mục khách hàng / nhà cung cấp**
- Xem danh sách, Thêm mới, Import, Xem chi tiết, Sửa, Tìm kiếm.
- Trường: mã, tên, loại (KH/NCC/cả hai), MST, SĐT, email, người liên hệ, nhóm, hạn mức công nợ.
- **Thêm địa chỉ khách hàng** (nhiều địa chỉ).

**UC11 – Danh mục loại hàng:** Xem danh sách, Thêm mới, Xem chi tiết, **Chỉnh sửa trạng thái**, Tìm kiếm. Cây nhiều cấp, ánh xạ tới danh mục chung của sàn (để hiển thị trên trang chủ).

**UC13 – Danh mục màu / UC14 – Đơn vị tính / UC15 – Kệ hàng / UC16 – Size** (cùng khuôn mẫu)
- Xem danh sách, **Thêm mới thủ công**, **Thêm mới từ dữ liệu có sẵn của hệ thống** (mở popup danh mục chung → tick chọn nhiều → thêm vào danh mục shop, bỏ qua mục đã có), Xem chi tiết, Sửa, Xóa, Tìm kiếm.
- Màu: tên + mã HEX + ô màu xem trước. Size: tên + nhóm (quần áo/giày/...). Kệ: mã kệ, tên, chi nhánh, vị trí. Đơn vị tính: tên + quy đổi (VD 1 thùng = 24 lon).

**III. Quản lý bản tin**

**UC17 – Bài viết tin tức / UC18 – Bài viết hàng hóa / UC19 – Bài viết chân trang**
- Xem danh sách, Thêm mới, Sửa, Xóa, Tìm kiếm.
- Trường: tiêu đề, slug, ảnh đại diện, tóm tắt, nội dung (rich text có chèn ảnh), tác giả, danh mục, thẻ, sản phẩm gắn kèm (bài viết hàng hóa), trạng thái (Nháp/Xuất bản/Hẹn giờ), cờ Nổi bật/Banner, SEO meta.
- Bài viết chân trang: các trang chính sách hiển thị ở footer (Giới thiệu, Chính sách đổi trả...), có thứ tự.
- Phân biệt bài của shop và bài của sàn (QTHT/TLĐ đăng).

**IV. Quản lý tài chính**

**UC20 – Phiếu thu / UC21 – Phiếu chi**
- Xem danh sách, Thêm mới, **Duyệt phiếu**, Sửa, Xóa, Tìm kiếm, Chọn số bản ghi/trang (phiếu thu), **In** (PDF mẫu phiếu thu/chi theo TT 133/200), **Thống kê** (tổng thu/chi theo ngày/tháng, theo hình thức).
- Trường: số phiếu tự sinh, ngày, đối tác, lý do, số tiền, hình thức (tiền mặt/chuyển khoản), chứng từ gốc (liên kết đơn hàng/phiếu nhập), đính kèm, người lập, người duyệt.
- Chỉ phiếu **Chờ duyệt** mới được sửa/xóa; đã duyệt thì ghi `DebtLedger`.

**UC22 – Tổng hợp công nợ**
- Xem danh sách công nợ theo đối tác (nợ đầu kỳ, phát sinh tăng, phát sinh giảm, cuối kỳ), **Xem chi tiết công nợ theo khách hàng** (sổ chi tiết từng chứng từ), Tìm kiếm, Chọn số bản ghi/trang, Thống kê (top nợ, nợ quá hạn). Xuất Excel.

**V. Xuất nhập hàng** (HSMT đánh số "IV" lần 2)

**UC23 – Nhập hàng**
- Xem danh sách, Thêm mới (chọn NCC, chi nhánh, kệ, dòng hàng: SKU, SL, đơn giá, chiết khấu, VAT), **Duyệt đơn** (khi duyệt mới cộng tồn kho + ghi công nợ NCC), Sửa, Xóa, Tìm kiếm, **In phiếu nhập**, **In barcode** (chọn khổ tem, số lượng tem = số lượng nhập).

**UC24 – Xuất bán**
- Xem danh sách, Thêm mới (bán tại cửa hàng/bán sỉ; đơn online từ sàn tự sinh phiếu xuất khi shop xác nhận), **Duyệt đơn** (trừ tồn kho, ghi công nợ KH), Sửa, Xóa, Tìm kiếm, **Kết xuất Excel**, **In phiếu xuất**, **In barcode**.
- Không cho xuất âm kho (cấu hình được).

**UC25 – Trả hàng**
- Xem danh sách, Thêm mới (trả hàng từ khách → nhập lại kho, hoặc trả NCC → xuất kho; liên kết phiếu gốc), Duyệt đơn, Sửa, Xóa, Tìm kiếm, In phiếu nhập (trả), In barcode.
- Đơn trả hàng trên sàn (UC49) khi shop chấp nhận sẽ sinh phiếu trả hàng.

**VI. Báo cáo và thống kê**

**UC26 – Báo cáo xuất nhập tồn**
- Chọn thời gian báo cáo (hôm nay, tuần, tháng, quý, tùy chọn từ–đến).
- Báo cáo tổng hợp XNT; XNT theo nhà cung cấp; XNT theo loại hàng; XNT theo hàng hóa (tồn đầu, nhập, xuất, tồn cuối – số lượng và giá trị).
- Xem trên màn hình + xuất Excel/PDF. Truy vấn dựa trên `StockLedger`, có materialized view/bảng tổng hợp chạy job đêm để nhanh.

**UC27 – Thống kê**
- Thống kê **doanh số** theo biểu đồ (số đơn, số lượng bán), **doanh thu** theo biểu đồ (theo ngày/tuần/tháng), **doanh thu nhân viên** theo biểu đồ, **thống kê đơn hàng cảnh báo** (quá hạn xác nhận, quá hạn giao, bị khiếu nại, hủy nhiều), **bảng doanh thu của nhân viên**.
- Dùng Recharts; có bộ lọc chi nhánh, thời gian; dashboard tổng quan ở trang chủ người bán.

### C. SÀN THƯƠNG MẠI (tác nhân: ND = đoàn viên/người mua; web + app di động)

**I. Trang chủ**

**UC28 – Danh mục hàng hóa:** Xem danh sách danh mục (icon + tên, dạng lưới), Xem sản phẩm theo danh mục (lọc theo giá, thương hiệu, xuất xứ, đánh giá, tỉnh của shop).

**UC29 – Tìm kiếm hàng hóa**
- Nhập tìm kiếm: gợi ý tự động (autocomplete), tìm không dấu, sửa lỗi gõ (trigram), lịch sử tìm kiếm, từ khóa hot.
- **Tìm kiếm theo ảnh:** người dùng chụp/tải ảnh → gửi tới service Python → trả về danh sách sản phẩm tương tự (mục 7.3).
- Sắp xếp: mới nhất, bán chạy, giá thấp→cao, giá cao→thấp.

**UC30 – Sản phẩm nổi bật:** Xem danh sách (QTHT/CRM chọn, hoặc tự động theo bán chạy), Xem chi tiết.

**UC31 – Sản phẩm hàng hóa**
- Xem danh sách sản phẩm; **Thêm vào yêu thích**; Xem chi tiết (gallery ảnh/video, giá niêm yết gạch ngang + giá ưu đãi, % giảm, đã bán, tồn kho, mô tả, thông số, chính sách bảo hành); **Xem đánh giá** (sao, lọc theo sao, có ảnh); **Chọn thuộc tính** (màu/size → cập nhật giá, tồn, ảnh); **Thêm vào giỏ hàng**; **Mua ngay**; **Xem shop bán sản phẩm**; **Nhắn tin với shop** (mở chat kèm thẻ sản phẩm).

**UC32 – Sản phẩm liên quan / UC33 – Sản phẩm khác:** Xem danh sách + chi tiết. Liên quan = cùng danh mục/thẻ; Sản phẩm khác = cùng shop.

**UC34 – Trang shop:** Xem thông tin (ảnh đầu trang, avatar, giới thiệu, ngày tham gia, tỷ lệ phản hồi), Xem danh sách sản phẩm (có danh mục riêng của shop), Xem chi tiết sản phẩm, **Theo dõi** / bỏ theo dõi, Nhắn tin với shop, Xem số người theo dõi, Xem số sản phẩm, Xem đánh giá shop, shop liên kết.

**UC35 – Voucher:** Xem danh sách voucher (của sàn, của shop), Tìm kiếm, Xem thời hạn voucher (đếm ngược), **Lấy mã** (lưu vào kho voucher, giới hạn lượt), Mua ngay (đi tới sản phẩm áp dụng).

**UC36 – Tin tức:** Xem danh sách, Xem chi tiết, Xem tên tác giả, Xem thời gian đăng, Xem số lượt xem, Xem số lượt bình luận, Xem bình luận, **Bình luận** (phải đăng nhập; lọc từ ngữ cấm; QTHT ẩn/xóa được).

**UC37 – Bài viết nổi bật / UC38 – Bài viết banner:** Xem danh sách/bài viết, Xem chi tiết. Banner dạng slider trên trang chủ, có link tới bài viết/sản phẩm/landing page, hẹn giờ hiển thị.

**II. Tài khoản**

**UC39 – Truy cập hệ thống:** Đăng nhập (SĐT/email/mã đoàn viên + mật khẩu, hoặc **đăng nhập bằng OTP SMS**), Đăng xuất. App di động hỗ trợ đăng nhập sinh trắc học (FaceID/vân tay) sau lần đăng nhập đầu.

**UC40 – Đăng ký tài khoản**
- Đăng ký: họ tên, SĐT (OTP), email, mật khẩu, đơn vị công đoàn cơ sở (chọn theo cây tổ chức), tỉnh/xã. Nếu SĐT trùng tài khoản đã import sẵn (mục 8) → chuyển sang luồng **kích hoạt tài khoản** (OTP + đặt mật khẩu) thay vì tạo mới.
- Tài khoản tự đăng ký có trạng thái "Chưa xác minh đoàn viên" cho tới khi CĐ cơ sở/QTHT xác minh (cấu hình được).
- Quên mật khẩu bằng OTP SMS.

**UC41 – Thông tin tài khoản:** Xem, Sửa, Chọn ảnh đại diện, Đổi mật khẩu.

**UC42 – Quản lý địa chỉ:** Xem, Thêm mới, Sửa, Xóa, **Cài đặt địa chỉ mặc định**. Địa chỉ theo danh mục hành chính 2 cấp (tỉnh – xã/phường) + địa chỉ chi tiết.

**UC43 – Kho voucher:** Xem thông tin voucher đã lưu (gồm cả **e-gift voucher Công đoàn** – mục 7.1), Xem thời gian còn lại, Mua ngay với voucher.

**UC44 – UC49 – Quản lý đơn hàng theo trạng thái** (dạng tab như Shopee)
| UC | Tab | Chức năng |
|---|---|---|
| 44 | Chờ xác nhận | Xem danh sách, Xem chi tiết, Xem thông tin shop, **Hủy đơn** (chọn lý do, hoàn voucher) |
| 45 | Chờ lấy hàng | Xem danh sách, Xem chi tiết, Xem thông tin shop, **Hủy đơn** (shop phải chấp thuận nếu đã chuẩn bị) |
| 46 | Đang giao | Xem danh sách, Xem chi tiết (hành trình vận chuyển), Xem thông tin shop, Xác nhận đã nhận |
| 47 | Đã giao | Xem danh sách, Xem chi tiết, Xem thông tin shop, **Mua lại**, Đánh giá sản phẩm, Yêu cầu trả hàng (trong N ngày) |
| 48 | Đã hủy | Xem danh sách, Xem chi tiết, Xem thông tin shop, **Mua lại** |
| 49 | Trả hàng | Xem danh sách, Xem chi tiết (trạng thái xử lý trả hàng/hoàn tiền), Xem thông tin shop |

Máy trạng thái đơn hàng: `PendingConfirm → AwaitingPickup → Shipping → Delivered → Completed`, nhánh `Cancelled`, `ReturnRequested → ReturnApproved/ReturnRejected → Refunded`. Mọi chuyển trạng thái ghi `OrderStatusHistory`, gửi thông báo (in-app, push mobile, SMS tùy cấu hình).

**UC50 – Sản phẩm yêu thích:** Xem danh sách, Xem chi tiết, Bỏ yêu thích.

**UC51 – Giỏ hàng:** Xem danh sách (nhóm theo shop), Xem chi tiết, Xem shop; sửa số lượng, đổi thuộc tính, xóa, chọn sản phẩm để thanh toán; cảnh báo hết hàng/đổi giá. Giỏ hàng đồng bộ giữa web và app.

**UC52 – Mua hàng (checkout)**
- Chọn sản phẩm mua hàng → Chọn mua hàng → **Chọn địa chỉ nhận hàng** / **Thay đổi địa chỉ nhận hàng** → **Chọn mã giảm giá** / **Tìm kiếm mã giảm giá** (voucher shop + voucher sàn + e-gift voucher Công đoàn) → phương thức thanh toán (e-gift voucher, COD, chuyển khoản/cổng thanh toán – interface để cắm VNPay sau) → **Đặt hàng** → **Xem thời gian dự kiến gửi hàng**.
- Tách đơn theo shop. Tính phí vận chuyển (bảng phí cấu hình theo vùng; interface để cắm GHN/GHTK/ViettelPost sau).
- Khi thanh toán bằng e-gift voucher: **bắt buộc xác thực OTP SMS** (mục 7.2).
- Chống đặt trùng (idempotency key), kiểm tra tồn kho và giới hạn mua/người trong giao dịch.

**UC53 – Mua hàng hộ, nhận hàng hộ** (đặc thù cho đoàn viên vùng sâu vùng xa)
- Tác nhân: `UNION_OFFICER` (hoặc đoàn viên khác được ủy quyền).
- Chọn sản phẩm → Chọn mua hàng → **Chọn người mua hộ, nhận hộ** (tìm đoàn viên trong đơn vị công đoàn mình quản lý theo tên/SĐT/mã) → **Thay đổi thông tin người mua hộ, nhận hộ** (tên, SĐT, địa chỉ nhận) → Chọn/Tìm mã giảm giá → Đặt hàng → **Theo dõi hành trình đơn hàng**.
- Nếu dùng e-gift voucher của đoàn viên được mua hộ: OTP gửi tới **SĐT của chính đoàn viên đó** để đồng ý; ghi rõ người đặt hộ trong đơn và log.
- Hỗ trợ đặt hộ gộp nhiều đoàn viên (danh sách) – mỗi đoàn viên một đơn.

**III. Tiện ích**

**UC54 – Giới thiệu:** Xem thông tin giới thiệu chương trình, thông tin tuyển dụng, chính sách bảo mật (nội dung từ bài viết chân trang).
**UC55 – Chăm sóc khách hàng:** Xem trung tâm trợ giúp (FAQ có tìm kiếm), hướng dẫn mua hàng, hướng dẫn bán hàng, chính sách đổi trả, thanh toán, bảo hành, quyền riêng tư, điều khoản dịch vụ. Có nút gọi hotline, chat với CSKH (operator).
**UC56 – Liên hệ:** Xem địa chỉ, SĐT, email, **số lượt truy cập** (bộ đếm tổng + đang online, đếm bằng Redis HyperLogLog, flush DB định kỳ).

### D. CRM (tác nhân: ND = CRM_MANAGER / chủ shop cho dữ liệu của shop mình)

**UC57 – Truy cập hệ thống:** Đăng nhập/Đăng xuất phân hệ CRM.

**UC58 – Khuyến mãi (voucher/mã giảm giá)**
- Xem danh sách, Thêm mới, Xem chi tiết, **Xem chi tiết người dùng đã sử dụng voucher**, Sửa, Xóa, Tìm kiếm, **Thay đổi trạng thái**.
- Trường: mã, tên, loại (giảm %/giảm tiền/miễn phí vận chuyển), giá trị, giảm tối đa, đơn tối thiểu, phạm vi (toàn sàn/shop/danh mục/sản phẩm), đối tượng (tất cả/hạng KH/đơn vị công đoàn/tỉnh), tổng lượt, lượt/người, thời gian bắt đầu–kết thúc, hiển thị công khai hay ẩn.
- Không cho sửa giá trị khi đã có lượt dùng.

**UC59 – Chương trình Flash Sale**
- Xem danh sách, **Tạo chương trình** (khung giờ, danh sách sản phẩm + giá flash + số lượng giới hạn + giới hạn/người), Xem chi tiết, Sửa, **Sao chép**, Xóa, Tìm kiếm, Thay đổi trạng thái.
- Trên sàn: khu Flash Sale với đồng hồ đếm ngược, thanh "đã bán x%". Trừ tồn bằng Redis atomic (mục 2.5).

**UC60 – Danh sách khách hàng**
- Xem danh sách, **Import Excel**, Thêm mới khách hàng, Xem chi tiết (hồ sơ 360°), **Xem lịch sử mua hàng**, **Xem người dùng sử dụng voucher**, Tìm kiếm (lọc theo hạng, trạng thái, đơn vị công đoàn, tỉnh, tổng chi tiêu).

**UC61 – Trạng thái khách hàng:** Xem danh sách, Thêm mới trạng thái (VD Mới, Tiềm năng, Thân thiết, Ngừng hoạt động – có màu), Xem chi tiết, Sửa, Xóa, Tìm kiếm.

**UC62 – Hạng khách hàng:** Xem danh sách, Thêm mới (tên hạng, điều kiện tổng chi tiêu/số đơn, quyền lợi, icon), Xem chi tiết, Sửa, Xóa, Tìm kiếm. Job đêm tự xếp hạng lại.

**UC63 – Danh sách chiến dịch:** Xem danh sách, Thêm mới (tên, mục tiêu, thời gian, tập khách hàng mục tiêu theo bộ lọc, kênh: thông báo in-app/push/SMS/email, voucher gắn kèm, landing page gắn kèm), Xem chi tiết (thống kê: số người nhận, mở, click, đơn phát sinh), Sửa, Xóa, Tìm kiếm.

**UC64 – Landing page:** Xem danh sách, Thêm mới (trình dựng trang dạng khối: banner, lưới sản phẩm, voucher, flash sale, văn bản, ảnh, nút CTA – lưu JSON, render bằng React), Xem chi tiết (xem trước desktop/mobile), Sửa, Xóa. URL dạng `/lp/{slug}`, theo dõi lượt xem. Dữ liệu mẫu: landing page `/lp/cho-tet-cong-doan-2027` dùng đủ các loại khối.

---

## 6. AN TOÀN THÔNG TIN CẤP ĐỘ 2 (QĐ 742/QĐ-BTTTT) — BẮT BUỘC

Làm màn hình **"Chính sách bảo mật"** trong QTHT để cấu hình mọi tham số dưới đây (không hard-code).

| Mã | Yêu cầu | Cách triển khai |
|---|---|---|
| 1.1 | Xác thực người dùng khi truy cập/quản trị/cấu hình | Có giao diện quản lý tài khoản (UC03, UC60); mọi API (trừ public catalog) yêu cầu JWT; API quản trị yêu cầu thêm permission |
| 1.2 | Lưu mật khẩu có mã hóa (SHA-256/512/SHA-3 hoặc tương đương) | Dùng **PBKDF2-HMAC-SHA512** (ASP.NET Identity v3, ≥ 210.000 vòng) hoặc Argon2id; ghi rõ trong tài liệu là "thuật toán hash dựa trên SHA-512" |
| 1.3a | Bắt đổi mật khẩu khi đăng nhập lần đầu bằng mật khẩu mặc định | Cờ `MustChangePassword`; middleware chặn mọi API trừ đổi mật khẩu |
| 1.3b | Quy tắc mật khẩu (số ký tự, loại ký tự) | Cấu hình: độ dài tối thiểu, chữ hoa, chữ thường, số, ký tự đặc biệt, không trùng N mật khẩu gần nhất |
| 1.3c,d | Thời gian yêu cầu đổi mật khẩu, thời gian mật khẩu hợp lệ | Cấu hình số ngày; nhắc trước X ngày |
| 1.3đ,e | Khóa khi mật khẩu hết hạn, mở khóa khi đổi thành công | Trạng thái `PasswordExpired` → chỉ cho vào màn đổi mật khẩu → đổi xong tự mở |
| 1.4 | Giới hạn số lần đăng nhập sai trong khoảng thời gian | Cấu hình N lần / M phút → khóa T phút; cảnh báo người dùng ("Còn x lần thử"); captcha; chặn đăng nhập tự động (rate limit theo IP + tài khoản) |
| 2.1 | Timeout phiên | Cấu hình số phút không hoạt động → hiển thị thông báo, đóng phiên, bắt đăng nhập lại (web: idle timer + access token ngắn 15 phút; refresh token có sliding expiration) |
| 2.2 | Giới hạn địa chỉ mạng quản trị từ xa | Màn hình quản lý whitelist IP/CIDR cho phân hệ quản trị; middleware thực thi; áp dụng cả ở Nginx cho `/admin` |
| 3.1 | Ghi nhật ký hệ thống | `AuditLog`: ai, khi nào, IP, user-agent, hành động, đối tượng, dữ liệu trước/sau (che trường nhạy cảm); log đăng nhập thành công/thất bại; màn hình tra cứu log cho `TLD_ADMIN`; lưu tối thiểu 12 tháng; log ứng dụng có cấu trúc (Serilog → Loki) |
| 4.1 | Kiểm tra dữ liệu đầu vào | FluentValidation mọi request; chống XSS (sanitize HTML rich text bằng HtmlSanitizer), chống SQL injection (chỉ dùng EF/parameter), giới hạn kích thước & kiểu file upload (kiểm tra magic bytes), CSRF cho cookie-based |
| 4.4 | Không lưu thông tin xác thực/bí mật trong mã nguồn | Secret lấy từ biến môi trường / Kubernetes Secret; khóa API SMS, SMTP... nhập qua **giao diện cấu hình hệ thống**, lưu mã hóa AES-256 (khóa từ ASP.NET Data Protection); có kiểm tra `gitleaks` trong CI |

Bổ sung:
- HTTPS/TLS 1.2+ toàn bộ; HSTS; security headers (CSP, X-Frame-Options, X-Content-Type-Options, Referrer-Policy).
- **Dữ liệu cá nhân** (Nghị định 13/2023/NĐ-CP, Luật Bảo vệ DLCN): mã hóa trường nhạy cảm (CCCD, ngày sinh) ở mức cột (pgcrypto hoặc mã hóa ở tầng ứng dụng); che SĐT/CCCD trên giao diện với người không có quyền; có trang đồng ý xử lý dữ liệu cá nhân khi đăng ký/kích hoạt; lưu bản ghi đồng ý.
- Nguyên tắc HSMT: **đơn vị vận hành không được truy cập dữ liệu của TLĐ** → tài khoản kỹ thuật của nhà cung cấp chỉ có quyền vận hành, mọi truy vấn dữ liệu nghiệp vụ của họ đều bị ghi log và TLĐ xem được.
- Viết tài liệu `docs/ATTT_CAP_DO_2.md` ánh xạ từng yêu cầu → màn hình/đoạn code/ảnh chụp minh chứng (dùng cho hồ sơ dự thầu).

---

## 7. CÁC NGHIỆP VỤ ĐẶC THÙ

### 7.1 E-gift voucher Công đoàn (Phiếu quà tặng)
> Giả định nghiệp vụ — đánh dấu `// TODO-CONFIRM` để tôi xác nhận lại với chủ đầu tư.
- TLĐ (QTHT) tạo **đợt phát hành**: tên đợt, mệnh giá, số lượng, đối tượng (danh sách đoàn viên import / theo đơn vị công đoàn / theo tiêu chí), thời gian hiệu lực, phạm vi dùng (toàn bộ shop tham gia / danh sách shop / danh mục), dùng một lần hay dùng nhiều lần đến hết số dư.
- Hệ thống sinh mã voucher duy nhất (khó đoán, có checksum), gán vào kho voucher của đoàn viên, gửi thông báo (in-app + SMS tùy chọn).
- Khi đoàn viên dùng ở checkout → **OTP SMS** tới SĐT của chủ voucher → xác thực thành công mới trừ số dư (trong transaction, khóa dòng `SELECT ... FOR UPDATE`).
- Hủy đơn/trả hàng → hoàn voucher (số dư) theo quy tắc.
- **Đối soát với shop:** báo cáo giá trị voucher đã dùng theo shop/kỳ, xuất Excel, trạng thái thanh toán cho shop.
- Báo cáo cho TLĐ: số voucher phát hành / đã kích hoạt / đã dùng / còn lại theo tỉnh, theo đơn vị công đoàn, theo shop, theo ngày.

### 7.2 Dịch vụ OTP qua SMS (≥ 600.000 tin / 12 tháng)
- Tạo interface `ISmsProvider` với 2 cài đặt mẫu (VD eSMS, SpeedSMS hoặc VNPT/Viettel Brandname) + `FakeSmsProvider` cho dev (ghi OTP ra log/console). Chọn provider qua cấu hình. **Đã có:** `SH_SMS_PROVIDER=simulated | esms | speedsms` (`EsmsSmsSender`, `SpeedSmsSender`), báo cáo gửi tin `/api/sms/callback/{esms|speedsms}`.
- Cấu hình trên giao diện: API Key/Secret (lưu mã hóa), Brandname, loại tin, độ ưu tiên, số lần retry, timeout request, endpoint callback.
- **Webhook delivery report** `/api/sms/callback/{provider}` (xác thực chữ ký/whitelist IP nhà mạng) cập nhật trạng thái tin.
- Mapping trường: `phone, content, client_id, request_id`.
- **Hạn mức:** cấu hình giới hạn OTP theo phút/giờ/ngày cho từng SĐT, từng IP, toàn hệ thống; quá hạn mức → từ chối kèm thông báo.
- **Chống lạm dụng:** captcha (Cloudflare Turnstile hoặc reCAPTCHA – cấu hình) trước khi gửi OTP; OTP 6 số, hết hạn 5 phút, tối đa 5 lần nhập sai; lưu hash OTP, không lưu OTP thô; chặn IP/khu vực không hợp lệ (tham số `SECURITY.OTP_BLOCKED_IPS` — IP / CIDR, và `SECURITY.OTP_ALLOWED_COUNTRIES` — mã ISO như `VN`; quốc gia lấy từ header `X-Country-Code` do gateway ghi đè từ Cloudflare `CF-IPCountry` / GeoIP; Q38); cảnh báo realtime khi 1 SĐT/IP gửi bất thường (Prometheus alert).
- Gửi OTP qua hàng đợi (Redis stream / channel) để chịu 50–200 OTP/giây, đo độ trễ từng tin (mục tiêu ≤ 3–5 giây).
- Màn hình **Giám sát SMS**: tổng đã gửi / thành công / thất bại, theo ngày, theo mục đích (đăng nhập, đăng ký, voucher), số còn lại so với gói 600.000 tin, tra cứu theo SĐT.
- Viết test E2E: gửi tới danh sách số test, mô phỏng lỗi (sai số, timeout, provider trả lỗi, quá hạn mức), stress test bằng k6.

### 7.3 Tìm kiếm theo ảnh (service Python)
- FastAPI service `/image-search`: model **CLIP** (open_clip, ViT-B/32) chạy CPU; lưu vector bằng **FAISS** (file index trên volume) — không dùng pgvector (xem 2.4).
- Backend .NET gọi service khi sản phẩm được tạo/sửa ảnh (qua Hangfire job) để cập nhật index; endpoint `POST /search` nhận ảnh, trả top-K `productId` + điểm.
- Có endpoint `/health`, `/reindex`. Đóng gói Docker riêng.

### 7.4 Chat với shop
- SignalR hub, hội thoại 1-1 giữa người mua và shop (nhân viên shop dùng chung hộp thư), gửi text/ảnh/thẻ sản phẩm/thẻ đơn hàng, trạng thái đã đọc, thông báo push trên mobile. Lưu `ChatMessage`; lọc từ ngữ cấm.

### 7.5 Thông báo
- In-app (chuông), push mobile (Expo Notifications / FCM), email (SMTP cấu hình), SMS (tùy loại). Mẫu thông báo cấu hình được.

---

## 8. TẠO LẬP DỮ LIỆU BAN ĐẦU — 300.000 TÀI KHOẢN

- Màn hình QTHT **"Import tài khoản đoàn viên"**: tải file mẫu Excel/CSV (họ tên, SĐT, email, CCCD, ngày sinh, đơn vị công đoàn, tỉnh, xã).
- Chạy nền bằng Hangfire, xử lý theo lô 5.000 dòng, dùng **PostgreSQL COPY (Npgsql binary import)** vào bảng tạm rồi merge → mục tiêu 300.000 dòng < 10 phút.
- Validate: chuẩn hóa SĐT (+84 → 0), kiểm tra định dạng, **không trùng** SĐT/CCCD/email (trong file và với DB), đơn vị công đoàn phải tồn tại.
- Báo cáo kết quả: tổng, thành công, lỗi (tải file lỗi có lý do từng dòng), tiến độ realtime (%).
- Tài khoản import có trạng thái **"Chờ kích hoạt"**, không có mật khẩu; đoàn viên kích hoạt bằng OTP (UC40). Có thể gửi SMS mời kích hoạt hàng loạt (tính vào quota SMS – cảnh báo trước khi gửi).
- Dữ liệu dùng chung một CSDL cho web, app và quản trị → đồng bộ thời gian thực tự nhiên; cache invalidate khi sửa.
- Có lệnh seed dữ liệu giả (`dotnet run -- seed --members 300000 --shops 200 --products 20000`) bằng Bogus (locale vi) để test tải và chụp ảnh demo.

---

## 9. MOBILE APP (iOS/Android – Expo React Native)

Phạm vi: toàn bộ phân hệ C (UC28–UC56) cho người mua + UC53 cho cán bộ công đoàn.
- Tab dưới: Trang chủ, Danh mục, Thông báo, Giỏ hàng, Tôi.
- Dùng chung API client & types sinh từ OpenAPI với web.
- Tìm kiếm theo ảnh bằng camera; quét QR sản phẩm (UC09 sinh QR → app mở sản phẩm).
- Đăng nhập OTP, sinh trắc học, deep link (`chotetcongdoan://product/{id}`), push notification.
- Tối ưu mạng yếu: cache offline danh mục/trang chủ (React Query persist), ảnh cỡ nhỏ.
- Cấu hình EAS build cho iOS và Android; tài liệu hướng dẫn phát hành lên App Store / Google Play.

---

## 10. TRIỂN KHAI & HẠ TẦNG

- `docker-compose.yml` (dev): postgres, redis, minio, api, worker, image-search, web (marketplace/seller/admin), nginx, mailhog. Chạy được bằng một lệnh `docker compose up -d`, tự chạy migration + seed.
- Dockerfile multi-stage cho từng service, image chạy non-root, có healthcheck.
- `/deploy/k8s` hoặc Helm chart: Deployment + Service + Ingress (Nginx) + HPA (min/max replicas cấu hình — khớp HSMT "tùy chỉnh số node tối thiểu/tối đa khi scale") + PodDisruptionBudget + ConfigMap/Secret + liveness/readiness probe. Database dùng dịch vụ DB của nhà cung cấp cloud (không chạy trong cluster ở prod), kết nối private.
- Profile cấu hình: **Cao điểm** (API 6+ replicas) và **Thường** (API 2 replicas) — tài liệu cách chuyển.
- **Sao lưu:** script backup DB (pg_dump định kỳ + WAL nếu dịch vụ hỗ trợ), backup MinIO, hướng dẫn khôi phục; kịch bản chuyển sang Trung tâm dữ liệu dự phòng (DR runbook).
- **Giám sát:** endpoint `/metrics` (prometheus-net), dashboard Grafana mẫu (RPS, latency p95, lỗi 5xx, đơn hàng/phút, OTP/phút, độ trễ OTP, DB connection), cảnh báo.
- CI (GitHub Actions): build, test, lint, gitleaks, build & push image.

---

## 11. BÁO CÁO CHO TLĐ (bổ sung theo mục tiêu HSMT "thống kê, tổng hợp báo cáo phục vụ quản lý, giám sát")

Dashboard QTHT/TLĐ:
- Số đoàn viên: đã import / đã kích hoạt / đã mua hàng — theo tỉnh, theo đơn vị công đoàn, theo ngày.
- Số shop tham gia, số sản phẩm, số đơn, GMV, giá trị voucher Công đoàn đã sử dụng.
- Top sản phẩm, top shop, top tỉnh; tỷ lệ hủy/trả.
- Số đơn mua hộ (UC53) theo cán bộ công đoàn.
- SMS đã dùng / còn lại.
- Xuất Excel/PDF mọi báo cáo; bản đồ nhiệt theo tỉnh (tùy chọn).

**Xuất dữ liệu bàn giao** (HSMT 3.1 – khi kết thúc hợp đồng): chức năng cho `TLD_ADMIN` xuất toàn bộ dữ liệu nghiệp vụ ra định dạng đọc được (CSV/Excel theo từng bảng + file mô tả cấu trúc) và bản dump SQL.

---

## 12. KẾ HOẠCH THEO PHASE

| Phase | Nội dung | Điều kiện hoàn thành |
|---|---|---|
| 0 | Khảo sát ShopHub, GAP_ANALYSIS, PLAN | Tôi duyệt |
| 1 | Nền tảng: solution, docker-compose, auth + RBAC, ATTT cấp độ 2, audit log, cấu hình hệ thống, UC01–UC03 | Đăng nhập được 3 phân hệ, chính sách bảo mật hoạt động |
| 2 | Cửa hàng & danh mục: UC04–UC11, UC13–UC16 | Shop đăng ký → duyệt → đăng sản phẩm |
| 3 | Sàn: UC28–UC42, UC50–UC52, UC54–UC56, chat | Mua hàng end-to-end trên web |
| 4 | Đơn hàng & kho & tài chính: UC44–UC49, UC20–UC27 | Đơn online sinh phiếu xuất, báo cáo XNT đúng |
| 5 | Voucher, e-gift voucher, OTP SMS, UC43, UC53, UC35 | Thanh toán bằng e-gift voucher có OTP |
| 6 | CRM: UC57–UC64, bản tin UC17–UC19, UC36–UC38 | Tạo flash sale, landing page hiển thị trên sàn |
| 7 | Import 300k, tìm kiếm theo ảnh, báo cáo TLĐ, xuất dữ liệu bàn giao | Import 300k < 10 phút |
| 8 | Mobile app | Build APK + iOS chạy được luồng mua hàng |
| 9 | Hiệu năng, k6, K8s/Helm, giám sát, backup/DR, tài liệu | Đạt mục tiêu tải ở 2.5 |

Sau mỗi phase: chạy toàn bộ test, cập nhật `docs/PROGRESS.md` (UC nào xong), commit theo Conventional Commits, rồi báo tôi.

---

## 13. TÀI LIỆU & MINH CHỨNG CHO HỒ SƠ DỰ THẦU

1. **Script chụp ảnh minh họa tự động** (Playwright, `/tools/screenshots`): đăng nhập bằng dữ liệu seed, đi qua từng UC01–UC64, chụp màn hình (desktop 1440px; mobile cho phân hệ C), lưu `screenshots/UCxx_<ten-khong-dau>_<buoc>.png`, sinh file `screenshots/INDEX.md` (bảng mã UC → ảnh). Mục tiêu: có đủ "hình ảnh minh họa đáp ứng các chức năng phần mềm theo yêu cầu tại Chương V".
2. `docs/HDSD_NguoiMua.md`, `docs/HDSD_NguoiBan.md`, `docs/HDSD_QuanTri.md` — hướng dẫn sử dụng có ảnh.
3. `docs/KIEN_TRUC.md` — sơ đồ kiến trúc (Mermaid), mô hình triển khai 2 trung tâm dữ liệu.
4. `docs/ATTT_CAP_DO_2.md` (mục 6).
5. `docs/API.md` — sinh từ OpenAPI/Swagger.
6. `docs/VAN_HANH.md` — quy trình backup, khôi phục, scale cao điểm, xử lý sự cố, DR.

---

## 14. QUY ƯỚC CODE & CHẤT LƯỢNG

- Clean Architecture, CQRS nhẹ với MediatR; không để logic nghiệp vụ trong controller.
- Tên bảng/cột snake_case trong DB (EFCore.NamingConventions), C# PascalCase.
- Mọi API có Swagger mô tả tiếng Việt; versioning `/api/v1`.
- Unit test cho domain rule (tồn kho, voucher, công nợ, OTP, chính sách mật khẩu); integration test bằng Testcontainers; E2E web bằng Playwright cho luồng chính (đăng ký → mua bằng voucher → shop xác nhận → giao → đánh giá).
- Frontend: React Query, React Router, react-hook-form + zod, UI kit thống nhất (giữ theo ShopHub nếu đã có, nếu chưa thì Ant Design cho seller/admin, Tailwind cho marketplace), responsive, đạt Lighthouse ≥ 80 trên mobile.
- Không commit secret; `.env.example` đầy đủ.
- Khi gặp điểm HSMT mơ hồ: chọn phương án hợp lý nhất, ghi `// TODO-CONFIRM: <câu hỏi>` và liệt kê trong `docs/QUESTIONS.md`, **không dừng lại hỏi** trừ khi ảnh hưởng tới kiến trúc.

---

**Bắt đầu ngay với Phase 0.**
