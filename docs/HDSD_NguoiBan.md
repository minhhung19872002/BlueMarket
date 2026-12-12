# Hướng dẫn sử dụng — Người bán (cửa hàng tham gia Chợ Tết)

Tài liệu dành cho **chủ cửa hàng** (doanh nghiệp, hộ kinh doanh tham gia Chương trình) và **nhân viên cửa hàng** (phân hệ B,
UC06–UC27). Phần đăng sản phẩm, xử lý đơn, trả hàng, mã giảm giá, Flash Sale, tài chính và rút tiền giữ nguyên như ShopHub —
xem [02 — Hướng dẫn người bán](02-huong-dan-nguoi-ban.md). Tài liệu này mô tả các chức năng Chợ Tết bổ sung: hồ sơ pháp lý,
danh mục dùng chung, sổ sách kho – thu chi – công nợ, báo cáo xuất nhập tồn, thống kê nhân viên, bản tin của shop.

- Kênh Người Bán: `/seller/` (môi trường dev: `http://localhost:18000/seller/`), màn hình từ 1366 × 768.
- Một tài khoản Chợ Tết Công đoàn dùng cho cả mua và bán. Một người có thể là chủ / nhân viên của nhiều shop — chọn shop ở ô trên cùng.
- **Menu chỉ hiện các mục bạn được cấp quyền.** Nhân viên thiếu mục nào thì nhờ chủ shop cấp ở *Tài khoản phụ*.

> Ảnh minh hoạ chụp từ giao diện nền ShopHub; bố cục giống bản Chợ Tết, chỉ khác thương hiệu.

## 1. Đăng ký và đăng nhập

### 1.1 Đăng ký tài khoản bán hàng và cửa hàng (UC07)

1. Mở `/seller/` → *Chưa có tài khoản? Đăng ký bán hàng*.
2. Hộp *Đăng ký tài khoản bán hàng*: *Số điện thoại người đại diện* → *Gửi mã* → nhập *Mã xác thực* (6 số qua SMS) →
   *Họ tên người đại diện*, *Mật khẩu*, đồng ý xử lý dữ liệu cá nhân → *Tạo tài khoản*.
3. Trang *Đăng ký bán hàng*: điền *Thông tin shop* (tên shop 3–50 ký tự, mô tả), *Loại hình* (*Cá nhân* hoặc
   *Doanh nghiệp / Hộ kinh doanh*), *Định danh* (CCCD hai mặt, hoặc *Giấy phép kinh doanh* + *Mã số thuế* 10 số),
   *Địa chỉ lấy hàng*, *Đơn vị vận chuyển*, *Tài khoản nhận tiền* → gửi hồ sơ.
4. Hồ sơ ở trạng thái *Chờ duyệt*; Ban tổ chức duyệt trong 1–2 ngày làm việc hoặc từ chối kèm lý do. Mã số thuế đã có shop
   dùng thì bị chặn.

Shop do Ban tổ chức tạo sẵn: bạn nhận tên đăng nhập và mật khẩu tạm qua email / SMS, **bắt buộc đổi mật khẩu ở lần đăng nhập đầu**.

### 1.2 Đăng nhập, quên mật khẩu (UC06)

![Đăng nhập](images/02-dang-nhap.jpg)

1. `/seller/` → tab *Mật khẩu*: *Số điện thoại / Email / Tên đăng nhập* + mật khẩu (sai nhiều lần sẽ hiện captcha, rồi khoá tạm);
   hoặc tab *Mã OTP qua SMS*.
2. Nếu bật xác thực 2 lớp: nhập mã 6 số của ứng dụng xác thực.
3. *Quên mật khẩu?* → mã OTP → mật khẩu mới (mọi phiên khác bị đăng xuất).

Không thao tác quá thời gian quy định thì phiên tự hết hạn ("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.").

## 2. Thông tin cửa hàng (UC08)

