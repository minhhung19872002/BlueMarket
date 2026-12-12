# Hướng dẫn sử dụng — Quản trị (Ban tổ chức TLĐ, đơn vị vận hành, CRM)

Tài liệu dành cho **cán bộ Tổng Liên đoàn** (`TLD_ADMIN`), **quản trị viên đơn vị vận hành** (`SUPER_ADMIN`), **nhân viên vận hành /
CSKH** (`TLD_OPERATOR`) và **cán bộ CRM** (`CRM_MANAGER`) — phân hệ A (UC01–UC05), CRM (UC57–UC64) và các nghiệp vụ riêng của
Chương trình: đoàn viên, phiếu quà tặng Công đoàn, SMS, chính sách bảo mật, báo cáo, bàn giao dữ liệu. Các màn hình gốc của sàn
(đơn hàng, khiếu nại, duyệt sản phẩm, ngành hàng, tài chính, tham số…) xem [03 — Hướng dẫn quản trị sàn](03-huong-dan-quan-tri.md).

- Trang quản trị: `/admin/` (môi trường dev: `http://localhost:18000/admin/`), màn hình từ 1366 × 768.
- **Menu hiện theo quyền của vai trò** — không thấy mục nào thì vai trò của bạn chưa có quyền đó.
- Mọi thao tác ghi đều vào *Nhật ký thao tác*; cán bộ TLĐ xem được cả các truy vấn dữ liệu của tài khoản vận hành.

> Ảnh minh hoạ chụp từ giao diện nền ShopHub; bố cục giống bản Chợ Tết, chỉ khác thương hiệu.

## 1. Đăng nhập (UC01, UC57)

![Đăng nhập](images/03-dang-nhap.jpg)

1. Mở `/admin/` (*Đăng nhập quản trị sàn*) → tên đăng nhập / email + mật khẩu. Sai nhiều lần: hiện captcha, báo số lần còn lại,
   rồi khoá tạm theo chính sách.
2. Lần đầu (tài khoản `admin` hoặc tài khoản nhận mật khẩu tạm) phải đổi mật khẩu trước khi làm việc khác.
3. Nếu đã bật xác thực 2 lớp: nhập mã 6 số của ứng dụng xác thực. Bật / tắt cho chính mình ở `/admin/xac-thuc-2-lop`
   (*Bắt đầu thiết lập* → quét mã QR → nhập mã → *Bật*).
4. Chỉ đăng nhập được từ địa chỉ IP nằm trong danh sách cho phép (mục 3.2).
5. Đăng xuất ở menu tài khoản góc phải: refresh token bị thu hồi, phiên bị xoá, ghi nhật ký.

Cán bộ CRM đăng nhập cùng trang; menu nhóm *CRM* hiện theo quyền (UC57).

## 2. Người dùng, vai trò, quyền (UC02, UC03)

**Vai trò & quyền (UC02)** — `/admin/vai-tro`: xem danh sách vai trò (nhóm quyền), *Thêm vai trò* (tên, mã, mô tả, chọn *Quyền*),
sửa, xoá. Vai trò hệ thống mặc định không xoá được.

**Nhân viên (UC03)** — `/admin/nguoi-dung` (menu *Người dùng*):

1. *Thêm nhân viên*: họ tên, email, SĐT, *Phòng ban*, *Chức vụ*, vai trò → hệ thống gửi mật khẩu tạm qua email / SMS và bắt đổi ở
   lần đăng nhập đầu.
2. Tìm theo *Tên, email, SĐT, tên đăng nhập*, lọc trạng thái.
3. Ở từng dòng: *Gán vai trò*, *Quyền riêng* (hộp *Cấp thêm* / *Loại trừ* quyền lẻ cho riêng người đó), *Khoá tài khoản*
   (lý do bắt buộc, cắt mọi phiên) / *Mở khoá*, *Tắt xác thực 2 lớp*.
