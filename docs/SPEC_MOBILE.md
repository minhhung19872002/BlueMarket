# PROMPT CHO CLAUDE CODE — MOBILE APP "Chợ Tết Công đoàn 2027" (iOS/Android)

> File này **bổ sung** cho `docs/SPEC.md` (prompt chính của hệ thống). Lưu thành `docs/SPEC_MOBILE.md` rồi bảo Claude Code: "Đọc docs/SPEC.md và docs/SPEC_MOBILE.md, làm app mobile theo SPEC_MOBILE từ Phase M0".
> Khi hai file mâu thuẫn về **mobile**, file này được ưu tiên. Về nghiệp vụ, API, bảo mật chung thì theo SPEC.md.

---

## 0. VAI TRÒ & MỤC TIÊU

Bạn là senior mobile engineer (React Native/Expo). Xây dựng **app di động chính thức** của Chương trình "Chợ Tết Công đoàn năm 2027" cho **iOS và Android** theo HSMT gói "Dịch vụ thuê và vận hành website" của Tổng Liên đoàn Lao động Việt Nam.

Người dùng app:
- **Đoàn viên / người lao động** (vai trò `MEMBER`): mua sắm, dùng e-gift voucher Công đoàn. Nhiều người ở **vùng sâu, vùng xa, biên giới, người dân tộc thiểu số**: điện thoại Android cấu hình thấp, mạng 3G chập chờn, ít quen dùng app.
- **Cán bộ công đoàn cơ sở** (`UNION_OFFICER`): toàn bộ chức năng của đoàn viên + **mua hộ / nhận hộ** cho đoàn viên (UC53).

App **không** chứa phân hệ quản lý cửa hàng (B), quản trị (A) hay CRM (D) — các phân hệ này chỉ có trên web.

Mục tiêu đo được:
- Chạy mượt trên **Android 8.0 (API 26) trở lên, RAM 2GB**; **iOS 15 trở lên**.
- Mở app lạnh < 3 giây trên máy tầm trung; trang chủ hiển thị được từ cache khi mất mạng.
- Dung lượng cài đặt Android < 40MB.
- Hoàn thành luồng "tìm sản phẩm → thêm giỏ → thanh toán bằng e-gift voucher có OTP" trong ≤ 6 màn hình.

---

## 1. STACK & THƯ VIỆN

| Hạng mục | Lựa chọn |
|---|---|
| Framework | **Expo** (SDK ổn định mới nhất), React Native, TypeScript strict |
| Điều hướng | **expo-router** (file-based), deep link & universal link |
| Gọi API | Client sinh tự động từ OpenAPI của backend bằng **orval** (dùng chung `/src/web/shared` nếu đã có) + axios |
| State server | **TanStack Query** + `persistQueryClient` (AsyncStorage/MMKV) để cache offline |
| State client | **Zustand** (phiên đăng nhập, giỏ hàng tạm, cài đặt) |
| Lưu trữ an toàn | **expo-secure-store** cho access/refresh token; **react-native-mmkv** cho cache thường |
| Form | react-hook-form + zod (dùng chung schema validate với web nếu có thể) |
| UI | **NativeWind** (Tailwind cho RN) + bộ component riêng trong `/mobile/src/components/ui`; icon `lucide-react-native` |
| Danh sách | **@shopify/flash-list** cho mọi danh sách dài |
| Ảnh | **expo-image** (cache đĩa, placeholder blurhash) |
| Camera / QR | **expo-camera** (chụp ảnh tìm kiếm + quét QR/barcode), **expo-image-picker**, **expo-image-manipulator** (nén ảnh trước khi upload) |
| Sinh trắc học | **expo-local-authentication** |
| Thông báo đẩy | **expo-notifications** (FCM cho Android, APNs cho iOS) |
| Realtime chat | **@microsoft/signalr** |
| Captcha khi gửi OTP | Cloudflare Turnstile qua **react-native-webview** (cùng site key với web) |
| Đa ngôn ngữ | **i18next** + react-i18next, mặc định `vi`, chuẩn bị `en` |
| Theo dõi lỗi | **Sentry** (`@sentry/react-native`), tắt gửi dữ liệu cá nhân |
| Build / phát hành | **EAS Build**, **EAS Submit**, **EAS Update** (cập nhật OTA cho bản vá JS) |
| Test | Jest + React Native Testing Library; **Maestro** cho E2E và chụp ảnh màn hình |

Không dùng thư viện native ngoài Expo nếu không bắt buộc (để build được bằng EAS mà không cần eject). Nếu bắt buộc, dùng **development build** + config plugin, ghi rõ lý do trong `docs/mobile/DECISIONS.md`.

---

## 2. CẤU TRÚC THƯ MỤC

