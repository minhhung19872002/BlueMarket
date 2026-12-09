# 10 — Kịch bản trình diễn "Chợ Tết Công đoàn 2027" (30 phút)

Đi một vòng trọn theo Chương V HSMT trên môi trường demo **https://bluemarket.bluestar.com.vn** (`SITE.MODE = demo`:
góc mỗi màn hình hiện mã UC, cổng thanh toán và hãng vận chuyển giả lập, SMS gửi qua nhà cung cấp đang cấu hình).
Thứ tự: **TLĐ phát hành phiếu quà tặng → đoàn viên kích hoạt và mua bằng phiếu + OTP → cửa hàng xử lý → cán bộ công
đoàn mua hộ → quản trị: import, an toàn thông tin cấp độ 2, nhật ký → app di động**. Mỗi bước ghi đường dẫn, việc
bấm và điều cần chỉ cho người xem.

| Phân hệ | Đường dẫn |
|---|---|
| Sàn (đoàn viên, cán bộ công đoàn) | `https://bluemarket.bluestar.com.vn/` |
| Kênh Người Bán (cửa hàng) | `https://bluemarket.bluestar.com.vn/seller/` |
| Quản trị (TLĐ, vận hành, CRM) | `https://bluemarket.bluestar.com.vn/admin/` |

> **Tài khoản và mật khẩu:** dùng **tài khoản demo trong `seed-accounts.txt` trên VM** (thư mục ứng dụng BlueMarket,
> quyền 600, sinh lại sau mỗi lần nạp lại dữ liệu mẫu). Không ghi mật khẩu vào tài liệu, slide hay tin nhắn. Trong
> tài liệu này tài khoản được gọi theo vai: **QTHT** (`admin`), **đoàn viên A** (người mua mẫu `0900000001`),
> **chủ shop** (`0900000101`), **cán bộ công đoàn** (CBCĐ), **đoàn viên được mua hộ**.

## 0. Chuẩn bị (15 phút, trước buổi)

| Việc | Ở đâu | Ghi chú |
|---|---|---|
| Lấy tài khoản demo | VM: `seed-accounts.txt` | Nếu mật khẩu `admin` đã đổi sau lần nạp đầu thì dùng mật khẩu hiện hành |
| Mở **bốn cửa sổ trình duyệt tách biệt** (bốn hồ sơ Chrome hoặc thường / ẩn danh / trình duyệt khác) | | Ba phân hệ chung một tên miền và **chung cookie đăng nhập**: hai vai trong một cửa sổ sẽ đăng xuất nhau. Cửa sổ 1 = đoàn viên, 2 = cửa hàng, 3 = QTHT, 4 = CBCĐ |
| `SITE.MODE` = `demo` | `/admin/tham-so`, nhóm SITE | Ở `live` badge mã UC và cổng giả lập bị ẩn |
| Hãng vận chuyển giả lập chạy nhanh: `LOGISTICS.SIM_STEP_SECONDS` = **20** | `/admin/tham-so`, nhóm Logistics | Mặc định 120 giây một bước. **Nhớ trả lại sau buổi** |
| Có **cán bộ công đoàn** quản lý một đơn vị công đoàn cơ sở có ≥ 3 đoàn viên | `/admin/doan-vien`: tab đơn vị công đoàn (cây TLĐ → LĐLĐ → CĐ cơ sở), tab đoàn viên → bật cột **Cán bộ công đoàn** | Nếu bản seed đã gieo CBCĐ mẫu thì chỉ cần kiểm tra. Nếu chưa: một tài khoản người mua mẫu khai báo đơn vị công đoàn (hồ sơ đoàn viên), QTHT duyệt rồi bật cờ cán bộ |
| Có **đợt phiếu quà tặng** đang hiệu lực cho đoàn viên A và các đoàn viên được mua hộ | `/admin/phieu-qua-tang` | Nếu seed chưa có: tạo trước một đợt nhỏ (mục 1 tạo thêm đợt mới để trình diễn) |
| Chuẩn bị tệp import mẫu (≈ 20 dòng, có 2–3 dòng lỗi: SĐT sai, trùng SĐT, đơn vị không tồn tại) và **một SĐT thật** của người trình diễn trong tệp | `/admin/doan-vien/import` → "Tải tệp mẫu" | SĐT thật để nhận OTP kích hoạt ở mục 6. Không dùng SĐT của người khác |
| Kiểm tra hạn mức SMS còn đủ | `/admin/giam-sat-sms` | Mỗi OTP trừ vào gói 600.000 tin |
| Điện thoại cài app **Chợ Tết Công đoàn** (bản preview Android / TestFlight) | | Mục 9 |

