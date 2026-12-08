# PROGRESS — Chợ Tết Công đoàn 2027

| Phase | Trạng thái | Ghi chú |
|---|---|---|
| 0 | Xong | `GAP_ANALYSIS.md`, `PLAN.md`, `QUESTIONS.md` |
| 1 | Xong | Xem chi tiết bên dưới; đổi thương hiệu giao diện sang "Chợ Tết Công đoàn" (08/12) |
| 2 | Xong | UC04–UC11, UC13–UC16 |
| 3 | Xong | UC28–UC42, UC50–UC52, UC54–UC56, chat với shop và chat với CSKH; bản tin phía sàn của UC17–UC19 (phía shop làm ở Phase 6) |
| 4 | Xong | UC20–UC27 (sổ sách cửa hàng: phiếu kho, thu chi, công nợ, XNT, thống kê), UC44–UC49 (có sẵn, đã đối chiếu); đơn trên sàn tự sinh phiếu xuất / phiếu trả |
| 5 | Xong | Phiếu quà tặng Công đoàn (7.1) + OTP, UC43, UC53, UC35 (có sẵn), giám sát SMS và hạn mức OTP (7.2) |
| 6 | Xong | CRM UC57–UC64 + bản tin phía shop (UC17–UC19); bản tin sàn UC36–UC38 đã có từ ShopHub |
| 7 | Xong | Import 300.000 tài khoản (75,6 giây), tìm kiếm theo ảnh, báo cáo TLĐ, xuất dữ liệu bàn giao. Kiểm thử: 340 unit + toàn bộ integration (353 test trước khi thêm báo cáo / bàn giao, xanh) + test mới, pytest dịch vụ ảnh 3/3 |
| 8 | Xong (chờ build trên EAS) | App Expo `mobile/` — xem mục Phase 8 |
| 9 | Chưa bắt đầu | |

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
| 3.1 Giữ nhật ký ≥ 12 tháng (job dọn theo tham số) | ✅ | |
| UC03 Thêm nhân viên (phòng ban, chức vụ, mật khẩu tạm gửi email/SMS, bắt đổi lần đầu) | ✅ | |
| Chặn tự gán vai trò / gán vai trò toàn quyền (L219) | ✅ | |
| `/api/v1` (alias của `/api`) | ✅ | |
| Badge mã UC ở chế độ Demo (`SITE.MODE = demo`) — admin, seller, web | ✅ | |
| Tách worker | ✅ | Có sẵn: `SH_JOBS_ENABLED=false` cho instance chỉ phục vụ API |
| 4.4 Nhập khoá eSMS / SMTP qua UI, lưu mã hoá | ✅ | |
| Đổi thương hiệu giao diện | ⬜ | Đổi thương hiệu làm một lượt trước khi chụp ảnh minh chứng (~105 chuỗi "ShopHub" ở 3 app, e2e kiểm theo chữ) |

Kiểm thử (08/12): unit 296/296; integration toàn bộ 303/303 + SecurityPolicy 12/12 sau các thay đổi cuối; vitest admin 35, seller 44, web 73.