```
/src/mobile
  app.config.ts            # cấu hình Expo theo môi trường (dev/staging/prod)
  eas.json
  /app                     # expo-router
    _layout.tsx
    (auth)/                # splash, onboarding, đăng nhập, đăng ký, kích hoạt, quên mật khẩu
    (tabs)/                # Trang chủ, Danh mục, Thông báo, Giỏ hàng, Tôi
    product/[id].tsx
    shop/[id].tsx
    search/ ...
    checkout/ ...
    orders/ ...
    proxy/ ...             # mua hộ (chỉ UNION_OFFICER)
    chat/ ...
    news/ ...
    lp/[slug].tsx          # landing page
    ...
  /src
    /api                   # client sinh từ OpenAPI + interceptor
    /components            # ui/, product/, order/, voucher/ ...
    /features              # logic theo nghiệp vụ (auth, cart, checkout, voucher, chat...)
    /hooks
    /stores                # zustand
    /i18n                  # vi.json, en.json
    /theme                 # màu, font, spacing — lấy từ file brand config
    /utils                 # format tiền VND, ngày dd/MM/yyyy, chuẩn hóa SĐT...
  /assets                  # icon, splash, font, ảnh onboarding
  /e2e                     # Maestro flows
  /docs
```

**Brand config:** tên app, logo, icon, màu chủ đạo, font đặt trong `brand.config.ts` (đọc theo biến môi trường `BRAND`), để cùng codebase build được app cho khách hàng khác sau này. Mặc định brand `chotet-congdoan`.

---

## 3. KẾT NỐI BACKEND

- Mọi dữ liệu lấy qua REST API `/api/v1` của backend trong SPEC.md. Realtime qua SignalR hub (chat, thông báo, cập nhật trạng thái đơn).
- **Bước đầu tiên ở Phase M0:** đọc OpenAPI (Swagger) của backend, lập `docs/mobile/API_MAPPING.md`: `| Màn hình | Mã UC | Endpoint cần dùng | Đã có? |`. Endpoint nào còn thiếu → liệt kê và **bổ sung vào backend** (theo kiến trúc trong SPEC.md), không tự chế API riêng cho mobile.
- Trong lúc backend chưa xong: dùng **MSW (mock service worker for RN)** hoặc mock server dựa trên OpenAPI để làm giao diện trước; bật/tắt mock bằng biến môi trường `EXPO_PUBLIC_USE_MOCK`.
- Interceptor:
  - Gắn `Authorization: Bearer`, `Accept-Language: vi`, header `X-App-Version`, `X-Platform`, `X-Device-Id`.
  - 401 → tự gọi refresh token một lần (có khóa chống gọi song song) → thất bại thì về màn đăng nhập.
  - Lỗi `ProblemDetails` → hiển thị thông báo tiếng Việt từ server; lỗi mạng → thông báo "Không có kết nối mạng" + nút Thử lại.
  - Mọi request tạo đơn/thanh toán gửi `Idempotency-Key`.
- API cấu hình app `GET /api/v1/app/config` trả về: phiên bản tối thiểu (bắt buộc cập nhật), phiên bản khuyến nghị, chính sách timeout phiên, thông tin hotline, bật/tắt tính năng (feature flag: tìm theo ảnh, chat, flash sale...). App gọi khi khởi động.

---

## 4. ĐẶC TẢ MÀN HÌNH THEO USE-CASE

> Giữ đúng mã UC của HSMT. Ở build `demo`, góc màn hình hiển thị nhãn nhỏ mã UC (ẩn ở build `production`) để chụp ảnh đối chiếu.

### 4.1 Khởi động & tài khoản (UC39, UC40, UC41)

**M01 – Splash:** logo + tên chương trình; gọi `app/config`; kiểm tra phiên bản → nếu thấp hơn bản tối thiểu, hiện màn **Bắt buộc cập nhật** (nút mở App Store / CH Play); nếu có EAS Update thì tải ngầm.

**M02 – Giới thiệu lần đầu (onboarding):** 3 trang ngắn (Chợ Tết là gì, cách dùng phiếu quà tặng, mua hộ cho người thân/đồng nghiệp). Có nút Bỏ qua. Chỉ hiện lần đầu.

**M03 – Đồng ý xử lý dữ liệu cá nhân:** nội dung chính sách (lấy từ API bài viết chân trang), checkbox đồng ý → ghi nhận lên server (theo Nghị định 13/2023). Chưa đồng ý thì không vào được app.

**M04 – Đăng nhập (UC39):**
- Tab 1 – **Mật khẩu:** SĐT/email/mã đoàn viên + mật khẩu, hiện/ẩn mật khẩu, "Quên mật khẩu?".
- Tab 2 – **Mã OTP:** nhập SĐT → captcha (Turnstile) → gửi OTP → màn M07.
- Nếu đã bật sinh trắc học: nút "Đăng nhập bằng vân tay/Face ID" (mở khóa refresh token lưu trong SecureStore).
- Hiển thị cảnh báo từ server: "Còn x lần thử", "Tài khoản bị khóa đến hh:mm", "Mật khẩu đã hết hạn" → chuyển M09.
- Link "Chưa có tài khoản? Đăng ký".

**M05 – Đăng ký (UC40):** họ tên, SĐT, email (không bắt buộc), mật khẩu + nhập lại (hiển thị quy tắc mật khẩu lấy từ chính sách server, đánh dấu xanh khi đạt từng điều kiện), **đơn vị công đoàn cơ sở** (chọn theo cây: tỉnh/ngành → công đoàn cơ sở, có ô tìm kiếm), tỉnh/xã → captcha → OTP → tạo tài khoản.
- Nếu server báo SĐT đã có trong danh sách import → chuyển sang **M06 Kích hoạt tài khoản**.

