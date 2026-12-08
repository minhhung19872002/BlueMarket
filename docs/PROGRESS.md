# PROGRESS — Chợ Tết Công đoàn 2027

| Phase | Trạng thái | Ghi chú |
|---|---|---|
| 0 | Xong | `GAP_ANALYSIS.md`, `PLAN.md`, `QUESTIONS.md` |
| 1 | Đang làm | Xem chi tiết bên dưới |
| 2–9 | Chưa bắt đầu | |

## Phase 1 — Nền tảng & ATTT cấp độ 2

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| Build sạch trên .NET SDK mới | ✅ | Nâng `Microsoft.AspNetCore.*` 8.0.11 → 8.0.34 (lỗ hổng GHSA-wr8v-9x5q-ggcm làm build `-warnaserror` hỏng), `System.IdentityModel.Tokens.Jwt` 7.7.3 |
| 1.2 Hash PBKDF2-HMAC-SHA512 + băm lại hash BCrypt cũ | ✅ | |
| 1.3 Quy tắc, lịch sử, hạn mật khẩu (cấu hình được) | ✅ | Nhóm tham số `SECURITY` |
| 1.4 Đếm sai theo khoảng thời gian, báo số lần còn lại, không lộ tài khoản, captcha sau N lần sai | ✅ | Turnstile / reCAPTCHA v2 |
| 2.1 Tự hết phiên khi không thao tác (admin, seller, web) | ✅ | |
| 2.2 Whitelist IP phân hệ quản trị | ✅ | Màn hình + middleware + chống tự khoá |
| 3.1 Nhật ký đăng nhập / đăng xuất / đổi mật khẩu | ✅ | Giữ 12 tháng, Loki: chưa |
| UC02 Quyền riêng theo người dùng (cấp thêm / loại trừ) | ✅ | Ma trận chức năng × hành động: chưa |
| Vai trò SPEC 2.3 (TLD_ADMIN, TLD_OPERATOR, CRM_MANAGER) | ✅ | UNION_OFFICER ở Phase 5 |
| Màn hình "Chính sách bảo mật" | ✅ | `/chinh-sach-bao-mat` |
| 4.4 gitleaks trong CI | ✅ | Nhập khoá nhà cung cấp qua UI: chưa |
| `deploy/db/check-compat.sql` (FEP) | ✅ | `btree_gist` chờ xác nhận (Q9) |
| `docs/ATTT_CAP_DO_2.md` | ✅ | |
| UC01 xác thực 2 lớp (TOTP) | ✅ | Bật/tắt ở admin; bước nhập mã ở admin, seller, web. App mobile: Phase 8 |
| Nhập secret qua UI, nhập secret qua UI, UC03 thêm nhân viên, đổi thương hiệu, badge UC, `/api/v1`, tách Worker | ⬜ | Việc còn lại của Phase 1 |

Kiểm thử: unit 291/291; integration toàn bộ 299/299 (trước khi thêm captcha) + SecurityPolicy 7/7 sau đó; vitest admin 34, seller 44, web 73.