## Phase 2 — Cửa hàng & danh mục

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| UC13–UC16 Màu / Size / Đơn vị tính / Kệ hàng | ✅ | Một khuôn chung `ShopMasterItem` + danh mục chung `SystemMasterItem` (seed sẵn 19 màu, 23 size, 16 đơn vị, 5 kệ mẫu); seller `/danh-muc/{mau,size,don-vi-tinh,ke-hang}`: tìm kiếm, lọc trạng thái trên URL, phân trang 10/20/50/100, chọn nhiều bật/tắt/xoá, "Thêm từ dữ liệu hệ thống" bỏ qua mục đã có; admin `/danh-muc-chung`. Chưa gắn vào editor sản phẩm (làm cùng UC09) |
| UC04 Quản lý cửa hàng | ✅ | Admin tạo shop (đã duyệt) + tự tạo / gắn tài khoản chủ shop, mật khẩu tạm gửi email/SMS, bắt đổi khi đăng nhập; MST không trùng; tìm theo tên/MST/chủ shop/SĐT, lọc tỉnh, chọn 10/20/50/100 dòng; drawer chi tiết có chi nhánh (+ "Thêm chi nhánh") và nhân viên shop. Hồ sơ pháp lý dạng danh sách để UC07 |
| UC05 Shop liên kết | ✅ | Nhóm liên kết (≥ 2 shop, mỗi shop 1 nhóm, thứ tự, bật/tắt), admin `/shop-lien-ket`; trang shop người mua có khối "Shop liên kết". Dùng chung voucher: Phase 5 (Q16) |
| UC06 Truy cập (người bán) | ✅ | Trang đăng nhập seller: tab mật khẩu (captcha, 2 lớp) + tab mã OTP SMS (cũng qua bước 2 lớp nếu bật), "Quên mật khẩu" (mã → đặt lại, đăng xuất mọi phiên) |
| UC07 Đăng ký tài khoản | ✅ | Seller: "Đăng ký bán hàng" (SĐT → OTP → họ tên + mật khẩu + đồng ý xử lý DLCN) rồi vào form đăng ký shop; MST trùng bị chặn (`TAX_CODE_TAKEN`, hồ sơ bị từ chối không giữ MST); hồ sơ pháp lý dạng danh sách `ShopLegalDocument` (ĐKKD, ATTP, nhãn hiệu, phân phối, công bố CL), Ban tổ chức duyệt/từ chối từng giấy; quên mật khẩu (UC06) |
| UC08 Thông tin tài khoản | ✅ | Thiết lập shop: logo, ảnh bìa (đầu trang), **ảnh chân trang**, mô tả ngắn, **bài giới thiệu rich text** (lọc HTML ở server), hiển thị ở tab "Hồ sơ shop" + chân trang shop; **Hồ sơ pháp lý** tải lại → chờ duyệt lại; **Đổi mật khẩu** (`/doi-mat-khau`) + bắt đổi khi đăng nhập lần đầu bằng mật khẩu tạm |
| UC09 Danh mục hàng hoá | ✅ | Trên nền ShopHub (biến thể 2 tầng, 9 ảnh + video, duyệt sản phẩm, import Excel chạy nền kèm ảnh qua URL). Bổ sung: **mã hàng** (trống → tự sinh `SP…`, duy nhất trong shop), **Hàng Việt Nam** (mặc định theo Xuất xứ), **đơn vị tính / kệ hàng** chọn từ danh mục UC14/UC15, **tồn tối thiểu**, **bảo hành** (tháng + chính sách), **mã vạch** từng SKU, **mã SKU tự sinh** `<mã hàng>-01…`; **QR code** sản phẩm: PNG từng sản phẩm (nút "Tải mã QR") và PDF A4 in hàng loạt (chọn nhiều → "In mã QR"), QR trỏ tới URL chuẩn sản phẩm trên sàn; file mẫu import thêm cột Mã hàng / Hàng Việt Nam / Mã vạch / Bảo hành / Tồn tối thiểu. Giá ưu đãi Chợ Tết: chờ Q14 |
| UC10 Khách hàng / nhà cung cấp | ✅ | `Partner` + `PartnerAddress` (schema `shop`); seller `/doi-tac`: tìm không dấu (`unaccent`) theo tên/mã/SĐT/MST, lọc loại & trạng thái trên URL, phân trang 10/20/50/100, sắp xếp, chọn nhiều đổi trạng thái/xoá, xem chi tiết (drawer), **nhiều địa chỉ** + địa chỉ mặc định, mã tự sinh `KH000001`/`NCC000001`, hạn mức công nợ; **Import Excel** (file mẫu, ≤ 1.000 dòng, báo lỗi theo dòng, trùng mã → cập nhật) và **Xuất Excel**; quyền mới `PARTNER.MANAGE` |
| UC11 Danh mục loại hàng | ✅ | Danh mục của shop thành **cây 3 cấp** (`ParentId`, chặn vòng lặp/quá cấp, không xoá khi còn con), **ánh xạ danh mục sàn**, tìm kiếm không dấu (`?q=`), bật/tắt trạng thái ngay trên bảng; tối đa 200 danh mục/shop |

