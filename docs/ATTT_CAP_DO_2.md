# Đáp ứng An toàn thông tin cấp độ 2 (QĐ 742/QĐ-BTTTT)

> Ánh xạ từng yêu cầu ở mục 6 của `docs/SPEC.md` → cách triển khai → màn hình → mã nguồn → kiểm thử tự động.
> Mọi tham số đều cấu hình được ở màn hình **Quản trị → Hệ thống → Chính sách bảo mật** (`/chinh-sach-bao-mat`),
> mỗi lần sửa được ghi nhật ký. Trạng thái: ✅ đã làm · 🟡 một phần · ⬜ chưa làm.

| Mã | Yêu cầu | Trạng thái | Cách triển khai | Màn hình | Mã nguồn chính | Kiểm thử |
|---|---|---|---|---|---|---|
| 1.1 | Xác thực khi truy cập / quản trị / cấu hình | ✅ | JWT access 15', refresh token xoay vòng lưu băm; mọi API ngoài danh mục công khai cần đăng nhập; API quản trị cần thêm quyền `[RequirePermission]`; dữ liệu shop cách ly theo `ShopId` | Người dùng, Vai trò & quyền | `Api/Security/Authorization.cs`, `Application/Identity/SessionService.cs` | `EndpointAuthorisationTests` (mọi endpoint phải khai báo quyền) |
| 1.2 | Lưu mật khẩu mã hoá (SHA-256/512/SHA-3…) | ✅ | **PBKDF2-HMAC-SHA512**, 210.000 vòng, muối 16 byte ngẫu nhiên, đầu ra 64 byte (`pbkdf2-sha512$210000$salt$hash`). Hash BCrypt cũ của ShopHub vẫn xác minh được và được băm lại ngay lần đăng nhập thành công kế tiếp | — | `Infrastructure/Identity/SecurityImplementations.cs` (`Pbkdf2PasswordHasher`) | `SecurityPolicyTests` (unit): băm/xác minh, băm lại BCrypt |
| 1.3a | Bắt đổi mật khẩu lần đầu (mật khẩu mặc định) | ✅ | Cờ `MustChangePassword` → claim `pcr` → `PasswordChangeGateMiddleware` chặn mọi API trừ đổi mật khẩu. Bật cho admin gieo sẵn và mọi mật khẩu tạm do quản trị đặt lại | Đổi mật khẩu (bắt buộc) | `Api/Middleware/PasswordChangeGateMiddleware.cs` | `IdentityTests.Seeded_admin_must_change_password…` |
| 1.3b | Quy tắc mật khẩu (độ dài, loại ký tự) + không trùng mật khẩu cũ | ✅ | `SECURITY.PASSWORD_MIN_LENGTH` (≥ 8), `…_REQUIRE_UPPER/LOWER/DIGIT/SPECIAL`, `SECURITY.PASSWORD_HISTORY_COUNT` (không trùng N mật khẩu gần nhất, bảng `iam.password_histories`) | Chính sách bảo mật | `Application/Identity/PasswordPolicy.cs` | `SecurityPolicyTests.New_password_follows_the_rules…` |
| 1.3c,d | Thời gian yêu cầu đổi / thời gian mật khẩu hợp lệ | ✅ | `SECURITY.PASSWORD_MAX_AGE_DAYS_STAFF` (mặc định 90) và `…_MEMBER` (mặc định 0 = không hết hạn), nhắc trước `SECURITY.PASSWORD_EXPIRY_WARN_DAYS` ngày (băng cảnh báo trên phân hệ quản trị) | Chính sách bảo mật; băng "Mật khẩu sẽ hết hạn sau x ngày" | `PasswordPolicy.GetExpiryAsync`, `admin/src/App.tsx` | `SecurityPolicyTests.Me_reports_password_expiry…` |
| 1.3đ,e | Khoá khi mật khẩu hết hạn, mở khi đổi thành công | ✅ | Đăng nhập với mật khẩu quá hạn → `MustChangePassword` + nhật ký `PASSWORD_EXPIRED` → chỉ vào được màn đổi mật khẩu; đổi xong tự mở | Đổi mật khẩu | `AuthCommands.cs` (`PasswordExpiry`) | `SecurityPolicyTests.Expired_staff_password_only_allows_changing_it…` |
| 1.4 | Giới hạn đăng nhập sai trong khoảng thời gian | ✅ | Sai `AUTH.MAX_FAILED_LOGIN` lần trong `SECURITY.FAILED_LOGIN_WINDOW_MINUTES` phút → khoá `AUTH.LOCKOUT_MINUTES` phút (một câu UPDATE nguyên tử, chống đoán song song); báo "Bạn còn x lần thử" (`SECURITY.SHOW_REMAINING_ATTEMPTS`). Tài khoản không tồn tại nhận cùng câu trả lời và cùng mức khoá (bộ đếm Redis) → không dò được tài khoản. Rate limit theo IP và theo định danh. Từ lần sai thứ `SECURITY.CAPTCHA_AFTER_FAILURES` (mặc định 3) phải qua **captcha** (Cloudflare Turnstile hoặc Google reCAPTCHA v2, chọn bằng `SH_CAPTCHA_PROVIDER`; xác minh phía máy chủ, lỗi kết nối thì từ chối) | Trang đăng nhập 3 phân hệ | `AuthCommands.cs` (`LoginHandler`), `Infrastructure/Identity/RedisUnknownLoginCounter.cs`, `Infrastructure/Identity/CaptchaVerifier.cs`, `*/src/components/Captcha.tsx`, `Api/Security/IdentifierRateLimit.cs` | `SecurityPolicyTests.Wrong_password_warns_tries_left…`, `…After_three_failures_sign_in_needs_a_captcha…`, `IdentityTests` |
| 2.1 | Timeout phiên | ✅ | `SECURITY.IDLE_TIMEOUT_MINUTES` (mặc định 30): không thao tác → hộp cảnh báo đếm ngược 60 giây → tự đăng xuất, thu hồi refresh token; đồng bộ giữa các tab. Access token 15 phút | Hộp "Phiên làm việc sắp hết" (admin, seller, web) | `admin|seller|web/src/lib/useIdleTimeout.ts`, `web/src/components/IdleSessionGuard.tsx` | — (thủ công) |
| 2.2 | Giới hạn địa chỉ mạng quản trị từ xa | ✅ | Bảng `iam.admin_ip_rules` (IP/CIDR, IPv4 + IPv6); có ít nhất một quy tắc đang bật → mọi `/api/admin/*` (kể cả bảng việc nền) chỉ nhận địa chỉ khớp, chặn trước bước xác thực. Không cho lưu thay đổi làm chặn chính người sửa | Chính sách bảo mật → tab "Địa chỉ IP quản trị" | `Api/Middleware/AdminIpWhitelistMiddleware.cs`, `Application/Features/Admin/SecurityAdminFeatures.cs` | `SecurityPolicyTests.Admin_ip_whitelist_blocks…`, unit `Cidr_range_matches_addresses` |
| 3.1 | Ghi nhật ký hệ thống | 🟡 | `iam.audit_logs`: ai, khi nào, IP, user-agent, hành động, đối tượng, dữ liệu trước/sau (che mật khẩu/token/OTP/CCCD). Bổ sung: `LOGIN`, `LOGIN_FAILED` (che định danh lạ), `LOGOUT`, `PASSWORD_CHANGED`, `PASSWORD_EXPIRED`. Màn hình tra cứu + xuất Excel; vai trò `TLD_ADMIN` chỉ xem. **Còn thiếu: chính sách giữ ≥ 12 tháng, đẩy Serilog → Loki, log truy vấn dữ liệu của tài khoản kỹ thuật** | Nhật ký thao tác | `Infrastructure/Persistence/Interceptors/AuditSaveChangesInterceptor.cs`, `Application/Identity/SecurityAudit.cs` | `SecurityPolicyTests` (đếm bản ghi `LOGIN_FAILED`) |
| 4.1 | Kiểm tra dữ liệu đầu vào | 🟡 | FluentValidation mọi request; HtmlSanitizer cho rich text; chỉ EF/tham số hoá (không SQL ghép chuỗi); giới hạn kích thước file; chặn ký tự NUL. **Còn thiếu: kiểm tra magic bytes file tải lên** | — | `Application/Common/ValidationBehavior.cs`, `Api/Middleware/NullCharacterMiddleware.cs` | `CodeRuleTests` |
| 4.4 | Không lưu bí mật trong mã nguồn | 🟡 | Bí mật lấy từ biến môi trường `SH_*`; dữ liệu nhạy cảm mã hoá AES-256-GCM; quét **gitleaks** trong CI. **Còn thiếu: nhập khoá SMS/SMTP qua giao diện, lưu mã hoá** | — | `Infrastructure/Configuration/ShopHubSettings.cs`, `.github/workflows/ci.yml` | CI job `secrets` |
| — | HTTPS / TLS 1.2+, HSTS, security headers | ✅ | TLS 1.2/1.3, HSTS, CSP, X-Frame-Options, X-Content-Type-Options, Referrer-Policy | — | `deploy/nginx/security-headers.inc`, `gateway-https.conf` | `CodeRuleTests` |
| — | Dữ liệu cá nhân (NĐ 13/2023) | 🟡 | Đồng ý xử lý DLCN khi đăng ký (`ConsentedAt`); CCCD trong hồ sơ shop mã hoá; xoá tài khoản = ẩn danh hoá. **Còn thiếu: bảng bản ghi đồng ý có phiên bản, mã hoá CCCD/ngày sinh đoàn viên, che SĐT/CCCD theo quyền** | — | `Domain/Iam/User.cs` | — |
| — | Đơn vị vận hành không truy cập dữ liệu TLĐ | ⬜ | Kế hoạch: vai trò kỹ thuật chỉ có quyền vận hành; mọi truy vấn dữ liệu nghiệp vụ của họ ghi nhật ký, TLĐ xem được | — | — | — |