**M06 – Kích hoạt tài khoản đã được tạo sẵn:** hiển thị họ tên đã che một phần (VD "Nguyễn V*** A") và đơn vị công đoàn để người dùng xác nhận đúng mình → OTP → đặt mật khẩu → vào app.

**M07 – Nhập OTP (dùng chung):** 6 ô số, tự đọc OTP từ SMS (Android: SMS Retriever/`autoComplete="sms-otp"`; iOS: `textContentType="oneTimeCode"`), đếm ngược gửi lại (60 giây), báo số lần nhập sai còn lại, báo hết hạn. Hiển thị SĐT đã che ("09** *** 123").

**M08 – Quên mật khẩu (UC40):** SĐT → captcha → OTP → đặt mật khẩu mới.

**M09 – Bắt buộc đổi mật khẩu:** khi đăng nhập lần đầu bằng mật khẩu mặc định hoặc mật khẩu hết hạn (ATTT cấp độ 2 – mục 1.3). Không thoát được ra màn khác cho tới khi đổi xong.

**M10 – Bật đăng nhập sinh trắc học:** hỏi sau lần đăng nhập thành công đầu tiên; bật/tắt lại trong Cài đặt.

**M11 – Thông tin tài khoản (UC41):** xem; sửa họ tên, email, ngày sinh, giới tính; **chọn ảnh đại diện** (chụp/chọn thư viện → crop vuông → nén ≤ 300KB → upload); **đổi mật khẩu** (mật khẩu cũ + mới theo chính sách). SĐT và đơn vị công đoàn chỉ xem (muốn đổi phải liên hệ CSKH).

**M12 – Xóa tài khoản:** **bắt buộc theo quy định App Store / Google Play.** Màn giải thích hậu quả → xác nhận bằng OTP → gửi yêu cầu xóa lên server (server xử lý theo quy định lưu trữ, không xóa đơn hàng đã phát sinh mà ẩn danh hóa).

**Timeout phiên (ATTT 2.1):** theo số phút server trả về; app ở nền quá thời gian hoặc không thao tác quá thời gian → khi quay lại hiện thông báo "Phiên làm việc đã hết hạn" và yêu cầu đăng nhập lại (hoặc xác thực sinh trắc học nếu đã bật).

### 4.2 Thanh điều hướng chính (tabs)

`Trang chủ` · `Danh mục` · `Thông báo` (badge số chưa đọc) · `Giỏ hàng` (badge số món) · `Tôi`

### 4.3 Trang chủ (UC28, UC30, UC35, UC37, UC38, UC59)

**M20 – Trang chủ**, thứ tự khối (thứ tự và bật/tắt khối lấy từ API cấu hình trang chủ):
1. Thanh tìm kiếm cố định ở đầu + nút **camera** (tìm theo ảnh) + nút **quét QR**.
2. **Banner** (UC38): slider tự chạy, bấm mở bài viết / sản phẩm / landing page.
3. **Thẻ phiếu quà tặng Công đoàn** của tôi: số dư/mệnh giá còn lại, hạn dùng, nút "Dùng ngay". Ẩn nếu không có.
4. **Danh mục** (UC28): lưới icon 2 hàng cuộn ngang.
5. **Flash Sale** (UC59): đồng hồ đếm ngược đến hết khung giờ, danh sách sản phẩm cuộn ngang, thanh "Đã bán x%"; bấm "Xem tất cả" → M21.
6. **Voucher** (UC35): vài voucher nổi bật, nút "Lấy mã".
7. **Sản phẩm nổi bật** (UC30).
8. **Bài viết nổi bật** (UC37).
9. **Gợi ý hôm nay**: lưới sản phẩm 2 cột cuộn vô hạn.
- Kéo xuống để làm mới. Mất mạng → hiển thị dữ liệu cache + dải thông báo "Đang hiển thị dữ liệu đã lưu".

**M21 – Flash Sale:** tab theo khung giờ (đang diễn ra / sắp diễn ra), danh sách sản phẩm với giá flash, % giảm, số lượng còn; sản phẩm "sắp diễn ra" có nút "Nhắc tôi" (đặt local notification).

### 4.4 Danh mục & tìm kiếm (UC28, UC29)

**M22 – Danh mục (tab):** cột trái danh mục cấp 1, cột phải danh mục con dạng lưới icon.

**M23 – Danh sách sản phẩm theo danh mục / kết quả tìm kiếm:**
- Thanh sắp xếp (UC29): **Liên quan · Mới nhất · Bán chạy · Giá ↑ · Giá ↓**.
- Bộ lọc (bottom sheet): khoảng giá, thương hiệu, xuất xứ (cờ "Hàng Việt Nam"), đánh giá từ x sao, tỉnh/thành của shop, có voucher, có flash sale.
- Chuyển hiển thị lưới 2 cột / danh sách.
- Cuộn vô hạn (FlashList), skeleton khi tải.

**M24 – Tìm kiếm bằng chữ:** gợi ý tự động khi gõ (debounce 300ms), tìm không dấu, **lịch sử tìm kiếm** (lưu máy, xóa được), **từ khóa phổ biến** (từ server). Hỗ trợ nhập giọng nói của bàn phím hệ thống.

