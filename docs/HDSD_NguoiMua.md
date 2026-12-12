# Hướng dẫn sử dụng — Người mua (đoàn viên, người lao động)

Tài liệu dành cho **đoàn viên, người lao động** mua hàng trên sàn "Chợ Tết Công đoàn 2027" và **cán bộ công đoàn cơ sở**
mua hộ, nhận hộ cho đoàn viên (phân hệ C, UC28–UC56). Các thao tác chung của sàn (lọc tìm kiếm, giỏ hàng, trả hàng, ví, xu…)
đã mô tả ở [01 — Hướng dẫn người mua](01-huong-dan-nguoi-mua.md); tài liệu này tập trung vào những gì riêng của Chương trình.

- Website: trang chủ sàn (môi trường dev: `http://localhost:18000/`). Dùng được trên máy tính và điện thoại (từ 375 px).
- Ứng dụng di động "Chợ Tết Công đoàn" (Android / iOS) — xem mục 10.
- Hỗ trợ: trang *Trợ giúp* `/tro-giup` (hotline, email, *Chat với CSKH*).

> Ảnh minh hoạ trong tài liệu chụp từ giao diện nền ShopHub; bố cục giống bản Chợ Tết, chỉ khác thương hiệu.

## 1. Vào sàn lần đầu

Có ba trường hợp, tuỳ công đoàn cơ sở đã đăng ký sẵn số điện thoại của bạn hay chưa.

### 1.1 Kích hoạt tài khoản đã được công đoàn nhập sẵn (UC40)

Phần lớn đoàn viên đã được công đoàn cơ sở nhập danh sách lên hệ thống; tài khoản ở trạng thái *Chờ kích hoạt* và chưa có
mật khẩu. Nếu nhận được tin SMS mời kích hoạt, hoặc đăng nhập mà hệ thống báo "chưa kích hoạt":

1. Mở `/kich-hoat` (trang *Kích hoạt tài khoản đoàn viên Chợ Tết Công đoàn*; ở trang đăng nhập có lối tắt *Kích hoạt tài khoản đoàn viên*).
2. Nhập *Số điện thoại* đã đăng ký với công đoàn → *Tiếp theo*.
3. Nhập *Mã xác thực 6 số* nhận qua SMS → *Xác thực*.
4. Đặt *Mật khẩu* (≥ 8 ký tự, có chữ và số), tick *Đồng ý điều khoản* (gồm đồng ý xử lý dữ liệu cá nhân) → *Kích hoạt*.

### 1.2 Tự đăng ký (UC40)

1. Mở `/dang-ky` → nhập *Số điện thoại* → nhận và nhập *Mã xác thực*.
2. Nhập *Họ và tên*, *Mật khẩu*; chọn *Tỉnh / thành phố*, *Xã / phường*; gõ tên hoặc mã vào ô *Tìm công đoàn cơ sở* rồi chọn
   đơn vị của mình; nhập *Mã đoàn viên (nếu có)*; tick *Đồng ý điều khoản* → *Đăng ký*.
3. Nếu số điện thoại đã được công đoàn nhập sẵn, hệ thống tự chuyển sang luồng **kích hoạt** (mục 1.1) thay vì tạo tài khoản mới.

Tài khoản tự đăng ký có thể ở trạng thái **Chưa xác minh đoàn viên** cho tới khi công đoàn cơ sở / Ban tổ chức xác minh
(tuỳ cấu hình). Trong thời gian này vẫn mua hàng bình thường nhưng chưa được phát phiếu quà tặng Công đoàn.

### 1.3 Đăng nhập, đăng xuất (UC39)

![Đăng nhập](images/01-dang-nhap.jpg)

1. Mở `/dang-nhap`.
2. Tab *Mật khẩu*: nhập *Số điện thoại / Email / Mã đoàn viên* và *Mật khẩu* → *Đăng nhập*.
   Hoặc tab *Mã SMS*: nhập *Số điện thoại* → *Gửi mã* → nhập mã 6 số → *Đăng nhập*.
3. Nếu đã bật xác thực 2 lớp, nhập mã 6 số đang hiện trong ứng dụng xác thực → *Xác nhận*.
4. Đăng xuất: *Tài khoản của tôi* → *Đăng xuất* (cuối menu bên trái).

Quên mật khẩu: `/quen-mat-khau` → nhập số điện thoại → mã OTP → mật khẩu mới (các thiết bị khác bị đăng xuất).
Không thao tác một thời gian, phiên tự hết hạn và bạn phải đăng nhập lại (bảo vệ khi dùng máy chung).

