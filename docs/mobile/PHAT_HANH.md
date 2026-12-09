# Phát hành app "Chợ Tết Công đoàn" lên App Store / Google Play

Bổ sung cho `mobile/README.md` (lệnh build). Theo SPEC_MOBILE mục 8.

## 1. Tài khoản nhà phát hành — TODO-CONFIRM (Q40)

App đứng tên **Bluestar** hay **Tổng Liên đoàn** là quyết định kinh doanh, chưa chốt. Cả hai store đều cần tài khoản **tổ chức**
(Apple Developer Program cho tổ chức cần số D-U-N-S; Google Play Console tổ chức cần xác minh doanh nghiệp). Thời gian xác minh có thể
1–3 tuần → đăng ký ngay khi chốt.

## 2. Định danh & thương hiệu

- `brand.config.ts`: tên, `appId` = `vn.com.bluestar.chotetcongdoan` (iOS bundle id = Android package), scheme `chotetcongdoan`,
  tên miền web cho universal link (TODO-CONFIRM Q39). Đổi thương hiệu: thêm một mục vào `BRANDS`, build với `BRAND=<mã>`.
- Icon, adaptive icon, splash trong `mobile/assets/` là **bản giữ chỗ** đúng kích thước — thay bằng thiết kế chính thức trước khi nộp.
- `version` (SemVer) trong `app.json`; số build tự tăng (`autoIncrement`, `appVersionSource: remote`).

## 3. Universal link / App Link

- `web/public/.well-known/apple-app-site-association`: thay `TEAMID` bằng Team ID Apple.
- `web/public/.well-known/assetlinks.json`: thay vân tay SHA-256 bằng của **khoá ký ứng dụng Play** (Play Console → Toàn vẹn ứng dụng).
- Container web phục vụ `/.well-known/*` dạng JSON (`deploy/nginx/spa.conf`). Kiểm tra: `curl -I https://<miền>/.well-known/assetlinks.json`.

## 4. Nội dung trang store

| Mục | Nội dung |
|---|---|
| Tên | Chợ Tết Công đoàn |
| Mô tả ngắn | Mua sắm Tết ưu đãi cho đoàn viên, dùng phiếu quà tặng Công đoàn |
| Từ khoá | chợ tết, công đoàn, đoàn viên, phiếu quà tặng, hàng Việt |
| Ảnh chụp | `npm run screenshots:android` / `screenshots:ios` (Maestro, `screenshots/mobile/`) — cỡ 6.7" và 5.5" (iOS), điện thoại (Android) |
| Chính sách quyền riêng tư | `https://<miền>/trang/chinh-sach-bao-mat` |
| Phân loại | Mua sắm |

## 5. App Privacy (iOS) / An toàn dữ liệu (Google Play)

| Dữ liệu | Mục đích | Liên kết danh tính | Chia sẻ bên thứ ba |
|---|---|---|---|
| Số điện thoại, họ tên, email | Tài khoản, OTP, giao hàng | Có | Đơn vị vận chuyển (họ tên, SĐT, địa chỉ nhận) |
| Địa chỉ | Giao hàng | Có | Đơn vị vận chuyển |
| Ảnh (đại diện, đánh giá, trả hàng, chat) | Chức năng app | Có | Không |
| Ảnh tìm kiếm | Tìm sản phẩm tương tự — không lưu | Không | Không |
| Lịch sử mua hàng, tìm kiếm | Chức năng app, gợi ý | Có | Không |
| Mã thiết bị đẩy | Thông báo | Có | Google FCM / Apple APNs |

Không theo dõi quảng cáo (không IDFA). Dữ liệu mã hoá khi truyền (HTTPS). Người dùng xoá được tài khoản trong app (Cài đặt → Xoá tài khoản).

**Privacy manifest iOS:** khai báo trong `app.config.ts` (`ios.privacyManifests`) — UserDefaults, FileTimestamp, SystemBootTime, DiskSpace.

**Chuỗi xin quyền (tiếng Việt):** camera, thư viện ảnh, Face ID trong `app.json`; thông báo hỏi sau khi đăng nhập.

## 6. Tài khoản cho bộ phận duyệt app

1. Tạo một tài khoản đoàn viên dữ liệu mẫu (có phiếu quà tặng, có địa chỉ).
2. Trang quản trị → Tham số hệ thống → `AUTH.STORE_REVIEW_PHONES` = số của tài khoản đó.
3. Khoá bí mật → **Mã OTP tài khoản duyệt app** (`AUTH.STORE_REVIEW_OTP`) = 6 chữ số.
4. Ghi số + mật khẩu + mã OTP cố định vào ô "Thông tin đăng nhập" của App Store Connect / Play Console.
Các số này không nhận SMS; mỗi lần cấp mã đều ghi log cảnh báo. **Xoá cấu hình sau khi được duyệt.**

## 7. Lịch nộp

Duyệt lần đầu có thể mất vài ngày (Apple) tới 1–2 tuần (Google, tài khoản mới). Nộp bản đầu **ít nhất 4 tuần** trước tháng cao điểm Tết;
các bản vá giao diện / logic JS sau đó đi qua EAS Update, chỉ đổi native mới nộp lại store.

## 8. Phiên bản bắt buộc cập nhật

Trang quản trị → Tham số hệ thống: `APP.MIN_VERSION` (thấp hơn → app chặn, chỉ hiện nút mở store), `APP.LATEST_VERSION`
(khuyến nghị), liên kết store `SITE.APP_STORE_URL` / `SITE.GOOGLE_PLAY_URL`.