**M25 – Tìm kiếm theo ảnh (UC29):** mở camera hoặc chọn ảnh từ thư viện → cho người dùng **khoanh vùng (crop)** đối tượng → nén ảnh (cạnh dài ≤ 1024px, JPEG 80%) → gửi API → hiển thị kết quả như M23 (kèm ảnh đã gửi ở đầu). Xin quyền camera/thư viện đúng lúc dùng, có giải thích bằng tiếng Việt.

**M26 – Quét QR / barcode:** quét QR sản phẩm (sinh từ UC09) hoặc barcode → mở chi tiết sản phẩm; QR không hợp lệ → thông báo. Bật đèn flash.

### 4.5 Sản phẩm & shop (UC31, UC32, UC33, UC34, UC50)

**M30 – Chi tiết sản phẩm (UC31):**
- Gallery ảnh/video vuốt ngang, phóng to khi chạm, chỉ số trang.
- Tên, giá ưu đãi Chợ Tết, giá niêm yết gạch ngang, % giảm, nhãn Flash Sale (đếm ngược) nếu có, đã bán, đánh giá trung bình.
- Nút ♥ **Thêm vào / bỏ yêu thích** (UC50).
- Voucher áp dụng được cho sản phẩm.
- **Chọn thuộc tính** (màu/size) → bottom sheet M31.
- Thông tin vận chuyển: phí dự kiến tới địa chỉ mặc định, thời gian dự kiến.
- Khối shop: avatar, tên, tỉnh, nút **Xem shop** (M33), **Chat** (M80).
- Mô tả (HTML render an toàn, thu gọn/mở rộng), thông số, chính sách bảo hành.
- **Đánh giá** (UC31): tóm tắt sao + 3 đánh giá mới nhất, "Xem tất cả" → M32.
- **Sản phẩm khác của shop** (UC33), **Sản phẩm liên quan** (UC32): cuộn ngang.
- Thanh dưới cố định: **Chat**, **Thêm vào giỏ**, **Mua ngay**.
- Nút chia sẻ (share sheet, link dạng universal link).

**M31 – Bottom sheet chọn thuộc tính:** ảnh biến thể, giá & tồn kho theo biến thể đã chọn, chip màu/size (chip hết hàng bị mờ), chọn số lượng (giới hạn theo tồn và giới hạn mua/người), nút xác nhận theo ngữ cảnh (Thêm vào giỏ / Mua ngay).

**M32 – Tất cả đánh giá:** lọc theo số sao, "Có hình ảnh"; mỗi đánh giá: avatar, tên (che bớt), sao, biến thể đã mua, nội dung, ảnh (xem phóng to), phản hồi của shop.

**M33 – Trang shop (UC34):** ảnh đầu trang, avatar, tên, số người theo dõi, số sản phẩm, đánh giá shop, tỷ lệ phản hồi chat, ngày tham gia; nút **Theo dõi / Đang theo dõi**, **Chat**; tab: **Shop** (sản phẩm nổi bật + voucher của shop) · **Sản phẩm** (lọc/sắp xếp, danh mục riêng của shop) · **Đánh giá** · **Giới thiệu** (nội dung giới thiệu + shop liên kết).

### 4.6 Giỏ hàng & mua hàng (UC51, UC52, UC43)

**M40 – Giỏ hàng (UC51, tab):**
- Nhóm theo shop, checkbox chọn theo shop / từng sản phẩm / chọn tất cả.
- Mỗi dòng: ảnh, tên, biến thể (bấm đổi biến thể), giá, tăng/giảm số lượng, xóa (vuốt trái).
- Cảnh báo: hết hàng, đổi giá, vượt giới hạn mua, flash sale đã kết thúc.
- Nút **Xem shop** ở đầu mỗi nhóm.
- Thanh dưới: tổng tiền các mục đã chọn, nút **Mua hàng (n)**.
- Giỏ hàng lưu trên server, đồng bộ với web; khi chưa đăng nhập lưu tạm trên máy và gộp lên server sau khi đăng nhập.

**M41 – Thanh toán (UC52):**
1. **Địa chỉ nhận hàng**: địa chỉ mặc định; bấm để **chọn / thay đổi** (M60).
2. Danh sách sản phẩm **tách theo shop**; mỗi shop: phí vận chuyển, **thời gian dự kiến gửi hàng/nhận hàng**, ghi chú cho shop, voucher của shop.
3. **Voucher của sàn**: chọn / **tìm kiếm mã giảm giá** (M42).
4. **Phiếu quà tặng Công đoàn (e-gift voucher)**: chọn phiếu từ kho, hiển thị số tiền được trừ và số dư còn lại sau thanh toán.
5. **Phương thức thanh toán** cho phần còn lại (nếu có): Thanh toán khi nhận hàng (COD) / các phương thức server cho phép.
6. Bảng tổng: tiền hàng, phí vận chuyển, giảm giá shop, giảm giá sàn, trừ phiếu quà tặng, **Tổng thanh toán**.
7. Nút **Đặt hàng** → nếu có dùng phiếu quà tặng: **xác thực OTP** (M07, gửi về SĐT chủ phiếu) → gọi API tạo đơn với `Idempotency-Key` → M43.
- Trước khi đặt, gọi API kiểm tra lại giá/tồn/voucher; có thay đổi thì hiện hộp thoại so sánh và cho người dùng xác nhận.