## Phase 3 — Sàn thương mại

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| UC39 Truy cập (người mua) | ✅ | Thêm đăng nhập bằng **mã đoàn viên** (ô "Số điện thoại / Email / Mã đoàn viên"); tài khoản chờ kích hoạt được báo "chưa kích hoạt" kèm lối tắt `/kich-hoat` (Q20). Sinh trắc học thuộc Phase 8 |
| UC40 Đăng ký tài khoản | ✅ | Cây tổ chức công đoàn `iam.union_organizations` (TLĐ → LĐLĐ tỉnh/CĐ ngành → CĐ cơ sở), hồ sơ đoàn viên `iam.member_profiles` (mã đoàn viên duy nhất, CCCD mã hoá + blind index HMAC cho kiểm trùng), bản ghi đồng ý DLCN `iam.consent_records` (phiên bản chính sách, IP, user-agent). Web `/dang-ky`: chọn tỉnh/xã + tìm công đoàn cơ sở không dấu + mã đoàn viên; SĐT đã import → chuyển sang **kích hoạt** `/kich-hoat` (OTP `Activate` + mật khẩu + đồng ý). Trạng thái "Chưa xác minh đoàn viên" (tham số `ACCOUNT.MEMBER_VERIFICATION`, Q7); admin `/doan-vien`: xác minh / từ chối hàng loạt (lý do), quản lý đơn vị công đoàn (không xoá đơn vị còn con hoặc còn đoàn viên). Quyền mới `IAM.MEMBER.MANAGE` |
| UC41 Thông tin tài khoản | ✅ | Thẻ "Thông tin đoàn viên" trong `/tai-khoan/ho-so`: trạng thái xác minh, đường dẫn đơn vị, đổi công đoàn cơ sở (xác minh lại), mã đoàn viên (khoá khi đã xác minh) |
| UC28 Danh mục hàng hoá (sàn) | ✅ | Trên nền ShopHub (lưới danh mục, lọc giá/thương hiệu/đánh giá/nơi bán). Thêm bộ lọc **"Hàng Việt Nam"** (cờ UC09) ở nhóm "Dịch vụ & khuyến mãi": tham số `vietnam=true`, facet có số đếm, chạy được cả Meilisearch (`vietnamese` filterable) lẫn PostgreSQL dự phòng |
| UC31 Sản phẩm hàng hoá | ✅ | Trên nền ShopHub (gallery ảnh + video, biến thể đổi giá/tồn/ảnh, yêu thích, giỏ, mua ngay, chat kèm thẻ SP). Bảng "Chi tiết sản phẩm" thêm mã hàng, nhãn **Hàng Việt Nam**, đơn vị tính, **bảo hành** (tháng + ghi chú) |
| UC56 Liên hệ — số lượt truy cập | ✅ | Redis HyperLogLog theo ngày (khách duy nhất, id ẩn danh trong trình duyệt được băm), đếm lượt xem trang, tập "đang trực tuyến" 5 phút; việc nền `engage.visit-flush` (`JOB.VISIT_FLUSH_CRON`, mặc định 10 phút) chép vào `engage.visit_stats`. `GET/POST /api/site/visits`; footer web hiện tổng / hôm nay / đang trực tuyến |
| UC30 Sản phẩm nổi bật | ✅ | Bảng `promo.featured_products` (thứ tự, thời gian hiển thị); QTHT/CRM chọn ở Marketing → tab "Sản phẩm nổi bật" (quyền `MARKETING.MANAGE`); `GET /api/home/featured` trả SP được chọn trước rồi bù SP bán chạy cho đủ 12; khối "Sản phẩm nổi bật" trên trang chủ |
| UC35 Voucher | ✅ | Trang `/ma-giam-gia`: voucher của sàn + mọi shop đang hoạt động (`GET /api/vouchers?all=true&q=`), tìm không dấu theo tên/mã/tên shop, lọc sàn/shop, thời hạn (đếm ngược khi < 1 ngày), % đã dùng, **Lấy mã** vào kho voucher, **Mua ngay** (tới SP áp dụng / trang shop / tìm kiếm). Lối tắt "Mã giảm giá" trang chủ trỏ về đây |
| UC29 Tìm kiếm hàng hoá | ✅ | Nền ShopHub (gợi ý, không dấu, trigram, từ khoá hot, sắp xếp). Thêm **lịch sử tìm kiếm trên server** cho người đã đăng nhập (`engage.search_history`, `GET/POST/DELETE /api/account/search-history`, giữ 20 từ khoá, gộp không dấu) dùng chung web ↔ app; lịch sử của khách vãng lai được đẩy lên khi đăng nhập. Tìm theo ảnh: Phase 7 |
| UC32 / UC33 / UC34 | ✅ | Có sẵn trong ShopHub (`products/{id}/related`, `products/{id}/shop-products`, trang shop có khối "Shop liên kết" từ UC05) |
| UC36 Tin tức | ✅ | `content.posts` / `content.post_comments`. Trang `/tin-tuc` (tab Tin tức / Bài viết hàng hoá, tìm kiếm, phân trang), `/tin-tuc/:slug` (tác giả, giờ đăng, lượt xem, số bình luận, sản phẩm gắn kèm). Bình luận phải đăng nhập, từ ngữ cấm (`CONTENT.BANNED_WORDS`, không dấu, nguyên từ) bị che `***`; QTHT ẩn / xoá ở admin → Bản tin → Bình luận |
| UC37 Bài viết nổi bật | ✅ | Cờ "Nổi bật" → khối "Bài viết nổi bật" trên trang chủ |
| UC38 Bài viết banner | ✅ | Cờ "Banner" → slider đầu trang tin tức; banner trang chủ (ShopHub) trỏ được tới `/tin-tuc/{slug}` |
| UC17–UC19 (phía sàn) | ✅ | Admin `/ban-tin` (`SYS.CONTENT.MANAGE`): thêm / sửa / xoá, trình soạn rich text, trạng thái Nháp / Xuất bản / Hẹn giờ, slug tự sinh không trùng, SEO meta, thẻ, sản phẩm gắn kèm; bài chân trang hiện ở footer web. Bài của shop: Phase 6 |
| UC42 / UC50 / UC51 | ✅ | Có sẵn trong ShopHub (sổ địa chỉ 2 cấp tỉnh–xã, yêu thích, giỏ hàng nhóm theo shop có cảnh báo hết hàng / đổi giá) |
| UC52 Mua hàng | ✅ (một phần) | Nền ShopHub (tách đơn theo shop, phí ship theo vùng, idempotency, giới hạn mua / người). Thêm **thời gian dự kiến gửi hàng** (`expectedShipDate` = hôm nay + `ORDER.SHIP_DEADLINE_DAYS` ngày làm việc) ở từng shop trong checkout. Thanh toán bằng phiếu quà tặng + OTP: Phase 5 |
| UC54 Giới thiệu | ✅ | Bài chân trang "Giới thiệu chương trình", "Thông tin tuyển dụng" (dữ liệu mẫu) + trang chính sách sẵn có; nội dung trang mẫu đổi thương hiệu |
| UC55 Chăm sóc khách hàng | ✅ | Trung tâm trợ giúp có tìm FAQ (ShopHub); thêm khối hỗ trợ: **gọi hotline** (`tel:` từ `SITE.HOTLINE`), email, **Chat với CSKH** — hội thoại người mua ↔ nhân viên vận hành (`engage.support_conversations`), hộp thư admin `/cskh` (quyền mới `ENGAGE.SUPPORT.CHAT`, gán cho TLD_OPERATOR và CUSTOMER_SERVICE), nhận xử lý / đóng, SĐT người mua được che |