## Vai trò mặc định (SPEC 2.3)

| Mã | Tên | Ghi chú |
|---|---|---|
| `SUPER_ADMIN` | Quản trị cao nhất | Toàn quyền, luôn còn ít nhất một tài khoản đang hoạt động |
| `TLD_ADMIN` | Cán bộ TLĐ | Xem toàn bộ dữ liệu, báo cáo, nhật ký — chỉ xem |
| `TLD_OPERATOR` | Vận hành / CSKH | Tra cứu đơn, tài khoản, hỗ trợ |
| `CRM_MANAGER` | Cán bộ CRM | Voucher, Flash Sale, chiến dịch |
| `SHOP_OWNER` / `SHOP_STAFF` | Chủ / nhân viên cửa hàng | Mô hình nhân viên shop của ShopHub (quyền chi tiết do chủ shop gán) |
| `MEMBER` | Đoàn viên | Mặc định cho mọi tài khoản người mua |
| `UNION_OFFICER` | Cán bộ công đoàn cơ sở | Phase 5 (mua hộ / nhận hộ) |

Ngoài vai trò, quản trị có thể **cấp thêm / loại trừ từng quyền** cho một người dùng
(Người dùng → ⋯ → Quyền riêng). Quyền hiệu lực = quyền từ vai trò + cấp thêm − loại trừ.