**M42 – Chọn mã giảm giá:** ô nhập mã thủ công + nút Áp dụng; danh sách voucher khả dụng (sáng) và không khả dụng (mờ, ghi lý do: "Đơn tối thiểu 200.000đ"...); hiển thị điều kiện, hạn dùng.

**M43 – Đặt hàng thành công:** mã đơn (mỗi shop một đơn), số tiền, thời gian dự kiến, nút **Xem đơn hàng**, **Tiếp tục mua sắm**. Thất bại → màn lỗi rõ lý do + thử lại (không tạo đơn trùng nhờ idempotency).

### 4.7 Đơn hàng (UC44–UC49)

**M50 – Đơn mua:** tab cuộn ngang, mỗi tab có badge số lượng:
`Chờ xác nhận (UC44)` · `Chờ lấy hàng (UC45)` · `Đang giao (UC46)` · `Đã giao (UC47)` · `Đã hủy (UC48)` · `Trả hàng (UC49)`
- Mỗi thẻ đơn: tên shop (bấm → trang shop = **Xem thông tin shop**), sản phẩm đầu tiên + "và n sản phẩm khác", tổng tiền, trạng thái, nút hành động theo tab:
  - Chờ xác nhận / Chờ lấy hàng: **Hủy đơn**, Liên hệ shop.
  - Đang giao: **Đã nhận được hàng**.
  - Đã giao: **Đánh giá**, **Mua lại**, **Yêu cầu trả hàng** (còn hạn).
  - Đã hủy: **Mua lại**, xem lý do hủy.
  - Trả hàng: xem tiến trình.
- Với đơn đặt hộ (UC53): nhãn "Đặt hộ bởi …" / "Đặt hộ cho …".

**M51 – Chi tiết đơn hàng:** trạng thái + **dòng thời gian hành trình** (UC53 "theo dõi hành trình"), mã vận đơn (copy), địa chỉ nhận, người nhận (nếu nhận hộ), danh sách sản phẩm, chi tiết thanh toán (gồm số tiền trừ phiếu quà tặng), mã đơn, thời gian đặt/thanh toán/giao; nút theo trạng thái như M50 + **Chat với shop**.

**M52 – Hủy đơn:** chọn lý do (danh sách từ server) + ghi chú → xác nhận. Thông báo phiếu quà tặng/voucher sẽ được hoàn.

**M53 – Yêu cầu trả hàng:** chọn sản phẩm + số lượng, lý do, mô tả, **ảnh/video minh chứng** (tối đa 6, nén trước khi tải), phương án (trả hàng hoàn tiền / chỉ hoàn tiền) → gửi. Xem tiến trình xử lý ở tab Trả hàng.

**M54 – Đánh giá sản phẩm:** mỗi sản phẩm trong đơn: chọn sao, nội dung (gợi ý nhanh: "Chất lượng tốt", "Giao nhanh"…), ảnh/video, tùy chọn ẩn tên.

**Mua lại:** thêm toàn bộ sản phẩm của đơn vào giỏ (bỏ qua món hết hàng, báo lại) → mở giỏ hàng.

### 4.8 Mua hàng hộ, nhận hàng hộ (UC53 — chỉ hiện với `UNION_OFFICER`)

Lối vào: tab **Tôi** → "Mua hộ cho đoàn viên", và trên màn thanh toán có công tắc "Đặt hộ cho người khác".

**M70 – Chọn người được mua hộ:** tìm đoàn viên **thuộc đơn vị công đoàn mình quản lý** theo tên / SĐT / mã đoàn viên (kết quả hiển thị tên, SĐT đã che, đơn vị, trạng thái tài khoản, có phiếu quà tặng hay không); danh sách "Người đã mua hộ gần đây".

**M71 – Thông tin mua hộ / nhận hộ:** người được mua hộ (đã chọn), **người nhận hàng** (mặc định là đoàn viên đó; cho phép **thay đổi**: nhận tại công đoàn cơ sở, hoặc người khác — họ tên, SĐT, địa chỉ). Lưu lại để dùng lần sau.

**M72 – Thanh toán mua hộ:** giống M41, nhưng:
- Phiếu quà tặng lấy từ kho của **người được mua hộ**.
- OTP gửi tới **SĐT của người được mua hộ**; màn M07 ghi rõ "Mã OTP đã gửi đến số của [tên đoàn viên], vui lòng nhờ họ đọc mã".
- Màn xác nhận hiển thị rõ: người đặt, người được mua hộ, người nhận.

**M73 – Mua hộ theo danh sách (nhiều đoàn viên):** chọn nhiều đoàn viên → chọn cùng một bộ sản phẩm hoặc từng người một → tạo đơn lần lượt, mỗi người một đơn và một OTP; màn tiến trình: đã xong / chờ OTP / lỗi; có thể lưu nháp và quay lại sau.

**M74 – Đơn đã đặt hộ:** danh sách đơn tôi đã đặt hộ, lọc theo đoàn viên, trạng thái; xem chi tiết = M51.

### 4.9 Ví voucher & phiếu quà tặng (UC35, UC43)