## Phase 4 — Đơn hàng, kho & tài chính của cửa hàng

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| Mô hình sổ sách | ✅ | Schema `books`: `stock_documents` (+ dòng), `cash_vouchers`, `debt_entries`; `skus.average_cost` (giá vốn bình quân gia quyền). Số phiếu PN/PX/TH/TN/PT/PC + yyMM-số thứ tự theo shop, không dùng lại |
| UC23 Nhập hàng | ✅ | Seller `/nhap-hang`: lập phiếu (NCC bắt buộc, chi nhánh, kệ, dòng SKU tìm theo tên / mã / quét mã vạch, SL, đơn giá, chiết khấu, VAT 0/5/8/10%), **duyệt** (quyền mới `STOCK.APPROVE`) → cộng tồn qua `InventoryWriter`, cập nhật giá vốn bình quân, ghi công nợ phải trả NCC; sửa / xoá / huỷ chỉ khi chờ duyệt; **In phiếu nhập** (PDF mẫu 01-VT), **In barcode** (tem Code 128, số tem = số lượng nhập) |
| UC24 Xuất bán | ✅ | Seller `/xuat-ban`: bán tại cửa hàng / bán sỉ, duyệt → trừ tồn (không cho xuất âm, không lấn phần đơn trên sàn đang giữ — Q21), ghi công nợ phải thu; **đơn trên sàn khi shop xác nhận (chuẩn bị hàng) tự sinh phiếu xuất đã duyệt** `PX<mã đơn>` (không trừ tồn lần hai); lọc "Bán tại cửa hàng / Đơn trên sàn"; **Kết xuất Excel**, in phiếu xuất (02-VT), in barcode |
| UC25 Trả hàng | ✅ | Seller `/phieu-tra-hang`: khách trả (nhập lại kho, giảm phải thu) và trả NCC (xuất kho, giảm phải trả), liên kết phiếu gốc; yêu cầu trả hàng trên sàn (UC49) khi hoàn tiền có nhập lại kho tự sinh phiếu `TH<mã yêu cầu>` |
| UC20 / UC21 Phiếu thu / chi | ✅ | Seller `/thu-chi`: tab Phiếu thu / Phiếu chi / Thống kê; lập, sửa, xoá khi chờ duyệt, **duyệt** (`CASH.APPROVE`, chủ shop) → ghi công nợ đối tác; **In** mẫu 01-TT / 02-TT (TT 133) có số tiền bằng chữ; thống kê tổng thu / chi theo ngày hoặc tháng và theo hình thức |
| UC22 Tổng hợp công nợ | ✅ | Seller `/cong-no`: nợ đầu kỳ, phát sinh tăng / giảm, cuối kỳ (phải thu / phải trả), cảnh báo vượt hạn mức, **sổ chi tiết** từng chứng từ có số dư luỹ kế, thống kê top nợ, nợ quá hạn (`SHOP.DEBT_DUE_DAYS`, mặc định 30 ngày — Q22), xuất Excel. Đối tác đã có chứng từ không xoá được (Q19) |
| UC26 Báo cáo XNT | ✅ | Seller `/xuat-nhap-ton`: hôm nay / tuần / tháng / quý / tuỳ chọn; tổng hợp, theo NCC (NCC của lần nhập gần nhất), theo loại hàng, theo hàng hoá; SL + giá trị (giá vốn bình quân); neo theo tồn hiện tại nên luôn khớp tồn thực tế; xuất Excel / PDF |
| UC27 Thống kê | ✅ | Doanh số / doanh thu theo biểu đồ: trang `/phan-tich` (ShopHub). Thêm `/thong-ke`: **doanh thu nhân viên** (biểu đồ cột chồng top 5 + bảng doanh thu, hàng trả, doanh thu thuần, giá vốn, lãi gộp) và **đơn hàng cảnh báo** (quá hạn xác nhận 24h, quá hạn gửi, quá hạn giao, khiếu nại / trả hàng, yêu cầu huỷ; sản phẩm bị huỷ nhiều 30 ngày) |
| UC44–UC49 Đơn hàng người mua | ✅ | Có sẵn trong ShopHub, đã đối chiếu: huỷ đơn hoàn voucher shop / sàn và xu (`GiveBackPromotionsAsync`), mua lại, đánh giá, trả hàng; UC49 nối với UC25 như trên |
| Kiểm thử | ✅ | Unit: Code 128, số tiền bằng chữ, dòng phiếu; integration `BooksTests` (nhập → duyệt → giá vốn → xuất → thu chi → công nợ → XNT → doanh thu nhân viên, cách ly shop, đơn sàn → phiếu xuất) |