4. *Chi tiết* → *Đặt lại mật khẩu*: sinh mật khẩu tạm, cắt mọi phiên.
5. *Sửa thông tin*: họ tên, email, SĐT, tên đăng nhập, phòng ban, chức vụ (không được trùng với tài khoản khác).
6. *Xoá nhân viên* (hỏi xác nhận): tài khoản không đăng nhập được nữa, mất vai trò, mọi phiên bị cắt; họ tên vẫn hiện trong nhật ký.
   Không xoá được chính mình, nhân viên còn đơn hàng / số dư / đang là chủ shop, hay quản trị toàn quyền cuối cùng. Chỉ người
   toàn quyền mới sửa / xoá được tài khoản toàn quyền.

Không tự gán vai trò cho chính mình hoặc gán vai trò toàn quyền nếu bạn không có quyền đó.

**Phân quyền cho nhóm quyền** (trong form vai trò) là một **ma trận**: mỗi dòng là một phân hệ, các cột là hành động
*Xem* · *Thêm / Sửa / Xoá* · *Duyệt* · *Khoá* · *Khác*. Tick từng ô, hoặc tick ô đầu dòng (cả phân hệ), ô đầu cột (một hành động
ở mọi phân hệ), ô góc (toàn bộ). In / xuất Excel đi cùng quyền *Xem* của màn hình tương ứng (Q35).

![Vai trò](images/03-vai-tro.jpg)

## 3. Chính sách bảo mật ATTT cấp độ 2

`/admin/chinh-sach-bao-mat` (*Chính sách bảo mật*). Đối chiếu từng yêu cầu với QĐ 742: [ATTT_CAP_DO_2.md](ATTT_CAP_DO_2.md).

### 3.1 Tab *Mật khẩu, đăng nhập & phiên*

Sửa tham số rồi *Lưu*: độ dài tối thiểu và các loại ký tự bắt buộc, số mật khẩu gần nhất không được dùng lại, số ngày hiệu lực
mật khẩu và số ngày nhắc trước, số lần đăng nhập sai trong khoảng thời gian → thời gian khoá, số lần sai trước khi hiện captcha,
số phút không thao tác thì hết phiên.

### 3.2 Tab *Địa chỉ IP quản trị*

1. Màn hình hiện *Địa chỉ của bạn* để tránh tự khoá mình.
2. *Thêm địa chỉ được phép* → *Địa chỉ / dải mạng (CIDR)* (VD `203.113.10.5` hoặc `10.0.0.0/8`), *Ghi chú* (VD "Văn phòng TLĐ").
3. Sửa, bật / tắt, xoá từng dòng. Danh sách trống = không giới hạn.

### 3.3 Tab *Khoá bí mật*

*Nhập khoá* cho nhà cung cấp SMS, SMTP, mã bí mật webhook SMS, captcha, **Client ID đăng nhập Google** và **khoá cổng thanh
toán** (VNPay: TmnCode + HashSecret; MoMo: Partner code + Access key + Secret key; ZaloPay: App ID + Key1 + Key2); giá trị lưu mã
hoá, màn hình chỉ hiện *Đã nhập (mã hoá)*, không đọc lại được. Khoá mới có hiệu lực trong vòng 1 phút, không cần triển khai lại.
Cổng thanh toán chỉ hiện ở trang thanh toán khi đủ khoá (bật / tắt tiếp ở *Vận chuyển & cổng thanh toán*). Khoá hạ tầng (CSDL,
Redis, MinIO, khoá ký phiên) không có ở đây — đội vận hành đặt bằng biến môi trường (xem `docs/ATTT_CAP_DO_2.md`, mục 4.4).

## 4. Cửa hàng (UC04, UC05)

**Shop (UC04)** — `/admin/shop`:

1. Tìm theo tên / MST / chủ shop / SĐT, lọc tỉnh, chọn 10/20/50/100 dòng.
2. Hồ sơ *Chờ duyệt*: mở chi tiết, xem giấy tờ định danh và hồ sơ pháp lý → *Duyệt* hoặc *Từ chối hồ sơ* (kèm lý do).
3. *Tạo cửa hàng*: shop được tạo ở trạng thái đã duyệt, tự tạo (hoặc gắn) tài khoản chủ shop và gửi mật khẩu tạm; MST không trùng.
4. Ngăn chi tiết shop: mục *Chi nhánh* (*Thêm chi nhánh*: tên, địa chỉ, SĐT, người quản lý) và *Nhân viên của cửa hàng*.
5. *Sửa* (ở dòng hoặc trong ngăn chi tiết): tên cửa hàng, mô tả, tên pháp lý, MST (không trùng shop khác).
6. *Xoá* (hỏi xác nhận): chỉ được khi shop **chưa có đơn hàng và chưa có phiếu kho / phiếu thu chi**; shop đã giao dịch thì dùng
   *Khoá shop*. Xoá shop gỡ luôn sản phẩm, nhân viên shop và nhóm shop liên kết; tài khoản chủ shop vẫn giữ.

