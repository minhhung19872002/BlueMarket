# API_MAPPING — App di động Chợ Tết Công đoàn 2027 (Phase M0)

Đối chiếu từng màn hình của `docs/SPEC_MOBILE.md` với API của backend (`/api`, alias `/api/v1`) và với app hiện có trong `mobile/` (làm ở Phase 8 của SPEC chính).

- **API:** ✅ đã có · 🟡 có nhưng thiếu trường / cần mở rộng · ❌ chưa có, phải bổ sung vào backend (không làm API riêng cho mobile).
- **App:** ✅ đã có màn · 🟡 có một phần · ❌ chưa có.

Khảo sát ngày 09/12/2026, 170 endpoint phía người mua (không tính `admin/`, `seller/`).

## 1. Khởi động & tài khoản (UC39–UC41)

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M01 Splash, bắt buộc cập nhật | — | `GET /api/app/config` (phiên bản tối thiểu / khuyến nghị, timeout phiên, hotline, cờ tính năng, quy tắc mật khẩu, site key captcha) | ❌ | 🟡 (splash Expo, chưa kiểm phiên bản) |
| M02 Onboarding | — | — (nội dung tĩnh trong app) | — | ❌ |
| M03 Đồng ý xử lý DLCN | — | `GET /api/posts/footer` + `GET /api/cms/{slug}` (nội dung); ghi nhận: `POST /api/account/consents` | 🟡 nội dung có; ghi nhận hiện chỉ đi kèm đăng ký / kích hoạt — ❌ endpoint riêng cho tài khoản đã có | ❌ |
| M04 Đăng nhập (mật khẩu / OTP / sinh trắc) | UC39 | `POST /api/auth/login`, `POST /api/auth/otp/send`, `POST /api/auth/login-otp`, `POST /api/auth/login-2fa`, `POST /api/auth/refresh` | ✅ | ✅ (mật khẩu, OTP, vân tay / Face ID) |
| M05 Đăng ký | UC40 | `POST /api/auth/otp/send` → `POST /api/auth/otp/verify` → `POST /api/auth/register`; `GET /api/union-organizations`, `GET /api/admin-divisions` | ✅ | ❌ |
| M06 Kích hoạt tài khoản import | UC40 | `POST /api/auth/activate` (+ OTP `Activate`); hiển thị tên đã che + đơn vị trước khi gửi OTP | 🟡 thiếu bước "xem trước" tên đã che / đơn vị | ❌ |
| M07 Nhập OTP (dùng chung) | — | các endpoint OTP ở trên; số lần sai còn lại có trong lỗi | ✅ | 🟡 (ô nhập đơn giản) |
| M08 Quên mật khẩu | UC40 | `POST /api/auth/forgot-password`, `POST /api/auth/reset-password` | ✅ | ❌ |
| M09 Bắt buộc đổi mật khẩu | ATTT 1.3 | `PUT /api/account/password`; cờ `mustChangePassword` / `passwordExpired` trong kết quả đăng nhập | ✅ | ❌ |
| M10 Bật sinh trắc học | UC39 | — (SecureStore + refresh token) | — | ✅ |
| M11 Thông tin tài khoản | UC41 | `GET /api/account/me`, `PUT /api/account/profile`, `PUT /api/account/avatar` + `POST /api/media/{purpose}`, `PUT /api/account/password`, `GET /api/account/union-membership` | ✅ | ❌ |
| M12 Xoá tài khoản | — | `POST /api/account/delete` (hiện xác nhận bằng **mật khẩu**; spec mobile muốn OTP) | 🟡 thêm cách xác nhận bằng OTP cho tài khoản không mật khẩu | ❌ |
| Timeout phiên | ATTT 2.1 | `SECURITY.IDLE_TIMEOUT_MINUTES` → trả qua `GET /api/app/config` | ❌ (nằm trong app/config) | ❌ |