## Phase 5 — Voucher, phiếu quà tặng Công đoàn, OTP, mua hộ

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| Mô hình dữ liệu | ✅ | Schema `gift`: `gift_voucher_batches` (đợt), `gift_vouchers` (mã 16 ký tự `CD…` có ký tự kiểm tra, một phiếu / đoàn viên / đợt, số dư ≥ 0), `gift_voucher_transactions` (chi / hoàn theo đơn, người đặt hộ), `gift_settlements` (kỳ đối soát). Đơn hàng thêm người được mua hộ (`proxy_for_*`); sổ cái thêm tài khoản "Phiếu quà tặng Công đoàn (TLĐ chi trả)" |
| 7.1 Đợt phát hành (QTHT) | ✅ | Admin `/phieu-qua-tang`: tạo / sửa (đợt đã phát hành chỉ sửa tên, mô tả, gia hạn), mệnh giá, hiệu lực, dùng một lần / nhiều lần (Q1), phạm vi cửa hàng (Q24), gửi SMS; **phát hành** theo danh sách SĐT / mã đoàn viên, theo đơn vị công đoàn (gồm cấp dưới) hoặc toàn bộ — chỉ đoàn viên đủ điều kiện, đã xác minh / do công đoàn nhập; thông báo in-app + SMS tuỳ chọn; thu hồi đợt / từng phiếu; tra cứu phiếu, lịch sử dùng. Quyền mới `PROMO.GIFT.VIEW` / `PROMO.GIFT.MANAGE` |
| 7.1 Thanh toán + OTP | ✅ | Checkout phương thức "Phiếu quà tặng Công đoàn": chọn phiếu, gửi OTP tới SĐT chủ phiếu (`OtpPurpose.GiftVoucher`), xác thực → vé dùng một lần, trừ số dư trong cùng giao dịch đặt hàng (khoá theo phiếu); phân bổ nhiều phiếu, phiếu giới hạn cửa hàng dùng trước; phải đủ cả đơn (Q23); không dùng chung mã của sàn (Q2) |
| 7.1 Hoàn phiếu | ✅ | Huỷ đơn / trả hàng hoàn số dư vào phiếu đã trừ (phiếu hết hạn được gia hạn `GIFT.REFUND_GRACE_DAYS`, mặc định 7 ngày — Q3) |
| 7.1 Đối soát với cửa hàng | ✅ | Tab "Đối soát cửa hàng": giá trị phiếu đã dùng / hoàn / thuần theo cửa hàng và kỳ, xuất Excel, lập kỳ đối soát, đánh dấu đã thanh toán (Q26) |
| 7.1 Báo cáo cho TLĐ | ✅ | Tab "Báo cáo": số phiếu / giá trị phát hành, đoàn viên đã kích hoạt, đã dùng, còn lại, đã hết hạn; theo tỉnh, theo đơn vị công đoàn, top cửa hàng, theo ngày |
| UC43 Kho voucher | ✅ | Web `/tai-khoan/voucher`: mục phiếu quà tặng (số dư, đếm ngược hạn dùng, lịch sử), cạnh voucher shop / sàn đã lưu |
| UC53 Mua hộ, nhận hộ | ✅ | Admin chỉ định cán bộ công đoàn (cột "Cán bộ công đoàn" ở `/doan-vien`). Web `/tai-khoan/mua-ho`: tìm đoàn viên trong đơn vị mình quản lý (tên / SĐT / mã), chọn → mua hàng với địa chỉ của đoàn viên (đổi được), phiếu quà tặng của đoàn viên với OTP gửi tới **SĐT của đoàn viên**; đơn ghi rõ người đặt hộ; theo dõi đơn đã đặt hộ. Ngoài phạm vi → 404. Đặt gộp nhiều đoàn viên: chưa (Q25) |
| UC35 Voucher | ✅ | Có sẵn trong ShopHub (danh sách, tìm, đếm ngược, lấy mã, mua ngay) |
| Kiểm thử | ✅ | Unit `GiftVoucherTests` (mã, phân bổ, dùng một lần, hoàn + gia hạn, sửa đợt); integration `GiftVoucherTests` (OTP → thanh toán → huỷ hoàn phiếu và sổ cái → đối soát → báo cáo → thu hồi; cán bộ mua hộ với OTP của đoàn viên, phạm vi) |
| 7.2 Nhật ký SMS | ✅ | Mọi tin qua `TrackedSmsSender` (bọc nhà cung cấp) ghi `sys.sms_messages`: SĐT, mục đích (OTP đăng ký / đăng nhập / phiếu quà tặng…, báo nhận phiếu, thông tin tài khoản, thông báo), nội dung **đã che OTP** (mật khẩu tạm che ở nguồn), client_id (id của ta, gửi sang eSMS làm `RequestId`), request_id (SMSID của nhà cung cấp), trạng thái, số lần gửi, độ trễ gửi / tới máy (ms). Gửi lại từ outbox cập nhật đúng bản ghi cũ |
| 7.2 Báo cáo trạng thái (webhook) | ✅ | `POST /api/sms/callback/{provider}?token=…` (JSON, mảng JSON hoặc form): xác thực mã bí mật `SMS.CALLBACK_TOKEN` (nhập ở màn Khoá bí mật, không có thì webhook trả 404) + danh sách IP `SMS.CALLBACK_IPS`; tìm tin theo request_id hoặc client_id; báo thất bại đến muộn không ghi đè "đã tới máy". eSMS tự nhận `CallbackUrl` khi có `SH_CALLBACK_BASE_URL` (Q27) |
| 7.2 Hạn mức OTP | ✅ | Ngoài chờ gửi lại / số mã mỗi giờ / số lần nhập sai sẵn có: **mỗi ngày cho một SĐT** (`AUTH.OTP_MAX_PER_DAY`, 10), **mỗi giờ cho một IP** (`AUTH.OTP_MAX_PER_IP_HOUR`, 30), **toàn hệ thống mỗi phút** (`AUTH.OTP_MAX_SYSTEM_PER_MINUTE`, 12.000 = 200 tin/giây); chạm hạn mức IP / hệ thống ghi cảnh báo vào log (Loki). Captcha trước khi gửi OTP và cảnh báo Prometheus: Phase 9 |
| 7.2 Màn hình giám sát | ✅ | Admin `/giam-sat-sms` (quyền mới `SYS.SMS.VIEW`, cấp cho TLĐ và Vận hành): tổng / tới máy / chờ báo cáo / thất bại, độ trễ trung bình, tỉ lệ gửi trong 5 giây, **gói SMS còn lại** (`SMS.PACKAGE_QUOTA` 600.000 tin từ `SMS.PACKAGE_START`), biểu đồ theo ngày, theo mục đích, số điện thoại nhận nhiều tin bất thường 24 giờ, tra cứu tin theo SĐT / trạng thái / mục đích. Kiểm thử: unit `SmsMonitorTests`, integration `SmsMonitorTests` |