**Shop liên kết (UC05)** — `/admin/shop-lien-ket`: *Thêm nhóm* → tên nhóm, chọn ≥ 2 shop, thứ tự, bật / tắt. Mỗi shop chỉ thuộc một
nhóm; trang shop trên sàn hiện khối "Shop liên kết".

**Danh mục chung** — `/admin/danh-muc-chung`: màu, size, đơn vị tính, kệ mẫu để shop dùng "Thêm từ dữ liệu hệ thống".

## 5. Đoàn viên và đơn vị công đoàn

### 5.1 Import tài khoản đoàn viên (mục 8)

`/admin/doan-vien/import`:

1. *Tải tệp mẫu* (.xlsx): họ tên, SĐT, email, CCCD, ngày sinh, đơn vị công đoàn, tỉnh, xã.
2. *Chọn tệp (.csv, .xlsx)* — CSV UTF-8 phân cách dấu phẩy / chấm phẩy, tối đa 400.000 dòng / 80 MB.
3. *Bắt đầu import*, hoặc *Import và gửi SMS* để gửi tin mời kích hoạt (hỏi xác nhận vì tính vào gói SMS).
4. Bảng lượt import cập nhật *Tiến độ* theo từng lô 5.000 dòng (*Chờ chạy* → *Đang chạy* → *Hoàn tất*): *Tổng dòng*, *Thành công*,
   *Lỗi*. Có lỗi thì *Tải file lỗi* (CSV, lý do từng dòng, CCCD đã che).

Kiểm tra: chuẩn hoá SĐT (+84 → 0), định dạng email / CCCD / ngày sinh, đơn vị công đoàn phải tồn tại, tỉnh / xã theo danh mục 2 cấp,
không trùng SĐT / email / CCCD / mã đoàn viên trong tệp và với dữ liệu đã có. Tài khoản import ở trạng thái *Chờ kích hoạt*,
không có mật khẩu; đoàn viên tự kích hoạt bằng OTP. Thời gian đo được: 300.000 dòng ≈ 76 giây.

### 5.2 Đoàn viên & công đoàn

`/admin/doan-vien`:

- Tab *Đoàn viên*: tìm theo *Họ tên, số điện thoại, mã đoàn viên*; lọc *Trạng thái xác minh*, nguồn (*Tự đăng ký* / *Công đoàn nhập*).
  Chọn nhiều → *Xác minh* hoặc *Từ chối* (*Lý do (đoàn viên sẽ thấy)*). Cột **Cán bộ công đoàn**: bật để chỉ định người đó được
  mua hộ, nhận hộ cho đoàn viên trong đơn vị mình (UC53).
- Tab *Đơn vị công đoàn*: *Thêm đơn vị công đoàn* (tên, mã, cấp, *Cấp trên*, mã tỉnh — để trống với công đoàn ngành toàn quốc),
  sửa, xoá. Không xoá được đơn vị còn đơn vị con hoặc còn đoàn viên.

## 6. Phiếu quà tặng Công đoàn (mục 7.1)

`/admin/phieu-qua-tang` — 4 tab.

**Đợt phát hành**:

1. *Tạo đợt phát hành*: *Tên đợt*, *Mô tả*, *Mệnh giá (₫)*, *Hiệu lực*, *Cách dùng* (*Dùng một lần* / *Dùng nhiều lần đến hết số dư*),
   *Cửa hàng áp dụng* (để trống: mọi cửa hàng tham gia), *Gửi SMS báo cho đoàn viên khi phát hành* → *Lưu*.