## 2. Trang chủ, danh mục, tìm kiếm (UC28–UC30, UC35, UC37, UC38, UC59)

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M20 Trang chủ | UC28, UC30, UC35, UC37, UC38, UC59 | `GET /api/home/banners`, `/home/top-categories`, `/home/featured`, `/home/recommendations`, `GET /api/flash-sale`, `GET /api/vouchers`, `GET /api/posts?featured=true`, `GET /api/account/gift-vouchers` (thẻ phiếu quà tặng); thứ tự / bật tắt khối: `GET /api/app/config` | 🟡 thứ tự khối chưa có (đưa vào app/config) | 🟡 (banner, danh mục, flash sale, gợi ý; thiếu thẻ phiếu quà tặng, voucher, bài viết nổi bật) |
| M21 Flash Sale | UC59 | `GET /api/flash-sale` (khung đang / sắp diễn ra) | ✅ | ❌ |
| M22 Danh mục (tab) | UC28 | `GET /api/categories` | ✅ | ✅ |
| M23 Danh sách theo danh mục / kết quả tìm | UC28, UC29 | `GET /api/search/products` (sort, giá, thương hiệu, `vietnam`, sao, tỉnh, voucher, flash sale), `GET /api/brands` | ✅ | 🟡 (lưới + sắp xếp; thiếu bộ lọc bottom sheet, đổi lưới / danh sách) |
| M24 Tìm kiếm chữ | UC29 | `GET /api/search/suggest`, `GET /api/search/hot-keywords`, `GET/POST/DELETE /api/account/search-history` | ✅ | 🟡 (thiếu gợi ý khi gõ, lịch sử, từ khoá hot) |
| M25 Tìm theo ảnh | UC29 | `POST /api/search/image` | ✅ | 🟡 (chưa crop / nén) |
| M26 Quét QR / barcode | UC09→app | QR = URL sản phẩm; barcode → `GET /api/search/products?q=<mã vạch>` | 🟡 tra theo mã vạch SKU cần kiểm | ✅ (QR) |

## 3. Sản phẩm & shop (UC31–UC34, UC50)

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M30 Chi tiết sản phẩm | UC31–UC33 | `GET /api/products/{id}`, `/related`, `/shop-products`, `/shipping`, `/deals`, `POST /views`, `POST/DELETE /api/account/wishlist/{id}` | ✅ | 🟡 (thiếu voucher áp dụng, đánh giá, SP khác / liên quan, chia sẻ, phí ship) |
| M31 Chọn thuộc tính | UC31 | dữ liệu biến thể trong chi tiết SP | ✅ | 🟡 |
| M32 Tất cả đánh giá | UC31 | `GET /api/products/{id}/reviews` (lọc sao, có ảnh) | ✅ | ❌ |
| M33 Trang shop | UC34 | `GET /api/shops/{slug}`, `/home`, `/offers`, `/categories/{id}/products`, `/chat-stats`, `POST/DELETE /api/shops/{id}/follow` | ✅ | ❌ |
| M91 Yêu thích | UC50 | `GET /api/account/wishlist` | ✅ | ❌ |

## 4. Giỏ hàng, thanh toán, voucher (UC35, UC42, UC43, UC51, UC52)

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M40 Giỏ hàng | UC51 | `GET /api/cart`, `POST /cart/items`, `PUT /cart/items/{skuId}`, `DELETE`, `PUT /cart/selection` | ✅ | ✅ (thiếu đổi biến thể, vuốt xoá, chọn theo shop) |
| M41 Thanh toán | UC52 | `POST /api/checkout/quote`, `POST /api/checkout` (Idempotency-Key), `POST /api/account/gift-vouchers/otp` + `/verify` | ✅ | ✅ (COD + phiếu quà tặng OTP; thiếu voucher shop / sàn, ghi chú shop) |
| M42 Chọn mã giảm giá | UC52 | `GET /api/account/vouchers`, quote trả lý do không dùng được | ✅ | ❌ |
| M43 Đặt hàng thành công | UC52 | kết quả `POST /api/checkout` | ✅ | 🟡 |
| M60 Sổ địa chỉ | UC42 | `GET/POST/PUT/DELETE /api/account/addresses`, `POST /{id}/default`, `GET /api/admin-divisions` | ✅ (loại địa chỉ "Công đoàn cơ sở": kiểm tra enum) | ❌ |
| M61 Kho voucher | UC43 | `GET /api/account/vouchers`, `GET /api/account/gift-vouchers` | ✅ | ✅ (một danh sách; thiếu tab) |
| M62 Chi tiết phiếu quà tặng | UC43 | `GET /api/account/gift-vouchers/{id}/history` | ✅ | ❌ |
| M63 Trung tâm voucher | UC35 | `GET /api/vouchers?all=true&q=`, `POST /api/account/vouchers/{id}/claim` | ✅ | ❌ |