**M60 – Sổ địa chỉ (UC42):** danh sách, **thêm mới / sửa / xóa**, **đặt làm mặc định**; form: họ tên, SĐT, tỉnh → xã/phường (danh mục hành chính 2 cấp), địa chỉ chi tiết, loại (Nhà riêng / Cơ quan / Công đoàn cơ sở); nút "Dùng vị trí hiện tại" (expo-location) để gợi ý tỉnh/xã — tùy chọn.

**M61 – Kho voucher (UC43):** tab **Phiếu quà tặng Công đoàn** · **Voucher sàn** · **Voucher shop** · **Đã dùng/Hết hạn**. Mỗi voucher: giá trị, điều kiện, **thời gian còn lại** (đếm ngược khi < 24 giờ), nút **Dùng ngay** (mở danh sách sản phẩm áp dụng).

**M62 – Chi tiết phiếu quà tặng Công đoàn:** mệnh giá, số dư, hạn dùng, phạm vi áp dụng (shop/danh mục), **lịch sử sử dụng** (đơn hàng, số tiền trừ, hoàn lại), mã phiếu (che bớt, giữ để xem đầy đủ), hướng dẫn sử dụng.

**M63 – Trung tâm voucher (UC35):** danh sách voucher có thể lấy, tìm kiếm, lọc; **Lấy mã** (chuyển thành "Đã lưu"), xem hạn, **Mua ngay**.

### 4.10 Thông báo, chat, tin tức

**M65 – Thông báo (tab):** nhóm: Đơn hàng · Khuyến mãi · Phiếu quà tặng · Hệ thống; đánh dấu đã đọc / đọc tất cả; bấm mở đúng màn (deep link). Push notification khi app đóng: trạng thái đơn, tin nhắn chat, phiếu quà tặng mới, flash sale sắp bắt đầu (nếu người dùng bật nhắc).

**M80 – Danh sách hội thoại:** các shop đã chat, tin cuối, thời gian, số chưa đọc.
**M81 – Màn chat:** gửi văn bản, ảnh (nén), **thẻ sản phẩm**, **thẻ đơn hàng**; trạng thái đã gửi/đã xem; tải tin cũ khi cuộn lên; kết nối SignalR, tự kết nối lại khi mạng chập chờn, tin gửi lỗi có nút gửi lại.

**M85 – Tin tức (UC36):** danh sách (ảnh, tiêu đề, tác giả, thời gian đăng, lượt xem, số bình luận), lọc theo chuyên mục; **Bài viết nổi bật** (UC37) ở đầu.
**M86 – Chi tiết bài viết (UC36):** nội dung HTML, tác giả, thời gian, lượt xem, **danh sách bình luận**, **viết bình luận** (phải đăng nhập), sản phẩm gắn kèm (bài viết hàng hóa).

**M87 – Landing page `lp/[slug]`:** render các khối JSON của landing page (banner, lưới sản phẩm, voucher, flash sale, văn bản, ảnh, nút CTA) bằng component native — cùng định dạng JSON với web (UC64).

### 4.11 Tab "Tôi" & tiện ích (UC54, UC55, UC56)

**M90 – Tôi:** avatar, tên, đơn vị công đoàn, hạng khách hàng; lối tắt **Đơn mua** (6 trạng thái với badge); Phiếu quà tặng & voucher; Sản phẩm yêu thích (UC50); Shop đang theo dõi; Đã xem gần đây; Sổ địa chỉ; Mua hộ cho đoàn viên (chỉ cán bộ CĐ); Trung tâm trợ giúp; Cài đặt; Đăng xuất.

**M91 – Sản phẩm yêu thích (UC50):** lưới sản phẩm, xem chi tiết, **bỏ yêu thích**.

**M92 – Cài đặt:** đăng nhập sinh trắc học, nhận thông báo theo nhóm, ngôn ngữ, **chế độ tiết kiệm dữ liệu** (ảnh chất lượng thấp, không tự phát video), cỡ chữ lớn, xóa bộ nhớ đệm, phiên bản app, chính sách, **xóa tài khoản** (M12), đăng xuất (thu hồi token trên server, xóa SecureStore).

**M93 – Giới thiệu (UC54):** thông tin giới thiệu chương trình, thông tin tuyển dụng, chính sách bảo mật.

**M94 – Chăm sóc khách hàng (UC55):** trung tâm trợ giúp (FAQ có tìm kiếm), hướng dẫn mua hàng, hướng dẫn bán hàng, chính sách đổi trả, thanh toán, bảo hành, quyền riêng tư, điều khoản dịch vụ; nút **Gọi hotline** (mở trình gọi điện), **Chat với CSKH**, **Zalo OA** (mở link).

**M95 – Liên hệ (UC56):** địa chỉ (mở bản đồ), số điện thoại (gọi), email (mở mail), **số lượt truy cập**.

---

## 5. TRẢI NGHIỆM CHO NGƯỜI DÙNG VÙNG SÂU, VÙNG XA