2. Ở dòng đợt → *Phát hành* → chọn *Đối tượng*: *Danh sách SĐT / mã đoàn viên* (mỗi dòng một giá trị, dán từ Excel, tối đa 50.000),
   *Theo đơn vị công đoàn* (*Gồm cả các đơn vị cấp dưới*) hoặc *Toàn bộ đoàn viên*. Kết quả báo số *Đã phát*, *Đã có từ trước*,
   *Không đủ điều kiện*, *Không tìm thấy*.
3. Chỉ đoàn viên đủ điều kiện (đã xác minh hoặc do công đoàn nhập) nhận phiếu; mỗi người một phiếu / đợt. Đợt đã phát hành chỉ sửa
   được tên, mô tả, gia hạn. *Thu hồi* cả đợt hoặc từng phiếu (nhập *Lý do thu hồi*).

**Phiếu quà tặng**: tìm theo *Mã phiếu, SĐT, mã đoàn viên, họ tên*; xem số dư, *Lịch sử* chi / hoàn (gồm đơn *Mua hộ*).

**Đối soát cửa hàng**:

1. Chọn kỳ → bảng *Giá trị phiếu quà tặng đã dùng theo cửa hàng* (đã dùng, hoàn lại, giá trị đối soát); *Xuất Excel*.
2. *Lập kỳ đối soát* → danh sách *Các kỳ đối soát* (lọc *Chờ thanh toán* / *Đã thanh toán*).
3. Sau khi chuyển tiền: *Đánh dấu đã thanh toán* + *Số chứng từ / mã giao dịch chuyển khoản*.

**Báo cáo**: *Phiếu đã phát hành*, *Giá trị phát hành*, *Đoàn viên đã kích hoạt / nhận phiếu*, *Đã chi tiêu*, *Số dư còn lại*,
*Số dư đã hết hạn*; *Theo tỉnh / thành*, *Theo đơn vị công đoàn*, *Cửa hàng nhận nhiều phiếu nhất trong kỳ*, *Chi tiêu theo ngày*.

## 7. Giám sát SMS và OTP (mục 7.2)

`/admin/giam-sat-sms` (*Giám sát SMS*):

1. Chọn kỳ (tối đa 92 ngày): *Tổng tin trong kỳ*, *Đã tới máy*, *Đã gửi, chờ báo cáo*, *Thất bại*, *Độ trễ gửi trung bình*,
   *Độ trễ tới máy trung bình*, *Gửi trong 5 giây*, *Gói SMS (từ …)* — số tin còn lại của gói 600.000 tin.
2. Biểu đồ *Số tin theo ngày*, bảng *Theo mục đích* (OTP đăng ký / đăng nhập / phiếu quà tặng, mời kích hoạt, thông báo…),
   danh sách số điện thoại nhận nhiều tin bất thường trong 24 giờ.
3. *Tra cứu tin nhắn* theo SĐT / trạng thái / mục đích; nội dung OTP luôn được che.
4. Màn hình **tự cập nhật** khi có tin gửi đi, báo cáo tới máy hoặc yêu cầu OTP bất thường (không cần tải lại). Ô cảnh báo vàng
   hiện khi vượt ngưỡng: tin thất bại trong 1 giờ (*Ngưỡng cảnh báo tin SMS thất bại (%)*), gói đã dùng (*Ngưỡng cảnh báo gói SMS
   đã dùng (%)*), số lần từ chối OTP bất thường trong 1 giờ (*Ngưỡng cảnh báo OTP bất thường*) — chỉnh ở `/admin/tham-so`, nhóm `AUTH`.
5. Bảng *Yêu cầu OTP bất thường bị từ chối* (24 giờ qua): thời gian, SĐT / email đã che, lý do (vượt hạn mức, IP / khu vực bị
   chặn), địa chỉ IP. Mỗi dòng cũng nằm trong nhật ký an ninh với hành động `OTP_ABUSE`.

**Thông báo tức thời** (ở mọi màn hình quản trị, góc dưới phải; chỉ hiện với người có quyền tương ứng):

- *Có đơn hàng mới* (quyền xem đơn toàn sàn) — danh sách *Đơn hàng* và số liệu tổng quan tự làm mới; nút *Xem đơn hàng*.
- *Cửa hàng chờ duyệt* (quyền duyệt shop) — giữ tới khi đóng; nút *Xem hồ sơ* mở thẳng hồ sơ shop để *Duyệt* / *Từ chối*.
- *Yêu cầu OTP bất thường bị chặn* (quyền giám sát SMS) — nút *Mở Giám sát SMS*.