## 1. TLĐ phát hành đợt phiếu quà tặng (3 phút) · cửa sổ 3

| # | Đường dẫn | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 1.1 | `/admin/` | Đăng nhập QTHT | Menu theo quyền (RBAC permission-based). Badge mã UC ở góc |
| 1.2 | `/admin/phieu-qua-tang` → tab **Đợt phát hành** | **Thêm đợt**: tên "Quà Tết 2027 – demo", mệnh giá 500.000₫, dùng nhiều lần đến hết số dư, hiệu lực tới hết tháng, phạm vi toàn bộ shop; đối tượng **Danh sách SĐT / mã đoàn viên** (nhập SĐT đoàn viên A) hoặc **Theo đơn vị công đoàn** | Đối tượng theo danh sách import, theo cây tổ chức công đoàn hoặc toàn bộ đoàn viên (mục 7.1 SPEC) |
| 1.3 | | **Phát hành** đợt | Hệ thống sinh mã khó đoán có checksum, gán vào kho voucher của từng đoàn viên, gửi thông báo |
| 1.4 | tab **Phiếu quà tặng** | Lọc theo đợt vừa tạo | Mỗi phiếu: mã (che bớt), chủ sở hữu, số dư, hạn dùng, trạng thái |

## 2. Đoàn viên mua bằng phiếu quà tặng + OTP (5 phút) · cửa sổ 1

| # | Đường dẫn | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 2.1 | `/` | Cuộn trang chủ | Danh mục dạng lưới (UC28), banner (UC38), Flash Sale đếm ngược theo giờ máy chủ (UC59), sản phẩm nổi bật (UC30) |
| 2.2 | `/tim-kiem?q=banh%20chung` | Gõ **banh chung** (không dấu) | Tìm không dấu, sửa lỗi gõ (UC29). Có nút **tìm bằng ảnh** |
| 2.3 | `/dang-nhap` | Đăng nhập đoàn viên A. Thử **một lần sai mật khẩu** trước | Thông báo "còn x lần thử" (ATTT 1.4) |
| 2.4 | `/tai-khoan/voucher` | Mở kho voucher | Phiếu quà tặng Công đoàn vừa phát hành, **thời gian còn lại**, nút "Mua ngay" (UC43) |
| 2.5 | `/san-pham/…` | Chọn một sản phẩm "Hàng Việt Nam" → **Thêm vào giỏ** → `/gio-hang` → **Mua hàng** | Giỏ nhóm theo shop (UC51) |
| 2.6 | `/thanh-toan` | Chọn địa chỉ (UC42) → chọn **phiếu quà tặng Công đoàn** → **Đặt hàng** | Danh sách phiếu của chủ phiếu (số dư, HSD, phiếu nào áp dụng cho shop này), số phiếu chi trả / còn thiếu. Phiếu quà tặng không cộng với voucher sàn. Thời gian dự kiến gửi hàng (UC52) |
| 2.7 | | Nhập **OTP SMS** gửi tới SĐT chủ phiếu | Bắt buộc OTP khi dùng phiếu (mục 7.2): OTP 6 số, hết hạn 5 phút, tối đa 5 lần nhập sai, lưu hash. Số dư trừ trong giao dịch có khoá dòng |
| 2.8 | `/dat-hang-thanh-cong` | Ghi lại **mã đơn** | Mỗi shop một đơn, chống đặt trùng (Idempotency-Key) |
| 2.9 | `/tai-khoan/voucher` | Mở lại kho | Số dư phiếu đã giảm đúng số tiền đã dùng |

## 3. Cửa hàng xử lý đơn → phiếu xuất tự sinh (3 phút) · cửa sổ 2