- **Chữ to, nút to:** vùng chạm tối thiểu 48×48dp; cỡ chữ cơ bản 16; tôn trọng cài đặt cỡ chữ hệ thống (không vỡ giao diện ở mức 130%).
- Ngôn ngữ đơn giản, tránh thuật ngữ tiếng Anh ("Giỏ hàng" chứ không "Cart"); icon luôn có chữ đi kèm.
- **Hướng dẫn nhanh** (coach mark) lần đầu vào trang chủ, chi tiết sản phẩm, thanh toán.
- **Mạng yếu:** cache trang chủ/danh mục/giỏ hàng/đơn hàng; ảnh tải theo kích thước màn hình (dùng biến thể ảnh thumb/medium của server); retry tự động có backoff; mọi màn có trạng thái tải, rỗng, lỗi, mất mạng.
- **Chế độ tiết kiệm dữ liệu** (M92).
- Máy yếu: tránh animation nặng, dùng FlashList, ảnh không vượt kích thước hiển thị, đo bằng Flipper/Perf Monitor.
- Hỗ trợ trình đọc màn hình (accessibilityLabel tiếng Việt cho các nút chính).

---

## 6. BẢO MẬT TRÊN MOBILE (bám ATTT cấp độ 2 trong SPEC.md)

- Token chỉ lưu trong **SecureStore** (Keychain/Keystore); không lưu mật khẩu.
- Chỉ gọi API qua **HTTPS**; Android `usesCleartextTraffic=false`; iOS ATS bật.
- Tùy chọn **SSL pinning** (bật cho bản production qua config plugin) — ghi rõ cách xoay vòng chứng chỉ trong tài liệu.
- Không ghi log dữ liệu cá nhân (SĐT, OTP, token) ra console/Sentry; lọc trường nhạy cảm trong `beforeSend` của Sentry.
- Màn OTP và màn chi tiết phiếu quà tặng: chặn chụp màn hình trên Android (`FLAG_SECURE`) — cấu hình được.
- Cảnh báo (không chặn) khi máy đã root/jailbreak.
- Timeout phiên, khóa đăng nhập sai, bắt đổi mật khẩu: theo chính sách server (mục 4.1).
- Không chứa API key/secret trong mã nguồn app; chỉ có các giá trị công khai (site key captcha, Sentry DSN) qua biến môi trường `EXPO_PUBLIC_*`.
- Deep link: chỉ chấp nhận đường dẫn thuộc whitelist; không tự động thực hiện hành động có thay đổi dữ liệu từ deep link (chỉ mở màn hình).

---

## 7. DEEP LINK & THÔNG BÁO ĐẨY

- Scheme: `chotetcongdoan://`; universal link / app link: `https://<domain>/...` (cấu hình `apple-app-site-association` và `assetlinks.json` — thêm file này vào web/Nginx của backend).
- Ánh xạ: `/product/{id}`, `/shop/{id}`, `/order/{id}`, `/voucher/{id}`, `/news/{slug}`, `/lp/{slug}`, `/flash-sale`, `/chat/{conversationId}`.
- Push: app đăng ký device token sau khi đăng nhập → gửi lên `POST /api/v1/devices` (token, nền tảng, phiên bản app); xóa khi đăng xuất. Payload chứa `type` + `deeplink`. Bổ sung API/bảng `Device` trong backend nếu chưa có.
- Kênh thông báo Android: Đơn hàng, Tin nhắn, Khuyến mãi, Hệ thống (người dùng tắt từng kênh được).

---

## 8. MÔI TRƯỜNG, BUILD & PHÁT HÀNH

- 3 profile EAS: `development` (development build, mock bật được), `staging` (API staging, build `demo` có nhãn mã UC), `production`.
- Định danh: Android `vn.com.bluestar.chotetcongdoan`, iOS bundle id `vn.com.bluestar.chotetcongdoan` — đọc từ brand config để đổi được.
- Tên hiển thị: **"Chợ Tết Công đoàn"**. Icon, adaptive icon Android, splash: tạo bản placeholder đúng kích thước trong `/assets`, ghi chú để thay bằng thiết kế chính thức.
- Phiên bản: `version` theo SemVer, `buildNumber`/`versionCode` tự tăng bằng EAS (`autoIncrement`).
- **EAS Update** cho bản vá giao diện/logic JS; thay đổi native thì phát hành bản mới qua store.
- Tài liệu `docs/mobile/PHAT_HANH.md`:
  - Chuẩn bị tài khoản Apple Developer (tổ chức) và Google Play Console — **tài khoản đứng tên ai (Bluestar hay TLĐ) là quyết định kinh doanh: ghi `TODO-CONFIRM`**.
  - Nội dung cần cho store: mô tả, từ khóa, ảnh chụp màn hình các kích thước, chính sách quyền riêng tư (URL), **App Privacy (iOS)** và **Data safety (Google Play)** — liệt kê dữ liệu thu thập: SĐT, họ tên, địa chỉ, ảnh, lịch sử mua hàng, mục đích sử dụng.
  - **Privacy manifest iOS** (`PrivacyInfo.xcprivacy`) khai báo API nhạy cảm.
  - Chuỗi giải thích quyền (tiếng Việt): camera, thư viện ảnh, thông báo, vị trí (nếu dùng), Face ID.
  - Tài khoản demo cho bộ phận duyệt app của Apple/Google (với OTP cố định chỉ dành cho tài khoản này, cấu hình trên server).
  - Thời gian duyệt store có thể mất vài ngày → kế hoạch nộp sớm trước tháng cao điểm Tết.
- Android: target SDK theo yêu cầu hiện hành của Google Play; xuất **AAB** cho store và **APK** cho demo/cài thử.

---