## Phase 6 — CRM, bản tin

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| UC17–UC19 phía cửa hàng | ✅ | Seller `/ban-tin` (quyền `MARKETING.MANAGE`): thêm / sửa / xoá, tìm, lọc loại / trạng thái, rich text (làm sạch HTML ở server), Nháp / Xuất bản / Hẹn giờ, thẻ, SEO, **bài viết hàng hoá chỉ gắn sản phẩm của shop** (chọn bằng hộp chọn sản phẩm); ô nổi bật / banner trang chủ vẫn là của sàn. Web trang shop: tab **Tin tức** (bài của shop) và dải liên kết **bài chân trang của shop**; bài của shop cũng hiện ở `/tin-tuc`. Admin xem bài của các shop (lọc "Bài của các shop"). Integration `SellerPostTests` (cách ly shop, quyền, sản phẩm shop khác bị chặn) |
| UC60 Danh sách khách hàng | ✅ | Admin `/crm/khach-hang` (quyền `CRM.CUSTOMER.VIEW` / `CRM.CUSTOMER.MANAGE`, gán cho CRM_MANAGER, MARKETING; TLD_ADMIN chỉ xem): lọc trạng thái / hạng / khoảng chi tiêu, tìm không dấu theo tên, SĐT, email, mã đoàn viên, sắp xếp, phân trang; SĐT che trong danh sách. **Hồ sơ 360°** (drawer): tài khoản, công đoàn, chi tiêu, đơn hoàn thành / huỷ, voucher đã dùng, phiếu quà tặng, yêu thích; sửa trạng thái / thẻ / ghi chú. **Lịch sử mua hàng**, **voucher đã dùng** (phân trang). **Thêm mới** (tạo tài khoản đoàn viên chờ kích hoạt), **Import Excel** (tệp mẫu, SĐT có sẵn → cập nhật, mới → tạo; lỗi theo dòng), **Xuất Excel** theo bộ lọc |
| UC61 Trạng thái khách hàng | ✅ | `/crm/trang-thai`: thêm / sửa / xoá / tìm, màu theo bảng màu; mã không trùng; không xoá trạng thái đang có khách hàng. Mặc định: Mới, Tiềm năng, Thân thiết, Ngừng hoạt động |
| UC62 Hạng khách hàng | ✅ | `/crm/hang`: thêm / sửa / xoá / tìm; điều kiện chi tiêu + số đơn, quyền lợi, biểu tượng, màu. **Việc nền đêm** `crm.customer-ranking` (tham số `JOB.CUSTOMER_RANKING_CRON`, mặc định 01:30) + nút "Xếp hạng ngay". Mặc định: Thành viên, Bạc, Vàng, Kim cương. Xoá hạng → khách của hạng đó bỏ hạng, đêm xếp lại (Q28) |
| UC58 Khuyến mãi (voucher) | ✅ | Admin `/voucher`: thêm, **xem / sửa**, tìm, lọc trạng thái (sắp / đang / đã kết thúc / đã dừng) và loại; **đối tượng** theo đơn vị công đoàn (gồm đơn vị con), tỉnh của đoàn viên, hạng khách hàng CRM (Q29) — kiểm tra ở checkout và kho voucher; **xem người dùng đã sử dụng** (drawer, SĐT che); **khoá giá trị** (loại, mức giảm, trần, đơn tối thiểu) khi đã có lượt dùng; **xoá** khi chưa ai dùng (gỡ khỏi kho voucher); **dừng / bật lại**. Integration `CrmVoucherTests` |
| UC59 Chương trình Flash Sale | ✅ | Admin `/crm/flash-sale`: danh sách tìm theo tên, lọc trạng thái; **tạo** (tên, ngày, giờ theo FLASH.SLOT_HOURS, tiêu chí shop đăng ký); chi tiết: **thêm sản phẩm của mọi shop** (tìm SKU không dấu, giá Flash < giá bán, số suất, giới hạn / người — chạy ngay), duyệt đăng ký của shop, gỡ sản phẩm chưa bán, đổi tên; **sao chép** sang khung khác (sản phẩm chờ duyệt, Q30); **huỷ / mở lại** (giá Flash tắt / bật ngay); **xoá** khi chưa bán. Trang chủ đã có đồng hồ đếm ngược + thanh "đã bán", trừ suất bằng Redis. Integration `CrmFlashSaleTests` |
| UC57 Truy cập hệ thống (CRM) | ✅ | Đăng nhập admin (chính sách ATTT như UC01), vai trò `CRM_MANAGER` có đủ quyền khuyến mãi, Flash Sale, khách hàng, chiến dịch, landing page; nhóm menu "CRM" theo quyền |
| UC63 Danh sách chiến dịch | ✅ | Admin `/crm/chien-dich`: danh sách tìm / lọc trạng thái; thêm / sửa (mục tiêu, thời gian, **tập khách hàng theo bộ lọc CRM** — trạng thái, hạng, đơn vị công đoàn, tỉnh, chi tiêu — đếm trực tiếp; kênh in-app / push / SMS / email; voucher + landing page gắn kèm); **gửi ngay** (nền qua outbox, theo lô 1.000) hoặc **hẹn giờ** (job `crm.campaign-dispatch`); huỷ, xoá; chi tiết **thống kê** người nhận / mở / click (`?cmp=` trên link) / đơn phát sinh / giá trị / lượt dùng voucher (Q31). Integration `CrmCampaignTests` |
| UC64 Landing page | ✅ | Admin `/crm/landing-page`: **trình dựng khối** (banner, lưới sản phẩm, voucher, flash sale, văn bản, ảnh, nút CTA, sản phẩm shop đăng ký — thêm, sắp xếp, xoá), lưu JSON; **xem trước desktop / mobile** (link xem trước bí mật, chưa bật vẫn xem được); xoá; **lượt xem**. Sàn: `/lp/{slug}` (và `/su-kien/{slug}`) render bằng React. Integration `CrmCampaignTests` |