| # | Đường dẫn | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 3.1 | `/seller/` | Đăng nhập chủ shop, chọn đúng shop của đơn | Tổng quan: việc cần làm, doanh số, đơn cảnh báo (UC27) |
| 3.2 | `/seller/don-hang` | Tab **Chờ xác nhận** → tìm mã đơn → **Chuẩn bị hàng** → chọn lấy hàng → **In phiếu giao** | Phiếu giao PDF có mã vạch |
| 3.3 | `/seller/xuat-ban` | Tìm theo mã đơn | **Phiếu xuất bán tự sinh** khi shop xác nhận đơn online (UC24); duyệt phiếu trừ tồn kho, ghi công nợ |
| 3.4 | `/seller/xuat-nhap-ton` | Chọn "Hôm nay" | Báo cáo xuất nhập tồn (UC26) đã có dòng xuất |
| 3.5 | (đợi khoảng 1 phút) cửa sổ 1 `/tai-khoan/don-mua/<mã đơn>` | Khi đơn "Đã giao": **Đã nhận được hàng** → **Đánh giá** (sao, chữ, ảnh) | Hành trình vận chuyển từ hãng giả lập (UC46), đánh giá (UC47) |
| 3.6 | cửa sổ 3 `/admin/phieu-qua-tang` → tab **Đối soát cửa hàng** | Lọc kỳ hiện tại | Giá trị phiếu đã dùng / đã hoàn / còn phải trả theo shop (tính ngay từ giao dịch phiếu), xuất Excel; chốt kỳ (chỉ kỳ đã qua, không gồm hôm nay) rồi đánh dấu đã thanh toán. Shop xem cùng số ở `/seller/tai-chinh`. Tab **Báo cáo**: phát hành / kích hoạt / đã dùng theo tỉnh, đơn vị, shop |

> Huỷ đơn / trả hàng: đặt thêm một đơn bằng phiếu rồi **Huỷ** ở tab "Chờ xác nhận" → số dư phiếu được hoàn ngay (trả hàng:
> hoàn khi shop chấp thuận / nhận lại hàng). Phiếu đã hết hạn khi hoàn thì được gia hạn tới **thời điểm hoàn +
> `GIFT.REFUND_GRACE_DAYS` ngày** (mặc định 7, Q3).

## 4. Cán bộ công đoàn mua hộ, nhận hộ (UC53) (4 phút) · cửa sổ 4

| # | Đường dẫn | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 4.1 | `/dang-nhap` | Đăng nhập CBCĐ | Tài khoản đoàn viên được QTHT chỉ định là cán bộ công đoàn, phạm vi là đơn vị mình và các đơn vị cấp dưới |
| 4.2 | `/gio-hang` | Thêm và tick sản phẩm cần mua cho mỗi đoàn viên | Giỏ của chính CBCĐ là "mẫu" cho từng đơn |
| 4.3 | `/tai-khoan/mua-ho` | Tìm đoàn viên theo tên / SĐT / mã → tick **3 đoàn viên** → **Đặt hộ gộp 3 đơn** | Chỉ thấy đoàn viên thuộc đơn vị mình (cách ly dữ liệu). **Mỗi đoàn viên một đơn** (COD), giao tới địa chỉ mặc định của đoàn viên hoặc nhận hộ tại địa chỉ CBCĐ; người đặt hộ ghi trong đơn và nhật ký. Muốn đổi người nhận hộ (tên, SĐT, địa chỉ) thì bấm **Mua hộ** từng người rồi sửa ở trang thanh toán |
| 4.4 | | Nếu dùng phiếu quà tặng của đoàn viên: OTP gửi tới **SĐT của chính đoàn viên đó** | Đoàn viên đồng ý bằng OTP, CBCĐ không tự tiêu phiếu của người khác |
| 4.5 | cửa sổ 1 (đăng nhập một đoàn viên được mua hộ) `/tai-khoan/don-mua` | Mở đơn | Đơn đặt hộ (**"Đặt hộ bởi …"**) chỉ xem: không có nút huỷ / nhận hàng / trả hàng; theo dõi hành trình đơn. App di động hiện cùng nhãn |

## 5. Import tài khoản đoàn viên (mục 8 SPEC) (3 phút) · cửa sổ 3

| # | Đường dẫn | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 5.1 | `/admin/doan-vien/import` | **Tải tệp mẫu** | Cột: họ tên, SĐT, email, CCCD, ngày sinh, đơn vị công đoàn, tỉnh, xã |
| 5.2 | | Tải lên tệp đã chuẩn bị | Chạy nền (Hangfire) theo lô, tiến độ %. Năng lực: 300.000 dòng < 10 phút (COPY vào bảng tạm rồi merge) |
| 5.3 | | Khi xong: **Tải tệp lỗi** | Mỗi dòng lỗi kèm lý do (SĐT sai định dạng, trùng trong tệp / trong CSDL, đơn vị không tồn tại) |
| 5.4 | `/admin/doan-vien` | Tìm SĐT vừa import | Trạng thái **Chờ kích hoạt**, chưa có mật khẩu. CCCD / ngày sinh mã hoá, SĐT che với người không có quyền |