## 9. KIỂM THỬ & CHỤP ẢNH MINH HỌA

- **Unit test** (Jest + RNTL): định dạng tiền/ngày/SĐT, tính tổng tiền thanh toán, logic giỏ hàng, máy trạng thái đơn hiển thị nút đúng, xử lý refresh token.
- **E2E (Maestro)** trong `/e2e`, chạy được trên Android emulator và iOS simulator:
  1. Đăng ký → OTP (server staging có OTP cố định cho số test) → vào trang chủ.
  2. Kích hoạt tài khoản đã import.
  3. Tìm sản phẩm → chọn thuộc tính → thêm giỏ → thanh toán bằng phiếu quà tặng + OTP → thấy đơn ở "Chờ xác nhận".
  4. Hủy đơn → phiếu quà tặng được hoàn.
  5. Cán bộ công đoàn mua hộ một đoàn viên → OTP → đơn hiển thị nhãn "Đặt hộ".
  6. Chat với shop.
  7. Đăng xuất / timeout phiên.
- **Chụp ảnh minh họa cho hồ sơ dự thầu:** bộ flow Maestro `e2e/screenshots/*.yaml` dùng dữ liệu seed, đi qua **mọi màn có mã UC** (UC28–UC56 + các màn đăng nhập/OTP/đổi mật khẩu/timeout liên quan ATTT), gọi `takeScreenshot`, lưu `screenshots/mobile/<android|ios>/UCxx_<ten-khong-dau>_<buoc>.png`. Sinh `screenshots/mobile/INDEX.md` dạng bảng `Mã UC | Tên chức năng (đúng như HSMT) | Ảnh Android | Ảnh iOS`. Chạy bằng một lệnh: `npm run screenshots:android` / `npm run screenshots:ios`.
- Kiểm tra thủ công trên ít nhất: 1 máy Android RAM 2GB, 1 máy Android tầm trung, 1 iPhone đời cũ hỗ trợ iOS 15.

---

## 10. KẾ HOẠCH THEO PHASE (song song với backend)

| Phase | Nội dung | Điều kiện hoàn thành | Phụ thuộc backend |
|---|---|---|---|
| M0 | Khảo sát OpenAPI, `API_MAPPING.md`, khung dự án Expo, brand config, design system (màu, chữ, nút, ô nhập, thẻ sản phẩm, bottom sheet, skeleton, trạng thái rỗng/lỗi), mock server | Chạy app trên emulator, xem được thư viện component | Không (dùng mock) |
| M1 | Tài khoản: M01–M12, timeout phiên, sinh trắc học | Đăng ký/đăng nhập/OTP/kích hoạt chạy với backend thật | Phase 1 backend |
| M2 | Trang chủ, danh mục, tìm kiếm chữ/ảnh/QR, chi tiết sản phẩm, shop, yêu thích, Flash Sale | Duyệt và tìm sản phẩm đầy đủ | Phase 2–3 backend |
| M3 | Giỏ hàng, địa chỉ, thanh toán, voucher, phiếu quà tặng + OTP | Đặt hàng thành công bằng phiếu quà tặng | Phase 3, 5 backend |
| M4 | Đơn hàng 6 trạng thái, chi tiết, hủy, trả hàng, đánh giá, mua lại | Hết vòng đời đơn hàng | Phase 4 backend |
| M5 | Mua hộ/nhận hộ (UC53), chat, thông báo đẩy, tin tức, landing page, tiện ích | Toàn bộ UC28–UC56 có màn hình | Phase 5–6 backend |
| M6 | Tối ưu hiệu năng & mạng yếu, bảo mật, E2E, **script chụp ảnh**, build AAB/APK/IPA staging, tài liệu phát hành | Đạt mục tiêu ở mục 0; có bộ ảnh minh họa đủ UC | — |

**Ưu tiên cho hồ sơ dự thầu:** nếu thời gian gấp, làm M0 → M2 → M3 trước với mock/seed để có ảnh minh họa các màn chính sớm nhất; các phần còn lại hoàn thiện sau.

Sau mỗi phase: chạy test, cập nhật `docs/mobile/PROGRESS.md` (màn/UC nào xong, ảnh chụp mới nhất), commit theo Conventional Commits (`feat(mobile): ...`), báo tôi kết quả.

---

## 11. QUY ƯỚC

- TypeScript strict, ESLint + Prettier, không `any` (trừ code sinh tự động).
- Mọi chuỗi hiển thị nằm trong file i18n `vi.json`, không viết cứng trong component.
- Tiền: `150.000 ₫`; ngày: `dd/MM/yyyy`, giờ `HH:mm`; SĐT hiển thị `0912 345 678`, khi che `0912 *** 678`.
- Component trình bày tách khỏi logic (hook trong `/features`).
- Không tạo API riêng cho mobile ngoài kiến trúc backend; thiếu gì thì bổ sung đúng chỗ trong backend và ghi lại.
- Điểm nghiệp vụ chưa rõ (đặc biệt phiếu quà tặng, mua hộ, tài khoản store): chọn phương án hợp lý, ghi `// TODO-CONFIRM: ...` và thêm vào `docs/QUESTIONS.md`, không dừng lại hỏi trừ khi ảnh hưởng kiến trúc.

---

**Bắt đầu với Phase M0.**