## 5. Đơn hàng (UC44–UC49)

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M50 Đơn mua (6 tab) | UC44–UC49 | `GET /api/orders?status=`, `GET /api/returns` | ✅ | ✅ |
| M51 Chi tiết đơn + hành trình | UC44–UC49, UC53 | `GET /api/orders/{code}`, `GET /api/tracking/{trackingNo}` | ✅ | ✅ |
| M52 Huỷ đơn | UC44, UC45 | `POST /api/orders/{code}/cancel`, `/cancel-request`; lý do: `GET /api/orders/cancel-reasons` (app dự phòng bằng hằng khi lỗi) | ✅ | ✅ |
| M53 Yêu cầu trả hàng | UC47, UC49 | `GET /api/orders/{code}/returnable`, `POST /api/orders/{code}/returns`, `POST /api/media/{purpose}` | ✅ | ❌ |
| M54 Đánh giá | UC47 | `POST /api/orders/{code}/items/{itemId}/review` | ✅ | ❌ |
| Mua lại | UC47, UC48 | `POST /api/orders/{code}/buy-again` | ✅ | ✅ |

## 6. Mua hộ, nhận hộ (UC53)

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M70 Chọn người được mua hộ | UC53 | `GET /api/union/me`, `GET /api/union/members?q=` | ✅ | ✅ |
| M71 Thông tin người nhận | UC53 | `GET /api/union/members/{id}/addresses` | ✅ | 🟡 |
| M72 Thanh toán mua hộ | UC53 | checkout + `GET /api/union/members/{id}/gift-vouchers`, OTP tới SĐT đoàn viên | ✅ | ✅ |
| M73 Mua hộ theo danh sách | UC53 | lặp `POST /api/checkout` mỗi đoàn viên (như web `proxyBatch.ts`) | ✅ | ❌ |
| M74 Đơn đã đặt hộ | UC53 | `GET /api/union/orders` | ✅ | ❌ |

## 7. Thông báo, chat, tin tức, landing page

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M65 Thông báo | — | `GET /api/notifications`, `/unread`, `POST /{id}/read`, `/read-all`, `GET/PUT /prefs` | ✅ | ✅ (thiếu nhóm) |
| Đăng ký / huỷ thiết bị push | — | `POST /api/notifications/devices`; huỷ khi đăng xuất | 🟡 thiếu `DELETE` token khi đăng xuất (kiểm tra `auth/logout`) | 🟡 |
| M80–M81 Chat với shop | UC31, UC34 | `GET/POST /api/chat/conversations`, `/messages`, `/read`, `GET /api/chat/unread`; SignalR hub | ✅ | ❌ |
| M85–M86 Tin tức | UC36, UC37 | `GET /api/posts`, `GET /api/posts/{slug}`, `POST /views`, `GET/POST /comments` | ✅ | ❌ |
| M87 Landing page | UC64 (hiển thị) | `GET /api/campaigns/{slug}` | ✅ | ❌ |

## 8. Tab "Tôi" & tiện ích (UC54–UC56)

| Màn | Mã UC | Endpoint | API | App |
|---|---|---|---|---|
| M90 Tôi | — | `GET /api/account/me`, `/membership`, `GET /api/orders` (đếm theo tab), `GET /api/viewed`, `GET /api/account/followed-shops` | ✅ | 🟡 |
| M92 Cài đặt | — | `PUT /api/notifications/prefs`, `POST /api/auth/logout` | ✅ | 🟡 |
| M93 Giới thiệu | UC54 | `GET /api/posts/footer`, `GET /api/cms/{slug}` | ✅ | ❌ |
| M94 Chăm sóc khách hàng | UC55 | `GET /api/help?q=`, `GET /api/cms/{slug}`, `GET /api/site/info` (hotline, Zalo OA), `GET/POST /api/support/chat` | ✅ | ❌ |
| M95 Liên hệ | UC56 | `GET /api/site/info`, `GET/POST /api/site/visits` | ✅ | ❌ |

## 9. Endpoint phải bổ sung vào backend — **đã làm hết (09/12/2026)**, cộng thêm: `GET /api/shops/{slugOrId}` nhận id, `AddressType.Union`