## 6. Đoàn viên kích hoạt tài khoản đã import (UC40) (2 phút) · cửa sổ 1 (hoặc điện thoại)

| # | Đường dẫn | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 6.1 | `/kich-hoat` | Nhập SĐT thật trong tệp import → nhận **OTP SMS** → đặt mật khẩu → đồng ý xử lý dữ liệu cá nhân | Không tạo tài khoản mới: kích hoạt đúng hồ sơ đã import (thử `/dang-ky` với SĐT này: hệ thống chuyển sang kích hoạt). Bản ghi đồng ý (NĐ 13/2023) |
| 6.2 | `/tai-khoan/voucher` | | Phiếu quà tặng phát hành cho SĐT / đơn vị này **trước khi kích hoạt** đã nằm sẵn trong kho |

## 7. An toàn thông tin cấp độ 2 (QĐ 742) (6 phút) · cửa sổ 3 (+ một cửa sổ ẩn danh)

| # | Đường dẫn | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 7.1 | `/admin/chinh-sach-bao-mat` → **Mật khẩu, đăng nhập & phiên** | Mở các tham số | Mọi tham số cấu hình trên giao diện, không hard-code: độ dài / loại ký tự, không trùng N mật khẩu gần nhất, số ngày hết hạn, số lần sai / khoảng thời gian / thời gian khoá, timeout phiên |
| 7.2 | cửa sổ ẩn danh `/dang-nhap` | Đăng nhập một tài khoản thử, **sai mật khẩu liên tiếp** đến ngưỡng | "Còn x lần thử", captcha, rồi **tài khoản bị khoá** T phút; ghi nhật ký đăng nhập thất bại (1.4) |
| 7.3 | `/admin/nguoi-dung` | Tạo một nhân viên (hoặc chọn nhân viên → **Đặt lại mật khẩu**), đăng nhập bằng mật khẩu tạm ở cửa sổ ẩn danh | Mọi phiên cũ bị cắt; lần đăng nhập đầu chỉ hiện màn **bắt đổi mật khẩu**, mọi API khác trả 403 (1.3a). Mật khẩu quản trị **hết hạn** sau `SECURITY.PASSWORD_MAX_AGE_DAYS_STAFF` ngày (nhắc trước 7 ngày) và đi đúng cửa này, đổi xong tự mở (1.3đ, e); không dùng lại 5 mật khẩu gần nhất |
| 7.4 | cửa sổ ẩn danh (sau đăng nhập) | Để yên quá số phút timeout (có thể đặt tạm 1–2 phút trước buổi) | Thông báo hết phiên, đóng phiên, bắt đăng nhập lại (2.1). **Trả lại tham số sau buổi** |
| 7.5 | `/admin/chinh-sach-bao-mat` → **Địa chỉ IP quản trị** | Chỉ cho danh sách IP / CIDR được phép, ô "IP của bạn" | Ngoài danh sách thì `/api/admin/*` trả 403 trước cả xác thực (2.2). Hệ thống **từ chối** quy tắc làm khoá chính IP đang thao tác (chống tự khoá) — thử thêm một dải IP khác để chỉ thông báo này |
| 7.6 | `/admin/nhat-ky` | Lọc theo người `admin` | Nhật ký thao tác: ai, khi nào, IP, hành động, dữ liệu trước / sau (che trường nhạy cảm) (3.1) |
| 7.7 | `/admin/doan-vien` → mở chi tiết một đoàn viên → quay lại `/admin/nhat-ky` | Lọc hành động `VIEW_PERSONAL_DATA` | Mỗi lần xem dữ liệu cá nhân đều được ghi |
| 7.8 | `/admin/nhat-ky-he-thong` | Chuyển qua 3 tab **Nhật ký phần mềm / Nhật ký CSDL / Nhật ký máy chủ**, bấm Tra cứu | TLĐ tra cứu log máy chủ, CSDL, phần mềm (HSMT 3.1); chính việc tra cứu cũng được ghi (`SEARCH_SYSTEM_LOG`). Hai tab CSDL / máy chủ cần kho nhật ký (Loki) đang chạy |
| 7.9 | `/admin/truy-cap-khan-cap` | Chỉ cho một yêu cầu **truy cập khẩn cấp (break-glass)** | Tài khoản kỹ thuật `TECH_OPS` của đơn vị vận hành **không xem được dữ liệu nghiệp vụ** (403). Khi cần: xin từng quyền cụ thể kèm lý do, 15–240 phút; cán bộ TLĐ duyệt (không tự duyệt); hết hạn hoặc thu hồi là mất quyền ngay ở yêu cầu kế tiếp; mỗi lần dùng ghi `BREAK_GLASS_ACCESS` để TLĐ xem |
| 7.10 | `/admin/giam-sat-sms` | | Tổng tin đã gửi / thành công / thất bại theo ngày, theo mục đích; số còn lại so với gói 600.000 tin; tra cứu theo SĐT; độ trễ từng tin |