## 2. Hồ sơ và địa chỉ

**Thông tin tài khoản (UC41)** — `/tai-khoan/ho-so`: sửa họ tên, giới tính, ngày sinh, ảnh đại diện. Thẻ *Thông tin đoàn viên*
cho xem trạng thái xác minh, đơn vị công đoàn; đổi công đoàn cơ sở thì phải xác minh lại; mã đoàn viên bị khoá khi đã xác minh.
Đổi mật khẩu ở `/tai-khoan/mat-khau`. Khi mật khẩu đã hết hạn theo chính sách bảo mật, hoặc là mật khẩu do hệ thống cấp, ngay sau
đăng nhập web chỉ hiện màn **Đổi mật khẩu** (ghi rõ lý do); đặt mật khẩu mới xong là mua sắm tiếp, không phải đăng nhập lại.
Trước ngày hết hạn (theo "Thời gian yêu cầu thay đổi mật khẩu" của chính sách bảo mật), web hiện băng vàng dưới đầu
trang và app hiện băng ở tab Trang chủ / Tôi: "Mật khẩu của bạn sẽ hết hạn sau x ngày" kèm nút đổi mật khẩu.

**Địa chỉ nhận hàng (UC42)** — `/tai-khoan/dia-chi`:

1. *+ Thêm địa chỉ mới* → họ tên người nhận, số điện thoại (09xx xxx xxx), chọn tỉnh / thành rồi xã / phường (danh mục hành chính 2 cấp
   sau sáp nhập 2025), địa chỉ chi tiết.
2. *Thiết lập mặc định* cho một địa chỉ; sửa / xoá ngay trên từng dòng.

## 3. Tìm sản phẩm

**Danh mục (UC28)**: lưới danh mục ở trang chủ → `/danh-muc/{tên-danh-mục}`; lọc theo giá, thương hiệu, đánh giá, nơi bán và
**Hàng Việt Nam** (nhóm *Dịch vụ & khuyến mãi*).

**Tìm theo từ khoá (UC29)**: gõ vào ô tìm kiếm ở đầu trang — gõ không dấu vẫn ra ("banh chung" ra "Bánh chưng"), có gợi ý, từ khoá
hot và **lịch sử tìm kiếm** đồng bộ giữa web và app khi đã đăng nhập. Kết quả ở `/tim-kiem`, sắp xếp mới nhất / bán chạy / giá.

**Tìm theo ảnh (UC29)**:

1. Bấm biểu tượng máy ảnh trong ô tìm kiếm (*Tìm kiếm bằng hình ảnh*).
2. *Chụp hoặc chọn ảnh* sản phẩm (JPG, PNG, WebP, tối đa 8 MB).
3. Trang `/tim-kiem-theo-anh` hiện *Ảnh bạn đã chọn* và lưới *Sản phẩm tương tự* xếp theo độ giống; *Chọn ảnh khác* để thử lại.

Trang chủ còn có *Sản phẩm nổi bật* (UC30), khu Flash Sale `/flash-sale` có đồng hồ đếm ngược và khối *Bài viết nổi bật* (UC37); bài banner chạy thành slider ở đầu trang tin tức (UC38).

## 4. Xem sản phẩm và cửa hàng

**Chi tiết sản phẩm (UC31–UC33)** — `/san-pham/{mã}`:

1. Xem ảnh / video, giá niêm yết gạch ngang và giá ưu đãi, đã bán, tồn kho, bảng *Chi tiết sản phẩm* (mã hàng, nhãn
   **Hàng Việt Nam**, đơn vị tính, bảo hành).
2. Chọn phân loại (màu / size) → giá, tồn, ảnh đổi theo.
3. *Thêm vào giỏ hàng* hoặc *Mua ngay*; biểu tượng tim để thêm vào yêu thích (xem lại ở `/yeu-thich`, UC50).
4. Xem đánh giá (lọc theo sao, có ảnh), *Chat ngay* với shop (mở chat kèm thẻ sản phẩm), sản phẩm liên quan và sản phẩm khác của shop.

**Trang shop (UC34)** — `/shop/{tên-shop}`: ảnh đầu trang, giới thiệu, *Theo dõi*, *Chat ngay*, danh mục riêng của shop,
tab *Tin tức* của shop, khối **Shop liên kết** (các shop cùng tập đoàn / nhóm do Ban tổ chức liên kết).

## 5. Voucher và phiếu quà tặng Công đoàn