**Thiết lập shop** — `/seller/thiet-lap`: *Logo (vuông)*, *Ảnh bìa* (ảnh đầu trang), *Logo chữ ngang*, *Ảnh chân trang*
(ngang, ≥ 1200 px; có nút *Bỏ ảnh chân trang*), mô tả ngắn và **bài giới thiệu** soạn bằng trình soạn rich text (hiện ở tab
*Hồ sơ shop* trên sàn).

**Hồ sơ pháp lý** — `/seller/ho-so-phap-ly`:

1. *Thêm giấy tờ* → chọn *Loại giấy tờ* (ĐKKD, ATTP, nhãn hiệu, phân phối, công bố chất lượng…), *Tên giấy tờ*, *Số hiệu*,
   *Ngày hết hạn*, *Tải tệp* (ảnh hoặc PDF) → *Gửi duyệt*.
2. Giấy tờ có trạng thái *Chờ duyệt* / *Đã duyệt* / *Bị từ chối* / *Hết hạn*. Khi cần cập nhật: *Tải bản mới (chờ duyệt lại)*.

**Đổi mật khẩu**: `/seller/doi-mat-khau`. Khi mật khẩu sắp hết hạn, đầu mỗi trang có băng vàng "Mật khẩu của bạn sẽ hết hạn sau x ngày" kèm nút *Đổi mật khẩu*. **Nhân viên shop**: `/seller/tai-khoan-phu` (mời, cấp quyền, *Thu hồi*).

## 3. Danh mục

### 3.1 Loại hàng của shop (UC11)

`/seller/danh-muc-shop` → *Thêm danh mục*: tên, danh mục cha (cây tối đa 3 cấp), *Ánh xạ tới danh mục của sàn* (để hàng hiện
đúng ngành trên trang chủ). Bật / tắt trạng thái ngay trên bảng; tìm kiếm không dấu. Không xoá được danh mục còn danh mục con.

### 3.2 Màu, size, đơn vị tính, kệ hàng (UC13–UC16)

| Menu | Đường dẫn | Trường riêng |
|---|---|---|
| Màu sắc (UC13) | `/seller/danh-muc/mau` | Tên + mã HEX, ô màu xem trước |
| Đơn vị tính (UC14) | `/seller/danh-muc/don-vi-tinh` | *Đơn vị gốc*, *Hệ số quy đổi* (VD 1 thùng = 24 lon) |
| Kệ hàng (UC15) | `/seller/danh-muc/ke-hang` | *Mã kệ*, *Chi nhánh / kho*, *Vị trí* (VD "Dãy A, tầng 2") |
| Size (UC16) | `/seller/danh-muc/size` | *Nhóm* (quần áo / giày dép / trẻ em…) |

Thêm nhanh từ danh mục chung của hệ thống:

1. Bấm *Thêm từ dữ liệu hệ thống* → hộp *Thêm từ dữ liệu có sẵn của hệ thống*.
2. Tìm, tick chọn nhiều mục (mục shop đã có ghi *Đã có* và bị bỏ qua) → *Thêm {n} mục*.

Hoặc *Thêm mới* để nhập thủ công. Bảng có tìm theo tên / mã, lọc trạng thái, chọn 10/20/50/100 dòng, chọn nhiều để
*Bật hoạt động* / ngừng / *Xoá*; *Xem / sửa* từng dòng.

### 3.3 Hàng hoá (UC09)

Thêm / sửa sản phẩm ở `/seller/san-pham/moi` như ShopHub (docs/02 mục 3), cộng thêm các trường Chợ Tết: *mã hàng* (để trống thì
tự sinh `SP…`), cờ **Hàng Việt Nam** (mặc định theo xuất xứ), đơn vị tính và kệ hàng chọn từ danh mục ở 3.2, tồn tối thiểu,
bảo hành (tháng + chính sách), mã vạch từng SKU. Import Excel: *Excel hàng loạt* `/seller/san-pham/hang-loat` (file mẫu có cột
Mã hàng, Hàng Việt Nam, Mã vạch, Bảo hành, Tồn tối thiểu; ảnh qua URL).

