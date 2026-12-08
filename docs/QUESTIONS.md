# Câu hỏi cần chủ đầu tư / anh xác nhận (TODO-CONFIRM)

| # | Chủ đề | Câu hỏi | Giả định đang dùng |
|---|---|---|---|
| Q1 | E-gift voucher | Voucher dùng một lần (hết giá trị dù đơn nhỏ hơn) hay dùng nhiều lần đến hết số dư? | Cấu hình theo từng đợt phát hành; mặc định dùng nhiều lần |
| Q2 | E-gift voucher | Được cộng nhiều e-gift voucher trong một đơn và kết hợp với voucher shop/sàn không? | Được cộng nhiều e-gift; được kết hợp voucher shop, không kết hợp voucher sàn |
| Q3 | E-gift voucher | Huỷ đơn / trả hàng sau khi voucher hết hạn thì hoàn thế nào? | Hoàn số dư và gia hạn thêm 7 ngày |
| Q4 | E-gift voucher | Ai chi tiền cho shop (TLĐ chuyển khoản theo kỳ đối soát?) và chu kỳ đối soát? | Đối soát theo tuần, xuất Excel, TLĐ đánh dấu đã thanh toán |
| Q5 | E-gift voucher | Đoàn viên được tặng/chuyển voucher cho người khác không? | Không |
| Q6 | Đoàn viên | Nguồn dữ liệu cây tổ chức công đoàn (TLĐ → LĐLĐ tỉnh/ngành → CĐ cơ sở) lấy từ đâu, định dạng nào? | Import Excel do TLĐ cung cấp |
| Q7 | Đoàn viên | Tự đăng ký có cần CĐ cơ sở xác minh mới được mua không? | Có, cấu hình được; mặc định được mua nhưng không nhận e-gift voucher khi chưa xác minh |
| Q8 | Mua hộ (UC53) | Cán bộ CĐ được mua hộ đoàn viên ở đơn vị cấp dưới không, hay chỉ đơn vị mình? | Đơn vị mình và các đơn vị con |
| Q9 | Hạ tầng | Bản FEP và nhà cung cấp cloud cụ thể? FEP có `btree_gist`, collation ICU `vi-VN-x-icu` không? | Bỏ `btree_gist`; collation có dự phòng sang `C` + `unaccent` |
| Q10 | Tìm kiếm | Có được dùng Meilisearch (thành phần ngoài danh sách stack của HSMT) không? | Giữ Meilisearch, tắt được bằng cấu hình để chạy thuần PostgreSQL |
| Q11 | SMS | Nhà cung cấp SMS brandname đã chọn (VNPT, Viettel, eSMS, SpeedSMS)? Brandname đăng ký? | eSMS + SpeedSMS làm 2 cài đặt mẫu |
| Q12 | Thanh toán | Ngoài e-gift voucher và COD, có cần cổng thanh toán thật (VNPay…) trong đợt này không? | Giữ cổng giả lập của ShopHub + interface |
| Q13 | Mobile | Tài khoản Apple Developer / Google Play đứng tên đơn vị nào? | Của TLĐ hoặc Bluestar, cần cấp trước Phase 8 |
| Q14 | Giá | "Giá ưu đãi Chợ Tết" là giá cố định của sản phẩm trong thời gian chương trình hay một chương trình khuyến mãi riêng? | Trường giá riêng trên SKU, có hiệu lực theo thời gian chương trình |
| Q15 | Danh mục | Màu/size/đơn vị/kệ đã gắn vào sản phẩm hoặc phiếu kho thì có được xoá (ẩn) không? | Hiện cho xoá mềm; khi Phase 4 gắn kho/kệ vào phiếu sẽ chặn xoá mục đang dùng và chỉ cho "Ngừng hoạt động" |
| Q16 | Shop liên kết | "Cho phép dùng chung voucher" giữa các shop liên kết: voucher của một shop áp dụng cho sản phẩm của cả nhóm, hay chỉ voucher do nhóm phát hành? | Voucher shop có tuỳ chọn "áp dụng cho cả nhóm liên kết", mặc định tắt |
| Q17 | Hồ sơ pháp lý | Khi cửa hàng đã duyệt tải lại giấy tờ (chờ duyệt lại), cửa hàng có bị tạm ngừng bán không? Giấy tờ hết hạn thì xử lý thế nào? | Vẫn bán bình thường; giấy hết hạn chỉ cảnh báo cho Ban tổ chức |
| Q18 | Loại hàng | Danh mục loại hàng của shop tối đa bao nhiêu cấp / bao nhiêu mục? | 3 cấp, 200 mục mỗi shop |
| Q19 | Khách hàng / NCC | Đối tác đã phát sinh phiếu nhập/xuất/thu/chi thì có được xoá không? | Không, chỉ cho "Ngừng hoạt động" (áp dụng khi Phase 4 có chứng từ) |
| Q20 | Đoàn viên | Đăng nhập bằng SĐT đã được import nhưng chưa kích hoạt: có được báo rõ "chưa kích hoạt" (lộ việc SĐT có trong danh sách) để hướng dẫn kích hoạt không? | Có — báo rõ và dẫn tới trang kích hoạt |
| Q21 | Kho (UC23–UC26) | Có cho phép xuất âm kho không? Giá trị trong báo cáo xuất nhập tồn tính theo phương pháp nào? | Không cho xuất âm (tồn dùng chung với đơn trên sàn); giá vốn bình quân gia quyền, giá trị XNT theo giá vốn bình quân hiện tại |
| Q22 | Công nợ (UC22) | Khách mua trên sàn có được tính công nợ không? Hạn thanh toán công nợ bao nhiêu ngày? | Không — chỉ khách hàng / NCC trong danh mục đối tác; hạn mặc định 30 ngày (tham số SHOP.DEBT_DUE_DAYS) |
| Q23 | E-gift voucher | Phiếu quà tặng có được trả một phần đơn, phần còn lại trả COD / chuyển khoản không? | Không — số dư phiếu (cộng nhiều phiếu) phải đủ cả đơn, giống thanh toán bằng ví; thiếu thì chọn thêm phiếu hoặc bớt hàng |
| Q24 | E-gift voucher | Phạm vi dùng phiếu: theo danh sách cửa hàng, theo danh mục hàng? | Hỗ trợ "mọi cửa hàng" hoặc danh sách cửa hàng theo đợt; chưa hỗ trợ giới hạn theo danh mục hàng |
| Q25 | Mua hộ (UC53) | Giới hạn mua / người tính cho cán bộ đặt hộ hay cho đoàn viên được mua hộ? Có cần đặt hộ gộp nhiều đoàn viên một lần? | Tính theo tài khoản đặt hàng (cán bộ); đặt hộ từng đoàn viên một (mỗi đoàn viên một lần checkout), chưa làm đặt gộp |
| Q26 | E-gift voucher | TLĐ thanh toán giá trị phiếu cho cửa hàng thế nào? | Cửa hàng được ghi nhận doanh thu như đơn trả trước (sổ cái: TLĐ chi trả → phải trả cửa hàng); màn đối soát lập kỳ theo cửa hàng và đánh dấu đã thanh toán kèm số chứng từ |
| Q27 | SMS (7.2) | Mã trạng thái trong báo cáo gửi tin của nhà cung cấp SMS (eSMS `SendStatus`) nghĩa là gì? Nhà cung cấp gửi báo cáo từ những IP nào? | Tạm hiểu `5` = tới máy, `3`/`4`/`6` = thất bại, còn lại = đang chờ; danh sách IP cấu hình ở tham số `SMS.CALLBACK_IPS` khi có hợp đồng |
| Q28 | CRM (UC60, UC62) | Khách hàng CRM gồm những ai? Hạng tính theo chi tiêu trong bao lâu? | Khách hàng = tài khoản đoàn viên (có hồ sơ đoàn viên), kể cả tài khoản chờ kích hoạt do CRM thêm / nhập Excel. Hạng = hạng cao nhất mà khách đạt **cả** chi tiêu tối thiểu **và** số đơn hoàn thành tối thiểu trong `MEMBER.WINDOW_DAYS` ngày (mặc định 180), cùng quy tắc chi tiêu với hạng thành viên của voucher; xếp lại mỗi đêm |
| Q29 | Voucher (UC58) | Voucher chọn nhiều loại đối tượng (đơn vị công đoàn + tỉnh + hạng) thì đoàn viên phải thoả tất cả hay một trong số đó? | Phải thoả **từng loại** đã chọn (trong mỗi loại thoả một giá trị là đủ); chọn LĐLĐ tỉnh / ngành là gồm cả công đoàn cơ sở trực thuộc |
| Q30 | Flash Sale (UC59) | Sao chép chương trình: sản phẩm có tự chạy ở khung mới không? | Sản phẩm sao chép ở trạng thái **chờ duyệt** (giá bán, tồn kho có thể đã đổi); CRM duyệt từng sản phẩm. Chương trình đã có đơn chỉ huỷ được, không xoá |
| Q31 | Chiến dịch (UC63) | Tài khoản đoàn viên đã import nhưng chưa kích hoạt có nhận chiến dịch không? Kênh push đi theo cài đặt thông báo của người dùng hay bắt buộc? | Có (SMS / email — vd. mời kích hoạt); tài khoản bị khoá thì không. In-app + push đi chung một thông báo, push theo cài đặt "Khuyến mãi" của người dùng. "Đã mở" = đọc thông báo in-app; "đơn phát sinh" = đơn không huỷ của người nhận từ lúc gửi tới hết chiến dịch |
| Q32 | Bàn giao dữ liệu (mục 11) | Gói bàn giao có cần số CCCD đã giải mã không? Có cần kèm tệp ảnh (MinIO) không? | CSV giữ CCCD dạng mã hoá như trong CSDL (khoá giải mã bàn giao riêng theo biên bản), không xuất mật khẩu / OTP / token; ảnh sao lưu MinIO theo quy trình `docs/VAN_HANH.md`, không gộp vào ZIP |
| Q33 | Hạ tầng, DR (mục 10) | RPO / RTO yêu cầu khi chuyển sang trung tâm dữ liệu dự phòng? Dịch vụ CSDL của nhà cung cấp có hỗ trợ standby nhận WAL và PITR trên FEP không? Lớp lưu trữ ReadWriteMany nào có sẵn? | Đề xuất RPO ≤ 15 phút, RTO ≤ 2 giờ (`docs/VAN_HANH.md` mục 7); bản dump và bản xuất bàn giao trên PVC RWX `api-backups`, chép ra kho khác vùng hằng ngày |
| Q34 | App di động (mục 9) | Tài khoản phát hành (Apple Developer, Google Play Console, Expo, Firebase) đứng tên ai? Tên miền production cho deep link / API? | Phát hành dưới tài khoản của chủ đầu tư; `eas.json` để miền mẫu, thay khi có miền thật |