**Mã giảm giá (UC35)** — `/ma-giam-gia`: voucher của sàn và của các shop; tìm theo tên / mã / tên shop, lọc sàn / shop,
xem thời hạn (đếm ngược khi còn dưới 1 ngày). *Lấy mã* để lưu vào ví, *Mua ngay* để tới sản phẩm áp dụng.

**Ví voucher (UC43)** — `/tai-khoan/voucher` (menu *Ví voucher*):

- Mục **Phiếu quà tặng Công đoàn**: mã phiếu, *Số dư dùng được*, cách dùng (*Dùng một lần* hoặc *Dùng nhiều lần đến hết số dư*),
  phạm vi (*Áp dụng mọi cửa hàng tham gia* hoặc danh sách shop), thời gian còn lại, *Lịch sử sử dụng*.
- Các tab *Còn hạn*, *Sắp hết hạn*, *Đã dùng*, *Hết hạn* cho voucher shop / sàn đã lưu.

Phiếu quà tặng do Tổng Liên đoàn / công đoàn phát hành theo đợt và tự vào ví của đoàn viên đủ điều kiện (có thông báo trong
ứng dụng, có thể kèm SMS). Bạn không cần nhập mã.

## 6. Giỏ hàng và đặt hàng (UC51, UC52)

![Thanh toán](images/01-thanh-toan.jpg)

1. Mở giỏ `/gio-hang` (nhóm theo shop) → tick sản phẩm muốn mua, sửa số lượng / phân loại; dòng hết hàng hoặc đổi giá được ghi rõ.
   Giỏ đồng bộ giữa web và app.
2. *Mua hàng* → trang `/thanh-toan`.
3. Kiểm tra / *thay đổi địa chỉ nhận hàng*.
4. Ở từng shop: chọn đơn vị vận chuyển, voucher của shop; xem dòng **"Shop gửi hàng dự kiến trước dd/MM/yyyy"** và ngày nhận dự kiến.
5. Chọn voucher của sàn (có ô tìm mã, mã chưa đủ điều kiện ghi lý do).
6. *Phương thức thanh toán*: Thanh toán khi nhận hàng (COD), ví Chợ Tết / cổng thanh toán (nếu sàn bật) hoặc
   **Phiếu quà tặng Công đoàn** (mục 7).
7. Bấm *Đặt hàng*. Đơn được tách theo từng shop; trang `/dat-hang-thanh-cong` hiện mã đơn.

Bấm *Đặt hàng* hai lần hoặc mạng chập chờn không tạo đơn trùng.

## 7. Thanh toán bằng phiếu quà tặng Công đoàn có OTP (UC52, mục 7.1)

1. Ở `/thanh-toan`, chọn phương thức **Phiếu quà tặng Công đoàn**.
2. Khối *Phiếu quà tặng Công đoàn của {tên chủ phiếu}* liệt kê các phiếu; phiếu không áp dụng cho shop trong đơn bị làm mờ.
   Bỏ tick phiếu nào không muốn dùng. Dòng *Phiếu chi trả …* cho biết số tiền phiếu trả; nếu có *còn thiếu …* thì
   phải bớt hàng hoặc chọn cách thanh toán khác (phiếu phải trả đủ cả đơn).
3. Bấm *Gửi mã OTP tới 09xx xxx xxx* (số đã đăng ký của chủ phiếu, che bớt).
4. Nhập *Mã OTP 6 số* → *Đặt hàng*. Số dư chỉ bị trừ khi mã đúng và đơn được tạo.

Huỷ đơn hoặc trả hàng thành công thì số dư được **hoàn lại vào phiếu**; phiếu đã hết hạn được gia hạn thêm vài ngày để dùng tiếp.

## 8. Mua hộ, nhận hộ cho đoàn viên (UC53)

Dành cho **cán bộ công đoàn cơ sở** đã được Ban tổ chức chỉ định. Menu *Mua hộ đoàn viên* chỉ hiện với tài khoản được chỉ định;
tài khoản khác mở `/tai-khoan/mua-ho` sẽ thấy thông báo "Chức năng dành cho cán bộ công đoàn cơ sở".