**Mã QR sản phẩm**: trong trang sửa sản phẩm, khối *Thông tin thương mại* → *Tải mã QR* (PNG). In hàng loạt: ở `/seller/san-pham`
tick nhiều sản phẩm (tối đa 500) → *In mã QR* (PDF A4). Người mua quét bằng app để mở đúng sản phẩm.

**Giá ưu đãi Chợ Tết**: sau khi lưu sản phẩm, khối *Giá ưu đãi Chợ Tết* trong trang sửa sản phẩm cho nhập giá riêng từng phân loại
(phải thấp hơn giá bán; để trống = không có) → *Lưu giá Chợ Tết*. Giá chỉ áp dụng trong thời gian chương trình do Ban tổ chức cấu hình
(hiện ở đầu khối); người mua thấy nhãn *Giá Chợ Tết*, giá niêm yết gạch ngang. Nếu cùng lúc có giảm giá / Flash Sale rẻ hơn thì
người mua được giá rẻ hơn.

### 3.4 Khách hàng / nhà cung cấp (UC10)

`/seller/doi-tac` (menu *Khách hàng / NCC*):

1. *Thêm mới* → loại (khách hàng / NCC / cả hai), tên, MST, SĐT, email, người liên hệ, nhóm, hạn mức công nợ; mã tự sinh
   `KH000001` / `NCC000001`. Thêm nhiều địa chỉ, chọn địa chỉ mặc định.
2. *Import Excel* (tối đa 1.000 dòng; bảng *Kết quả import* báo lỗi theo dòng, trùng mã thì cập nhật); *Xuất Excel* theo bộ lọc.

Đối tác đã có chứng từ không xoá được — chuyển sang ngừng hoạt động.

## 4. Bản tin của shop (UC17–UC19)

`/seller/ban-tin` → *Thêm bài viết*:

1. *Loại bài viết*: *Tin tức* (UC17), *Bài viết hàng hoá* (UC18 — chọn *Sản phẩm gắn kèm* trong sản phẩm của shop),
   *Chân trang* (UC19 — có *Thứ tự (chân trang)*, hiện ở chân trang shop).
2. *Tiêu đề*, *Đường dẫn* (để trống: tự sinh), *Ảnh đại diện (URL)*, *Tóm tắt*, *Nội dung* (rich text), *Thẻ*, *SEO: tiêu đề / mô tả*,
   *Cho bình luận*.
3. Trạng thái: Nháp, *Xuất bản*, hoặc hẹn giờ (*Xuất bản lúc*) → *Lưu*.

Bài của shop hiện ở tab *Tin tức* trên trang shop và ở `/tin-tuc` của sàn. Ô banner / nổi bật trang chủ do Ban tổ chức quản lý.

## 5. Nhập, xuất, trả hàng (UC23–UC25)

Ba màn hình dùng chung một mẫu: danh sách phiếu (tìm theo *Số phiếu, đối tác, mã đơn*, lọc trạng thái) → *Lập phiếu*.

**Nhập hàng (UC23)** — `/seller/nhap-hang`:

1. *Lập phiếu* → *Nhà cung cấp* (bắt buộc), *Chi nhánh / kho*, *Kệ hàng*, *Ngày chứng từ*.
2. *Thêm dòng* → ô *Tìm theo tên, mã SKU hoặc quét mã vạch* → số lượng, *Đơn giá*, *Chiết khấu*, VAT (0/5/8/10 %) → *Lưu phiếu*.
3. Người có quyền duyệt bấm *Duyệt phiếu* → xác nhận "Tồn kho và công nợ sẽ được ghi nhận": cộng tồn, cập nhật giá vốn bình quân,
   ghi công nợ phải trả NCC.