Hạn mức OTP (mỗi SĐT / ngày, mỗi IP / giờ, toàn hệ thống / phút) chỉnh ở `/admin/tham-so`, nhóm `AUTH`. Captcha trước khi gửi
OTP: tham số *Hỏi captcha trước khi gửi OTP, từ mã thứ* (nhóm `SECURITY`, mặc định 10 mã / IP / giờ, 0 = luôn hỏi; cần cấu hình
captcha). Cảnh báo tự động khi OTP bất thường, SMS lỗi hoặc chậm do Prometheus / Alertmanager gửi cho đội vận hành — xem
[VAN_HANH.md](VAN_HANH.md) mục 4–5.

## 8. CRM (UC58–UC64)

| UC | Màn hình | Thao tác chính |
|---|---|---|
| UC58 Khuyến mãi | `/admin/voucher` (*Voucher của sàn*) | *Tạo voucher*: loại, giá trị, giảm tối đa, đơn tối thiểu, phạm vi, **đối tượng** theo đơn vị công đoàn (gồm đơn vị con) / tỉnh / hạng khách hàng, tổng lượt, lượt / người, thời gian, công khai hay ẩn. Xem người đã dùng (SĐT che). Đã có lượt dùng thì khoá giá trị; xoá khi chưa ai dùng; dừng / bật lại |
| UC59 Flash Sale | `/admin/crm/flash-sale` | *Tạo chương trình* (ngày, khung giờ) → *Chi tiết*: thêm SKU của mọi shop (*Giá Flash* < giá bán, *Số suất*, *Tối đa / người*), *Duyệt* đăng ký của shop, *Gỡ* sản phẩm chưa bán; *Sao chép* sang khung khác; *Huỷ* / *Mở lại*; *Xoá* khi chưa bán |
| UC60 Khách hàng | `/admin/crm/khach-hang` | Lọc trạng thái / hạng / chi tiêu, tìm theo tên, SĐT, email, mã đoàn viên. Hồ sơ 360° (đơn hàng, voucher đã dùng, phiếu quà tặng, yêu thích). *Thêm khách hàng* (tạo tài khoản chờ kích hoạt), *Nhập Excel* (*Tải tệp mẫu* → *Chọn tệp và nhập*), *Xuất Excel* |
| UC61 Trạng thái KH | `/admin/crm/trang-thai` | *Thêm trạng thái* (mã, tên, màu), sửa, xoá (không xoá khi còn khách). Trạng thái là **thuộc tính phân loại**: dùng để lọc, xuất Excel, chọn tập nhận chiến dịch — không tự chặn đặt hàng hay nhận voucher (Q57) |
| UC62 Hạng KH | `/admin/crm/hang` | *Thêm hạng* (chi tiêu tối thiểu, đơn tối thiểu, quyền lợi, biểu tượng). Xếp hạng tự chạy mỗi đêm; *Xếp hạng ngay* để chạy tức thì |
| UC63 Chiến dịch | `/admin/crm/chien-dich` | *Thêm chiến dịch*: mục tiêu, thời gian, tập khách theo bộ lọc CRM (đếm ngay số người), kênh in-app / push / SMS / email, voucher và landing page gắn kèm. *Gửi* ngay hoặc hẹn giờ; xem người nhận / mở / click / đơn phát sinh |
| UC64 Landing page | `/admin/crm/landing-page` | *Thêm landing page* → *Thêm khối* (banner, lưới sản phẩm, voucher, flash sale, văn bản, ảnh, nút CTA), sắp xếp; xem trước desktop / mobile; bật để hiện ở `/lp/{slug}`; xem lượt xem |

Sản phẩm nổi bật trang chủ (UC30): `/admin/marketing` → tab *Sản phẩm nổi bật*.

## 9. Bản tin và CSKH