## Phase 7 — Dữ liệu & báo cáo

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| Mục 8 Import tài khoản đoàn viên | ✅ | Admin `/doan-vien/import`: tệp mẫu .xlsx, tải lên **.csv (UTF-8, dấu phẩy / chấm phẩy) hoặc .xlsx**, tối đa 400.000 dòng / 80 MB (kiểm tra magic bytes; Nginx cho riêng endpoint này 81 MB). Chạy nền (Hangfire, `iam.import_jobs`): kiểm tra định dạng (chuẩn hoá SĐT +84 → 0, email, CCCD 12 số, ngày sinh), **đơn vị công đoàn phải tồn tại**, tỉnh / xã theo danh mục 2 cấp, **trùng trong tệp**; mỗi lô **5.000 dòng COPY nhị phân vào bảng tạm** → đánh dấu trùng SĐT / email / CCCD (blind index) / mã đoàn viên với DB → `INSERT … SELECT` vào `iam.users` (Chờ kích hoạt, không mật khẩu) + `iam.member_profiles` (CCCD mã hoá). **Tiến độ realtime** (%, cập nhật mỗi lô, trang tự làm mới 2 giây), **tải file lỗi** (CSV, lý do từng dòng, CCCD che). Tuỳ chọn **gửi SMS mời kích hoạt** (hỏi xác nhận, tính vào hạn mức SMS). Đo: **300.000 dòng trong 75,6 giây** (`MemberImportTests.Import_of_300k…`, chạy với `SH_PERF_IMPORT=1`). Dữ liệu giả: `SH_SEED=perf SH_PERF_MEMBERS=300000` sinh đoàn viên tên tiếng Việt qua đúng đường import (thay cho lệnh `seed --members` dùng Bogus) |
| 7.3 Tìm kiếm theo ảnh (UC29) | ✅ | Dịch vụ `image-search/` (Python 3.12 + FastAPI): **open_clip ViT-B-32** (CPU, trọng số đóng sẵn trong image) + **FAISS** `IndexFlatIP` lưu trên volume (không pgvector); `POST /search` (top-K productId + điểm), `/index`, `/remove`, `/reindex` (chạy nền), `/health`; khoá chia sẻ `X-Api-Key`, chỉ tải ảnh từ MinIO nội bộ (chống SSRF), giới hạn 8 MB; Dockerfile non-root + healthcheck; pytest 3 test (bộ nhúng nhẹ `EMBEDDER=simple`), có job CI. Backend: mọi thay đổi sản phẩm (outbox `search.sync.products`) → **Hangfire job** cập nhật vector ảnh bìa (sản phẩm ẩn/xoá bị gỡ); `POST /api/search/image` (UC29, kiểm tra magic bytes, rate limit, 503 khi dịch vụ tắt/lỗi); `POST /api/admin/search/image-reindex`. Web: nút camera trong ô tìm kiếm → trang `/tim-kiem-theo-anh` (xem trước ảnh, chọn ảnh khác, lưới kết quả theo độ giống) |
| Mục 11 Báo cáo cho TLĐ | ✅ | Admin **Báo cáo** (cùng bảng + biểu đồ + xuất Excel/PDF của ShopHub) thêm 5 báo cáo: **Đoàn viên theo tỉnh / thành** và **theo đơn vị công đoàn** (đã import / đã kích hoạt / tỉ lệ / tự đăng ký / đã mua hàng — gồm đơn mua hộ), **Đoàn viên theo thời gian** (tài khoản mới, bắt đầu mua theo ngày/tuần/tháng), **Voucher Công đoàn theo tỉnh** (phát hành / đã dùng / mệnh giá / dùng trong kỳ / số dư), **Đơn mua hộ theo cán bộ công đoàn** (UC53). Đã có sẵn: GMV theo thời gian / ngành hàng / tỉnh, top shop, top sản phẩm, huỷ / trả, đối soát voucher Công đoàn theo shop, giám sát SMS (đã dùng / còn lại). Gom nhóm chạy trong SQL (300.000 đoàn viên không nạp vào bộ nhớ) |
| Mục 11 Xuất dữ liệu bàn giao | ✅ | Admin `/ban-giao-du-lieu` (quyền mới `SYS.DATA.HANDOVER`, gán sẵn cho TLD_ADMIN): job nền tạo ZIP gồm **CSV từng bảng nghiệp vụ** (COPY, UTF-8, dòng tiêu đề), **SCHEMA.md** (cột, kiểu, bắt buộc, số dòng từng bảng) và **database.dump** (pg_dump, đã kiểm tra đọc lại). Không xuất cột mật khẩu / khoá / token / OTP / hash và bảng phiên, OTP, outbox. Tạo và tải đều ghi nhật ký (`handover`); tải chỉ nhận tên tệp có trong danh sách (chống path traversal). Q32 |