## 8. CRM và nội dung (2 phút, nếu còn thời gian) · cửa sổ 3

| # | Đường dẫn | Chỉ cho người xem |
|---|---|---|
| 8.1 | `/admin/voucher`, `/admin/crm/flash-sale` | Voucher sàn / shop (UC58), Flash Sale có giới hạn suất, trừ nguyên tử (UC59) |
| 8.2 | `/admin/crm/landing-page` → mở `/lp/cho-tet-cong-doan-2027` trên sàn | Landing page dựng theo khối (UC64) |
| 8.3 | `/tro-giup`, `/trang/huong-dan-mua-hang` | Trung tâm trợ giúp và 7 trang hướng dẫn / chính sách (UC55) |

## 9. App di động (3 phút) · điện thoại

| # | Màn hình | Làm gì | Chỉ cho người xem |
|---|---|---|---|
| 9.1 | Đăng nhập | Đăng nhập bằng **OTP SMS**, bật **vân tay / Face ID** | Lần sau mở app bằng sinh trắc học (UC39) |
| 9.2 | Trang chủ | Tìm bằng **ảnh** (camera), **quét QR** sản phẩm in từ Kênh Người Bán | Cùng API, cùng dữ liệu với web |
| 9.3 | Giỏ hàng | | Giỏ đồng bộ với web (sản phẩm thêm ở mục 2 hiện ở đây) |
| 9.4 | Thanh toán | Dùng **phiếu quà tặng Công đoàn + OTP** | Luồng giống web |
| 9.5 | Tôi → Đơn mua | | Đơn theo tab, hành trình, huỷ đơn; push thông báo khi shop xác nhận |

## 10. Sau buổi

1. `/admin/tham-so`: trả `LOGISTICS.SIM_STEP_SECONDS` và tham số timeout phiên (nếu đã đổi) về giá trị cũ.
2. Mở khoá tài khoản thử đã bị khoá ở 7.2 (`/admin/nguoi-dung`).
3. Đơn trình diễn để nguyên (đã đi qua đúng máy trạng thái và sổ sách). Không sửa tay trong CSDL.
4. Nếu đã để lộ mật khẩu demo: đổi mật khẩu các tài khoản đó hoặc nạp lại dữ liệu mẫu (sinh mật khẩu mới vào
   `seed-accounts.txt`; lưu ý nạp lại xoá cả dữ liệu đã tạo trong buổi).

## Câu hỏi hay gặp khi trình diễn

| Câu hỏi | Trả lời ngắn | Chỉ ở đâu |
|---|---|---|
| OTP có lưu trong CSDL không? | Chỉ lưu hash, hết hạn 5 phút, tối đa 5 lần sai; hạn mức theo SĐT / IP / toàn hệ thống; captcha trước khi gửi | `/admin/giam-sat-sms`, `docs/ATTT_CAP_DO_2.md` |
| Hai người cùng tiêu một phiếu? | Trừ số dư trong giao dịch có khoá dòng (`SELECT … FOR UPDATE`), kèm OTP của chủ phiếu | `docs/ATTT_CAP_DO_2.md`, phép thử tích hợp |
| Đơn vị vận hành có xem được dữ liệu của TLĐ? | Không: vai trò kỹ thuật bị chặn 403; truy cập khẩn cấp có thời hạn, TLĐ duyệt và xem nhật ký | `/admin/truy-cap-khan-cap`, `/admin/nhat-ky` |
| Chịu được 300.000 người mua? | API stateless scale ngang (HPA), cache Redis, kịch bản k6 | `docs/VAN_HANH.md`, `e2e/load/` |
| Có app điện thoại không? | Có: iOS / Android (Expo React Native) dùng chung API | Mục 9, `/tai-ung-dung` |
| Chạy trên Fujitsu Enterprise PostgreSQL? | Chỉ dùng tính năng PostgreSQL chuẩn và extension được phép | `deploy/db/check-compat.sql` |

*Ảnh minh hoạ chính thức: chạy `tools/screenshots/capture.cjs` trên bản demo (Phase 15 F.3) → `screenshots/INDEX.md`.*