- **Bản tin của sàn (UC17–UC19, UC36–UC38)** — `/admin/ban-tin`: tin tức, bài viết hàng hoá, bài chân trang; trạng thái Nháp /
  Xuất bản / Hẹn giờ; cờ *Nổi bật (trang chủ)* và *Banner (trang tin tức)* (slider đầu trang tin tức). Lọc "Bài của các shop" để xem bài do shop đăng.
  Tab *Bình luận*: ẩn / xoá bình luận vi phạm. Từ ngữ cấm: tham số `CONTENT.BANNED_WORDS`.
- **Chat với CSKH (UC55)** — `/admin/cskh`: nhận xử lý / đóng hội thoại với người mua (SĐT người mua được che).

## 10. Nhật ký, báo cáo, bàn giao

**Nhật ký thao tác (3.1)** — `/admin/nhat-ky`: lọc theo *Hành động*, *Đối tượng* (VD `User`), khoảng ngày; xem dữ liệu trước / sau
(trường nhạy cảm đã che). Gồm đăng nhập thành công / thất bại, đăng xuất, đổi mật khẩu. Lưu tối thiểu 12 tháng.

![Nhật ký](images/03-nhat-ky.jpg)

**Nhật ký hệ thống (HSMT 3.1)** — `/admin/nhat-ky-he-thong` (quyền *Xem nhật ký hệ thống* `SYS.LOG.VIEW`, mặc định
vai trò `TLD_ADMIN`; kỹ thuật vận hành `TECH_OPS` **không** có). Ba tab:

1. *Nhật ký phần mềm* — như màn Nhật ký thao tác, thêm các hành động *Xem dữ liệu cá nhân*, *Xuất dữ liệu cá nhân*,
   *Tra cứu nhật ký*, *Thao tác truy cập khẩn cấp*; xuất Excel.
2. *Nhật ký CSDL* — câu lệnh của tài khoản người vận hành trong cơ sở dữ liệu, đăng nhập / ngắt kết nối CSDL.
3. *Nhật ký máy chủ* — đăng nhập SSH, `sudo`, nhật ký cổng Nginx.

Cách tra cứu: chọn khoảng thời gian (để trống = 1 giờ gần nhất, tối đa 7 ngày), nhập *tài khoản* (VD tài khoản CSDL
`nguyenvana`), chọn *Mức* (Cảnh báo trở lên / Lỗi), *Từ khoá*, số dòng (tối đa 1000) → **Tra cứu**. Hệ thống tự dựng
câu truy vấn (hiện ở khung xanh để đối chiếu với Grafana); số điện thoại, OTP, token đã được che. Mỗi lần tra cứu được
ghi vào nhật ký thao tác.

Ngoài ra TLĐ có tài khoản **Grafana chỉ xem** (tên đăng nhập do đơn vị vận hành bàn giao, mặc định `tld`), dashboard
*"Chợ Tết Công đoàn — Nhật ký"*: 3 bảng log CSDL / máy chủ / phần mềm, ô *Từ khoá* ở đầu trang.

**Truy cập khẩn cấp (break-glass)** — `/admin/truy-cap-khan-cap`:

- Kỹ thuật vận hành (`TECH_OPS`) cần xem dữ liệu để xử lý sự cố: nhập *Lý do*, chọn *Quyền cần cấp tạm* và *Thời hạn*
  (tối đa 4 giờ) → *Gửi yêu cầu*. Cán bộ TLĐ nhận thông báo trong ứng dụng và email.
- Cán bộ TLĐ (`TLD_ADMIN`): bảng *Duyệt truy cập khẩn cấp* → **Duyệt** (thời hạn tính từ lúc duyệt), **Từ chối** (nhập
  lý do), hoặc **Thu hồi** sớm quyền đang hiệu lực. Không tự duyệt yêu cầu của chính mình.
- Trong thời hạn, mọi thao tác của người được cấp ghi `BREAK_GLASS_ACCESS` (xem ở Nhật ký phần mềm, lọc *Thao tác truy
  cập khẩn cấp*), cột *Số thao tác* tăng dần, TLĐ nhận thông báo "Đang dùng quyền truy cập khẩn cấp" (tối đa 10 phút / lần).
  Hết hạn → quyền tự thu hồi, có thông báo "Quyền truy cập khẩn cấp đã hết hạn".