| # | Endpoint | Dùng cho | Ghi chú |
|---|---|---|---|
| B1 | `GET /api/app/config` | M01, M20, timeout phiên, M05 | Tham số hệ thống mới `APP.MIN_VERSION`, `APP.LATEST_VERSION`, `APP.STORE_URL_*`, `APP.FEATURES`, `APP.HOME_BLOCKS`; trả kèm `SECURITY.IDLE_TIMEOUT_MINUTES`, quy tắc mật khẩu, hotline, site key captcha. Không cần đăng nhập |
| B2 | `POST /api/account/consents` | M03 | Ghi `iam.consent_records` cho tài khoản đã có (phiên bản chính sách, IP, user-agent, kênh `app`) |
| B3 | Xem trước kích hoạt (tên đã che + đơn vị) | M06 | Mở rộng bước verify OTP `Activate` để trả tên che / đơn vị (không lộ trước OTP) |
| B4 | Xoá tài khoản bằng OTP | M12 | `POST /api/account/delete` nhận `otpTicket` thay cho mật khẩu |
| B5 | Huỷ token thiết bị khi đăng xuất | M92, mục 7 | `DELETE /api/notifications/devices/{token}` hoặc `auth/logout` nhận `deviceToken` |
| B6 | Tài khoản duyệt app của Apple / Google với OTP cố định | Mục 8 | Tham số `APP.REVIEW_PHONES` + mã cố định, chỉ áp cho số trong danh sách, có nhật ký |
| B7 | `apple-app-site-association`, `assetlinks.json` | Mục 7 universal link | File tĩnh ở web / Nginx |

## 10. Bổ sung 09/12/2026 — khoảng trống app phải đi vòng (Q43–Q45)

| Endpoint | Màn | Ghi chú |
|---|---|---|
| `GET /api/notifications?category=Gift` · `?category=Activity,Wallet` (hoặc lặp `category=`) | M65 | Nhóm `Gift` mới cho thông báo phiếu quà tặng (Q43); nhiều nhóm một lần; nhóm lạ → 400. Thông báo cũ đã gửi dạng `Promotion` không chuyển nhóm |
| `GET /api/orders/counts` | M50 | `{ all, awaitingPayment, processing, shipping, completed, cancelled, returns }` — badge tab |
| `OrderSummaryDto.proxy`, `OrderDetailDto.proxy` = `{ placedByName, forName, placedForMe }` | M50, M51, M74 | Đơn đặt hộ hiện trong "Đơn mua" của đoàn viên được mua hộ, chỉ xem (mọi `actions` = false) — Q44 |
| `OrderDetailDto.giftVoucherPaid`, `giftVoucherRefunded` | M51 | Số thực trừ / hoàn vào phiếu quà tặng (từ giao dịch phiếu) |
| `GET /api/union/orders?status=…&status=…` | M74 | Lọc trạng thái ở server |
| `GET /api/account/gift-vouchers/{id}` | M62 | Một phiếu của chính người gọi + lịch sử; phiếu người khác → 404 |
| `GET /api/orders/cancel-reasons` | M52 | Danh sách lý do huỷ (giống web) |
| `POST /api/checkout/quote`, `/api/checkout` nhận `receiver: { receiverName, phone, provinceCode, wardCode, street }` | M71, M72 | Người nhận nhập tay khi đặt (Q45), kiểm tra như địa chỉ, **không lưu** sổ địa chỉ; có `receiver` thì bỏ qua `addressId` |
| `GET /api/shops/{shopId}/reviews?rating=&withMedia=&page=&pageSize=` | M33 | Đánh giá mọi sản phẩm của shop + tổng hợp sao; không cần đăng nhập |
| `GET /api/search/products?hasFlashSale=true` | M23 | Chỉ SP đang có flash sale chạy (shop hoặc sàn); luôn truy vấn PostgreSQL |
| `GET /api/shops/{shopId}/categories/{id}/products?sort=` | M33 | `Relevance` giữ thứ tự của shop; `Newest`, `BestSelling`, `PriceAsc`, `PriceDesc` |
| `GET /api/vouchers?productId=` | M30 | Voucher sàn + voucher shop áp được cho SP (phạm vi danh mục / sản phẩm kiểm ở server) |
| `GET /api/posts?category=`, `GET /api/posts/categories?kind=` | M85 | Lọc theo chuyên mục; danh sách chuyên mục kèm số bài |
| `GET /api/site` / `/api/site/info` → `latitude`, `longitude` | M95 | Tham số `SITE.MAP_LATITUDE`, `SITE.MAP_LONGITUDE` (trống = không có) |