4. *In phiếu* (mẫu 01-VT) và *In barcode* (tem Code 128, số tem = số lượng nhập).

Chỉ phiếu chờ duyệt mới *Sửa*, *Xoá*, *Huỷ phiếu* được.

**Xuất bán (UC24)** — `/seller/xuat-ban`: lập phiếu bán tại cửa hàng / bán sỉ (khách hàng hoặc *Khách lẻ*), *Duyệt phiếu* để trừ tồn
và ghi công nợ phải thu. Không cho xuất âm kho. **Đơn trên sàn**: khi bạn bấm *Chuẩn bị hàng* ở `/seller/don-hang`, hệ thống tự sinh
phiếu xuất đã duyệt `PX<mã đơn>` (không trừ tồn lần hai). Lọc nguồn *Bán tại cửa hàng* / *Đơn trên sàn*; *Kết xuất Excel*,
*In phiếu* (02-VT), *In barcode*.

**Phiếu trả hàng (UC25)** — `/seller/phieu-tra-hang`: loại *Khách trả hàng* (nhập lại kho, giảm phải thu) hoặc *Trả nhà cung cấp*
(xuất kho, giảm phải trả), liên kết *Chứng từ gốc*. Yêu cầu trả hàng trên sàn khi hoàn tiền có nhập lại kho tự sinh phiếu
`TH<mã yêu cầu>`.

## 6. Phiếu thu, phiếu chi, công nợ (UC20–UC22)

**Phiếu thu / chi** — `/seller/thu-chi` (tab *Phiếu thu*, *Phiếu chi*, *Thống kê*):

1. *Lập phiếu thu* / *Lập phiếu chi* → *Đối tác (khách hàng / nhà cung cấp)* (chọn để phiếu ghi vào công nợ), *Người nộp tiền* /
   *Người nhận tiền*, *Lý do*, *Số tiền*, *Hình thức* (tiền mặt / chuyển khoản), *Chứng từ gốc* (mã đơn hoặc số phiếu nhập / xuất),
   *Đính kèm (đường dẫn)* → *Lưu phiếu*. Số phiếu `PT…` / `PC…` tự sinh.
2. Chủ shop bấm *Duyệt* → công nợ đối tác được ghi nhận. Phiếu đã duyệt không sửa / xoá được.
3. *In phiếu* theo mẫu 01-TT / 02-TT (Thông tư 133), có số tiền bằng chữ.
4. Tab *Thống kê*: *Tổng thu*, *Tổng chi*, *Chênh lệch*, biểu đồ *Thu chi theo thời gian* theo ngày / tháng và theo hình thức.

**Công nợ** — `/seller/cong-no`:

1. Bảng *Tổng hợp công nợ*: *Nợ đầu kỳ*, *Phát sinh tăng*, *Phát sinh giảm*, *Cuối kỳ* (phải thu / phải trả), nhãn *Vượt hạn mức*.
2. Bấm một đối tác → *Sổ chi tiết công nợ* từng chứng từ với số dư luỹ kế.
3. Phần *Thống kê*: *Khách nợ nhiều nhất*, *Nợ nhà cung cấp nhiều nhất*, *Nợ quá hạn*. *Xuất Excel*.

## 7. Báo cáo và thống kê (UC26, UC27)

**Báo cáo xuất nhập tồn (UC26)** — `/seller/xuat-nhap-ton`:

1. Chọn kỳ: *Hôm nay*, *Tuần này*, *Tháng này*, *Quý này*, *Tuỳ chọn* (từ – đến).
2. Chọn tab: *Tổng hợp*, *Theo nhà cung cấp*, *Theo loại hàng*, *Theo hàng hoá* — mỗi dòng có *Tồn đầu*, *Nhập*, *Xuất*, *Tồn cuối*
   theo số lượng và *Giá trị* (giá vốn bình quân).
3. *Xuất Excel* hoặc *Xuất PDF*.