## Phase 8 — Ứng dụng di động

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| App người mua (spec 9) | ✅ | `mobile/`: Expo SDK 58 + Expo Router + React Query, cùng API với web. 5 tab (Trang chủ, Danh mục, Thông báo, Giỏ hàng, Tôi); chi tiết sản phẩm (UC31–UC32), tìm kiếm (UC29) + **tìm bằng ảnh qua camera** + **quét QR** sản phẩm (UC09 → app), giỏ hàng đồng bộ web (UC51), thanh toán COD / **e-voucher Công đoàn có OTP SMS** + thời gian giao dự kiến + Idempotency-Key (UC52, 7.1), đơn mua theo tab + hành trình + huỷ / đã nhận / mua lại (UC44–UC49), kho voucher (UC43), thông báo in-app + **push FCM** (đăng ký token thiết bị), đăng nhập **mật khẩu / OTP SMS / vân tay – Face ID** (UC39), **deep link** `chotetcongdoan://product/{id}`, **cache offline** trang chủ / danh mục (React Query persist), ảnh cache đĩa. Kiểu dữ liệu danh mục import thẳng từ `web/src/types.ts`. Kiểm thử: `tsc` sạch, 5 unit test (định dạng, QR, deep link), **bundle Android Hermes 3 MB build được** (`expo export`), job CI riêng. `eas.json` 3 profile (development / preview APK / production AAB + iOS), README hướng dẫn phát hành Google Play / App Store. Chưa có: build thật trên EAS (cần tài khoản Expo, Apple Developer, Firebase của chủ đầu tư), mua hộ UC53 trên app (đang dùng web), icon thương hiệu |