**Báo cáo cho TLĐ (mục 11)** — `/admin/bao-cao`: ngoài các báo cáo GMV, top shop, top sản phẩm, huỷ / trả, có thêm
*Đoàn viên theo tỉnh / thành*, *Đoàn viên theo đơn vị công đoàn* (đã import / đã kích hoạt / đã mua), *Đoàn viên theo thời gian*,
*Voucher Công đoàn theo tỉnh*, *Đơn mua hộ theo cán bộ*. Mỗi báo cáo có bảng, biểu đồ, xuất Excel / PDF.

**Xuất dữ liệu bàn giao (HSMT 3.1)** — `/admin/ban-giao-du-lieu` (chỉ vai trò có quyền bàn giao, mặc định `TLD_ADMIN`):

1. *Tạo gói bàn giao* → nhập **mật khẩu bàn giao** (≥ 12 ký tự, có chữ và số, nhập hai lần) → chạy nền, trạng thái *Đang tạo* → *Sẵn sàng*.
   Hệ thống không lưu mật khẩu này: ghi vào biên bản, giao tách khỏi tệp. Quên mật khẩu thì tạo gói mới.
2. Tải từng tệp: ZIP mã hoá AES-256 (mở bằng 7-Zip / WinRAR với mật khẩu bàn giao) gồm CSV từng bảng nghiệp vụ — CCCD, ngày sinh,
   số tài khoản **đã giải mã** —, `SCHEMA.md` (mô tả cột, kiểu, số dòng), thư mục `media/` (mọi ảnh, hồ sơ pháp lý, ảnh chat,
   bằng chứng trả hàng trên MinIO; danh sách ở `media/INDEX.csv`) và `database.dump` (pg_dump).
3. Mật khẩu, khoá, token, OTP không được xuất. Việc tạo và tải đều ghi nhật ký.

Trước khi mở bán thật: kiểm tra `/admin/kiem-tra-mo-ban` (xem [09](09-kiem-tra-truoc-mo-ban.md)).

## 11. Câu hỏi thường gặp / xử lý lỗi

| Tình huống | Cách xử lý |
|---|---|
| Không vào được `/admin/` dù đúng mật khẩu | IP hiện tại không nằm trong *Địa chỉ IP quản trị*; nhờ quản trị khác thêm, hoặc đăng nhập từ mạng đã đăng ký |
| Tài khoản bị khoá | Sai mật khẩu quá số lần (chờ hết thời gian khoá) hoặc bị khoá thủ công — quản trị khác vào `/admin/nguoi-dung` → *Mở khoá* |
| Mất ứng dụng xác thực 2 lớp | Quản trị có quyền bấm *Tắt xác thực 2 lớp* cho tài khoản đó ở `/admin/nguoi-dung`, rồi thiết lập lại |
| Mật khẩu hết hạn | Hệ thống chỉ cho vào màn đổi mật khẩu; đổi xong tài khoản tự mở |
| Đoàn viên báo không nhận được OTP | Tra số đó ở `/admin/giam-sat-sms` → *Tra cứu tin nhắn*: xem trạng thái, độ trễ; kiểm tra hạn mức OTP và số tin còn lại của gói |
| Import báo nhiều dòng lỗi | *Tải file lỗi*, sửa theo lý do từng dòng (thường là SĐT trùng, đơn vị công đoàn chưa có), import lại riêng các dòng đó |
| Đoàn viên không nhận được phiếu khi phát hành | Chưa được xác minh / chưa kích hoạt đủ điều kiện, sai đơn vị, hoặc đã có phiếu của đợt — xem số *Không đủ điều kiện* / *Đã có từ trước* |
| Phiếu hết hạn nhưng đơn bị huỷ | Số dư được hoàn và phiếu được gia hạn thêm theo tham số `GIFT.REFUND_GRACE_DAYS` |
| Cán bộ công đoàn không thấy chức năng mua hộ | Bật cột *Cán bộ công đoàn* cho người đó ở `/admin/doan-vien`; tài khoản phải thuộc một đơn vị công đoàn |
| Không xoá được vai trò / đơn vị / trạng thái KH | Vai trò hệ thống, đơn vị còn đoàn viên / đơn vị con, trạng thái còn khách hàng — chuyển sang ngừng thay vì xoá |