1. Mở `/tai-khoan/mua-ho` (*Mua hộ, nhận hộ cho đoàn viên*). Đầu trang hiện đơn vị bạn quản lý và số đoàn viên (gồm đơn vị cấp dưới).
2. Gõ *Tên, số điện thoại hoặc mã đoàn viên* → *Tìm*. Bảng hiện đơn vị và số dư phiếu quà tặng của từng người.
3. Bấm *Mua hộ* ở dòng đoàn viên → hệ thống chuyển tới giỏ hàng; thanh thông báo *Đang mua hộ cho …* hiện ở trang mua hộ.
4. Chọn sản phẩm như bình thường → *Mua hàng*.
5. Ở `/thanh-toan`, khối *Mua hộ, nhận hộ cho đoàn viên* hiện họ tên, SĐT che, mã đoàn viên, đơn vị. Chọn một địa chỉ của đoàn viên
   (bấm để đổi) hoặc *Mua cho chính tôi* để thôi mua hộ.
6. Chọn mã giảm giá; nếu trả bằng phiếu quà tặng của đoàn viên, mã OTP được gửi tới **số điện thoại của chính đoàn viên** —
   gọi cho đoàn viên để lấy mã và xin đồng ý.
7. *Đặt hàng*. Đơn ghi rõ người đặt hộ ("cán bộ công đoàn đặt hộ").
8. Theo dõi ở mục *Đơn đã đặt hộ* cuối trang `/tai-khoan/mua-ho` (mã đơn, đoàn viên, ngày đặt, tổng tiền), hoặc tra hành trình
   vận chuyển ở `/tra-cuu-van-don`.

Lưu ý: chỉ tìm được đoàn viên trong đơn vị mình quản lý.

**Đặt hộ gộp nhiều đoàn viên**: chọn sẵn sản phẩm trong giỏ (tick các dòng cần mua cho *mỗi* người), rồi ở `/tai-khoan/mua-ho` tick
ô đầu dòng của từng đoàn viên (chọn được qua nhiều trang tìm kiếm) → *Đặt hộ gộp N đơn*. Mỗi đoàn viên một đơn riêng, giao tới địa chỉ
mặc định của đoàn viên (không có thì giao tới địa chỉ của bạn — nhận hộ), thanh toán khi nhận hàng; kết quả từng người hiện ngay bên dưới,
người nào lỗi (hết hàng, vượt giới hạn…) không làm dừng người khác. Muốn trả bằng phiếu quà tặng thì mua hộ từng người (cần OTP của họ).

**Trên app di động**: *Tôi* → *Mua hộ, nhận hộ đoàn viên* (chỉ hiện với cán bộ công đoàn) → tìm và chạm đoàn viên → thêm sản phẩm
vào giỏ → *Thanh toán*: khối *Mua hộ, nhận hộ cho đoàn viên* cho chọn địa chỉ của đoàn viên hoặc của bạn, OTP phiếu quà tặng gửi tới
SĐT của đoàn viên như trên web.

## 9. Theo dõi đơn hàng (UC44–UC49)

![Đơn mua](images/01-don-mua.jpg)

Mở *Tài khoản của tôi* → *Đơn mua* (`/tai-khoan/don-mua`). Các tab:

| Tab | Trạng thái (UC) | Làm được |
|---|---|---|
| *Vận chuyển* | Chờ xác nhận, chờ lấy hàng (UC44, UC45) | Xem chi tiết, xem shop. *Chờ xác nhận*: nút **Huỷ đơn hàng** — chọn lý do, đơn huỷ ngay. *Chờ lấy hàng*: shop đã chuẩn bị hàng nên nút là **Gửi yêu cầu huỷ** — chọn lý do, shop đồng ý thì đơn huỷ, shop từ chối (kèm lý do) thì đơn vẫn giao; quá hạn shop chưa trả lời thì hệ thống tự đồng ý |
| *Chờ giao hàng* | Đang giao (UC46) | Xem hành trình vận chuyển, *Đã nhận được hàng* |
| *Hoàn thành* | Đã giao (UC47) | *Đánh giá*, *Trả hàng/Hoàn tiền* (trong thời hạn), *Mua lại* |
| *Đã huỷ* | UC48 | Xem lý do, *Mua lại* |
| *Trả hàng/Hoàn tiền* | UC49 | Trạng thái xử lý trả hàng / hoàn tiền (chi tiết ở `/tai-khoan/tra-hang`) |

Tab *Chờ thanh toán* chỉ dùng cho đơn trả qua cổng thanh toán chưa hoàn tất. Huỷ đơn hoàn lại voucher và phiếu quà tặng đã dùng.
Chi tiết đơn (`/tai-khoan/don-mua/{mã đơn}`) ghi phương thức thanh toán, ví dụ "Phiếu quà tặng Công đoàn".

## 10. Ứng dụng di động