**Thống kê (UC27)**:

- `/seller/phan-tich` (*Dữ liệu & phân tích*): doanh số và doanh thu theo biểu đồ ngày / tuần / tháng.
- `/seller/thong-ke` (*Thống kê bán hàng*): *Doanh thu nhân viên* (biểu đồ *Doanh thu thuần theo nhân viên* + bảng *Số phiếu bán*,
  *Hàng trả lại*, *Doanh thu thuần*, *Giá vốn*, *Lãi gộp*) và *Đơn hàng cảnh báo* (quá hạn xác nhận, quá hạn gửi / giao, khiếu nại,
  yêu cầu huỷ, *Sản phẩm bị huỷ nhiều (30 ngày)*).
- `/seller/tong-quan` (*Bảng điều khiển*): việc cần làm và doanh số hôm nay / 7 / 30 ngày.

![Bảng điều khiển](images/02-bang-dieu-khien.jpg)

## 8. Đơn thanh toán bằng phiếu quà tặng Công đoàn

Người mua có thể trả đơn bằng **phiếu quà tặng Công đoàn** (do TLĐ chi trả). Bạn xử lý đơn như mọi đơn khác ở `/seller/don-hang`.
Giá trị phiếu đã dùng được Ban tổ chức **đối soát với từng cửa hàng theo kỳ** và đánh dấu đã thanh toán. Xem ở `/seller/tai-chinh`
→ tab **Phiếu quà tặng Công đoàn** (cần quyền Tài chính): chọn kỳ để xem khách đã trả bằng phiếu, đã hoàn (huỷ / trả hàng),
thực nhận và số đơn; bảng *Các kỳ đối soát với Ban tổ chức* liệt kê từng kỳ, số phải thanh toán cho shop, trạng thái
*Chờ thanh toán* / *Đã thanh toán* và số chứng từ chuyển khoản. Tab *Đối soát & hoá đơn* là đối soát doanh thu / phí của sàn.

Một số đợt phiếu chỉ áp dụng cho danh sách cửa hàng nhất định; khi đó chỉ shop trong danh sách nhận được thanh toán bằng phiếu.

## 9. Câu hỏi thường gặp / xử lý lỗi

| Tình huống | Cách xử lý |
|---|---|
| Không nhận được OTP khi đăng ký / đăng nhập | Chờ hết thời gian chờ rồi *Gửi mã* lại; mỗi số có hạn mức mã theo giờ / ngày. Kiểm tra máy có chặn tin thương hiệu |
| Tài khoản bị khoá tạm | Sai mật khẩu quá số lần cho phép; chờ hết thời gian khoá hoặc dùng *Quên mật khẩu?* / tab *Mã OTP qua SMS* |
| Bị bắt đổi mật khẩu | Lần đầu đăng nhập bằng mật khẩu tạm, hoặc mật khẩu đã hết hạn theo chính sách — đổi xong dùng tiếp |
| Hồ sơ shop bị từ chối | Đọc lý do, sửa và gửi lại. MST đã được shop khác dùng thì không đăng ký được |
| Không thấy menu Nhập hàng / Thu chi / Công nợ | Tài khoản nhân viên chưa có quyền tương ứng; nhờ chủ shop cấp ở *Tài khoản phụ* |
| Không duyệt được phiếu | Cần quyền duyệt (chủ shop); phiếu xuất vượt tồn khả dụng sẽ bị chặn |
| Không sửa / xoá được phiếu | Phiếu đã duyệt; lập phiếu điều chỉnh hoặc phiếu trả hàng |
| Không xoá được đối tác / danh mục | Đã phát sinh chứng từ hoặc còn danh mục con — chuyển sang ngừng hoạt động |
| Số liệu XNT khác tồn trên sản phẩm | Báo cáo neo theo tồn hiện tại; kiểm tra phiếu chờ duyệt chưa được tính |