Cài ứng dụng "Chợ Tết Công đoàn" (đường dẫn tải ở trang `/tai-ung-dung`). Dùng chung tài khoản, giỏ hàng, đơn hàng với website.

- 5 tab: *Trang chủ*, *Danh mục*, *Thông báo*, *Giỏ hàng*, *Tôi*.
- Đăng nhập bằng mật khẩu hoặc OTP SMS; sau lần đầu có thể bật **vân tay / Face ID** ở tab *Tôi*.
- Tìm bằng ảnh (camera hoặc thư viện) và **quét mã QR** in trên sản phẩm / tem của shop để mở đúng sản phẩm.
- Thanh toán COD hoặc **e-voucher Công đoàn có OTP SMS**; xem đơn theo tab, huỷ, xác nhận đã nhận, mua lại; kho voucher.
- Nhận thông báo đẩy về đơn hàng; khi mạng yếu vẫn xem được trang chủ / danh mục đã tải trước đó.

Ứng dụng chưa phát hành chính thức trên Google Play / App Store tại thời điểm viết tài liệu.

## 11. Tiện ích

- **Tin tức (UC36)** — `/tin-tuc`: tab *Tin tức* / *Bài viết hàng hoá*; bài chi tiết `/tin-tuc/{slug}` có tác giả, giờ đăng,
  lượt xem, bình luận. Bình luận phải đăng nhập; từ ngữ cấm bị che `***`.
- **Giới thiệu (UC54)**: các liên kết ở chân trang (*Giới thiệu chương trình*, tuyển dụng, chính sách bảo mật…) mở `/trang/{slug}`.
- **Chăm sóc khách hàng (UC55)** — `/tro-giup`: câu hỏi thường gặp có ô tìm, hướng dẫn mua / bán, chính sách đổi trả;
  nút gọi hotline, *Chat với CSKH* (cần đăng nhập).
- **Liên hệ (UC56)**: chân trang hiện địa chỉ, hotline, email và số lượt truy cập (tổng / hôm nay / đang trực tuyến).
- **Chat với shop**: `/chat`. **Thông báo**: `/thong-bao`; chọn kênh nhận ở `/tai-khoan/thong-bao`.

## 12. Câu hỏi thường gặp / xử lý lỗi

| Tình huống | Cách xử lý |
|---|---|
| Không nhận được OTP | Chờ 60 giây rồi bấm *Gửi lại*; kiểm tra máy có chặn tin từ tên thương hiệu không. Mỗi số chỉ nhận một số mã nhất định mỗi giờ / mỗi ngày — quá hạn mức hệ thống báo rõ, hãy thử lại sau hoặc gọi hotline |
| Nhập sai OTP nhiều lần | Sau 5 lần sai mã bị huỷ; bấm *Gửi lại* để lấy mã mới. Mã chỉ có hiệu lực 5 phút |
| Đăng nhập báo "chưa kích hoạt" | Tài khoản do công đoàn nhập sẵn — làm theo mục 1.1 tại `/kich-hoat` |
| Tài khoản bị khoá tạm | Sai mật khẩu nhiều lần trong thời gian ngắn; màn hình báo số lần còn lại. Chờ hết thời gian khoá hoặc dùng *Quên mật khẩu* / tab *Mã SMS* |
| Bị bắt đổi mật khẩu | Mật khẩu đã quá hạn theo chính sách bảo mật; đổi xong là dùng tiếp |
| Không thấy phiếu quà tặng | Tài khoản chưa được xác minh đoàn viên, sai đơn vị công đoàn, hoặc đợt phát hành chưa tới bạn. Kiểm tra thẻ *Thông tin đoàn viên* ở `/tai-khoan/ho-so` và liên hệ công đoàn cơ sở |
| Phiếu bị mờ khi thanh toán | Phiếu không áp dụng cho shop đó, đã hết hạn, hết số dư hoặc đã bị thu hồi |
| Báo "còn thiếu …" | Số dư phiếu không đủ trả cả đơn; bớt sản phẩm hoặc chọn phương thức khác |
| Voucher hết hạn / hết lượt | Không dùng được nữa; xem voucher khác ở `/ma-giam-gia` |
| Tìm theo ảnh báo lỗi | Dịch vụ tạm bận — thử lại sau, hoặc dùng ảnh rõ, chụp chính diện, dưới 8 MB |
| Không thấy menu *Mua hộ đoàn viên* | Tài khoản chưa được chỉ định là cán bộ công đoàn; liên hệ Ban tổ chức |
