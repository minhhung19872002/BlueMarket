# PHASE 17 — Đối chiếu lại từng dòng Chương V HSMT (bổ sung cho Phase 16)

> Đợt việc do phiên rà soát gửi sang ngày 11/12/2026 (theo yêu cầu chủ dự án). Làm **sau** nhóm A–B của Phase 16
> (tiền phiếu quà tặng, mua hộ). Lỗi ghi tiếp vào `docs/08-so-loi.md` sau mã cuối cùng Phase 16 dùng.

## 0. Vì sao có phase này

`docs/11-doi-chieu-hsmt.md` ghi 395 ✅ / 14 🟡 / 0 ❌. Đợt rà độc lập đọc bảng use-case Chương V (trang 70–83) và mục
3.1, 3.2.3–3.2.6 từng dòng rồi tìm trong mã:

- Không thiếu chức năng nào: mọi hành động con UC01–UC64 có nút thật ở đúng ứng dụng, gọi endpoint thật.
- Nhưng ✅ nói quá: ~20 hành động con UC01–UC19 không có phép thử; UC20–UC27 chỉ có 3 phép thử tích hợp và có lỗi
  tiền / tồn kho thật; ATTT cấp độ 2 có năm chỗ chỉ đáp ứng ở một nửa ứng dụng.

Luật: đi đúng thứ tự Chương V. Mỗi mục: (1) tái hiện trước — không tái hiện được thì ghi "không tái hiện, lý do";
(2) phép thử đỏ trước, xanh sau; (3) sửa; (4) cập nhật đúng dòng docs/11 với tên phép thử có thật. Cuối phase thêm phép
thử quét: mọi tên phép thử ở cột "Bằng chứng" của docs/11 phải tồn tại trong mã kiểm thử.

## A. Quản trị hệ thống (UC01–UC05)
1. UC02 Sửa / Xoá nhóm quyền: IT cho PUT/DELETE /api/admin/roles/{id} (token mới mang quyền mới; xoá vai trò hệ thống / còn người dùng bị chặn; vai trò rỗng xoá được).
2. UC02 Tìm kiếm: đưa `q` (không dấu) xuống máy chủ, kèm IT.
3. UC04 Thêm shop chi nhánh: không đổi mô hình; ghi câu hỏi QUESTIONS ("chi nhánh" là kho phụ hay shop con?), giải trình trong docs/11.
4. UC04 Xem danh sách: mặc định lọc "Tất cả" thay vì "Chờ duyệt".

## B. Quản lý cửa hàng (UC06–UC27)
### B.I–III (UC06–UC19)
5. UC08: shop tự sửa thông tin không cần thẩm định; trường pháp lý (MST, tên pháp nhân) sửa → chờ duyệt. IT.
6. UC08 ảnh đầu trang: IT đặt ảnh bìa → trang shop công khai trả đúng URL; e2e web trên /shop/:id.
7. UC09 tìm kiếm hàng hoá (seller): IT phía máy chủ.
8. UC13–UC16 Sửa: IT tham số hoá 4 loại (sửa, trùng tên bị chặn, shop khác 404).
9. UC13–UC16 Thêm từ dữ liệu có sẵn: tham số hoá 4 loại + bỏ qua mục đã có. Lỗi: kệ chép từ hệ thống mang chi nhánh null → bắt chọn chi nhánh, đỏ trước.
10. UC17–UC19 Sửa + Tìm bài viết (seller) cho 3 loại; ảnh đại diện bài viết đổi từ ô URL sang tải ảnh.

### B.IV Tài chính (UC20–UC22)
11. Phiếu thu/chi đã duyệt: IT sửa / xoá → 4xx, công nợ không đổi.
12. Thêm "Huỷ phiếu" thu/chi đã duyệt: bút toán đảo, lý do, quyền riêng, nhật ký; công nợ về đúng số.
13. UC22 vs UC24: ghi quy ước đơn sàn / bán lẻ không sinh công nợ + phép thử khẳng định.

### B.V Xuất nhập hàng (UC23–UC25) — lỗi tồn kho thật
14. Duyệt phiếu kho đồng thời: duyệt có điều kiện trạng thái (hoặc xmin), khoá tồn SKU khi tính giá vốn, giá vốn decimal. Phép thử song song (≥3) cho bán lẻ không đối tác, trả hàng không đối tác, phiếu nhập tổng 0, hai phiếu nhập cùng SKU.
15. UC25: phép thử duyệt phiếu trả NCC và khách trả.
16. UC25 Thêm/Sửa: bắt buộc phiếu gốc, số trả ≤ đã xuất/nhập trừ đã trả, giữ liên kết khi sửa.
17. UC24 đơn sàn: huỷ ở ReadyToShip / hoàn về / trả hàng chỉ hoàn tiền → chứng từ đảo cho mọi lối; phép thử từng lối.
18. In barcode: SKU có dấu → 500; chuẩn hoá hoặc chặn; phép thử kiểm tệp là PDF thật (%PDF).

### B.VI Báo cáo và thống kê (UC26–UC27)
19. UC26 XNT: giá trị theo chứng từ thật trong kỳ (không dùng giá vốn hôm nay); phép thử 2 kỳ giá khác nhau + SQL kiểm chứng độc lập.
20. UC26 XNT theo NCC: chia theo NCC thật từng chứng từ; phép thử SKU nhập từ 2 NCC.
21. UC26 nhóm theo loại hàng / hàng hoá, xuất Excel: phép thử kiểm nội dung tệp.
22. UC27 doanh số vs doanh thu: thống nhất định nghĩa, ghi docs, phép thử so với một truy vấn kiểm chứng.
23. UC27 doanh thu nhân viên: chọn nhân viên bán trên phiếu; trả hàng ghi đúng nhân viên lượt bán gốc. Phép thử.
24. UC27 đơn cảnh báo: mỗi đơn một loại theo ưu tiên, bỏ trần im lặng; phép thử đủ 5 loại.

## C. Sàn thương mại (UC28–UC56)
25. UC43 "Mua ngay với voucher": mang mã tới checkout và áp sẵn (web + mobile); e2e web + Maestro.
26. UC45 huỷ đơn chờ lấy hàng là yêu cầu huỷ: ghi rõ cách hiểu trong docs/11, HDSD; nút "Gửi yêu cầu huỷ".
27. Phép thử giao diện còn thiếu: Maestro (Android + iOS) cho sắp xếp tìm kiếm, tìm theo ảnh, bình luận tin tức, địa chỉ (5 thao tác), yêu thích, lấy mã voucher, theo dõi shop, landing page; Playwright cho tìm theo ảnh, bình luận, lấy mã ở kho voucher, /lp/:slug, quản trị Flash Sale. Không waitForTimeout, không chạm lại lần hai.

## D. CRM (UC57–UC64)
28. UC59 Flash Sale – Sửa khung giờ khi chưa bắt đầu; đã chạy thì chặn kèm lý do. Phép thử hai nhánh.
29. UC61 trạng thái khách hàng: cho tác dụng khai báo được (kèm phép thử) hoặc ghi rõ là thuộc tính phân loại — chọn một.
30. UC62 hạng khách hàng: nối "quyền lợi" với giới hạn voucher theo hạng, hiện cho người mua web + mobile.
31. UC63 chiến dịch: e2e nhắm một hạng → đúng người nhận thông báo trong ứng dụng.

## E. Mục 3.1 và 3.2.3–3.2.6
32. 1.3a: gắn cờ buộc đổi mật khẩu cho mọi tài khoản tạo với mật khẩu hệ thống cấp (cả đoàn viên import); migration cho tài khoản đã có.
33. 1.3đ/e: web người mua có màn đổi mật khẩu bắt buộc khi hết hạn; e2e đỏ trước.
34. 1.3c/d: hai tham số đúng chữ HSMT trên giao diện; cảnh báo sắp hết hạn ở cả 4 ứng dụng.
35. 2.1: timeout phía máy chủ — `last_activity_at` theo phiên, từ chối làm mới token khi quá ngưỡng; IT.
36. 3.2.5d: captcha OTP cấu hình được trên "Khoá bí mật"; kiểm tra trước mở bán đỏ khi captcha tắt trên production.
37. 3.2.5d: bất thường OTP vào nhật ký an ninh; /giam-sat-sms tự cập nhật (SignalR) + cảnh báo vượt ngưỡng.
38. 4.4: khoá nghiệp vụ (captcha, Google client ID, cổng thanh toán) lên "Khoá bí mật"; khoá hạ tầng giữ biến môi trường, giải trình trong docs/ATTT_CAP_DO_2.md.
39. 3.2.6: phương án mã hoá SĐT / email / họ tên / địa chỉ (cột mã hoá + băm, hoặc TDE FEP) → QUESTIONS kèm chi phí; làm theo quyết định.
40. 3.2.6: admin có máy khách SignalR (đơn mới, cảnh báo SMS, duyệt shop) + phép thử.
41. 3.2.6: chạy PerfMemberSeeder 300.000 trên kho riêng, SQL kiểm không trùng / đủ trường / quan hệ đúng; ghi số đo vào docs/06.
42. 3.1: gói bàn giao giải mã cột mã hoá (gói mã hoá bằng mật khẩu bàn giao), kèm đối tượng MinIO; phép thử đếm dòng và đọc CCCD rõ.

## F. Kết thúc phase
- Mọi bộ thử xanh; CI xanh trên chính commit HEAD (kiểm check-runs).
- Triển khai lên https://bluemarket.bluestar.com.vn (cần chủ repo duyệt), kiểm lại trên máy chủ thật các mục 14, 17, 19, 33, 35, 36.
- Cập nhật docs/11: trạng thái thật, tên phép thử có thật; đếm lại bảng tổng hợp. Mục chờ chủ đầu tư (3, 29, 39) ghi vào "Chờ chủ đầu tư".
- Báo cáo cuối phase: bảng mục Chương V → trước / sau → phép thử → commit.
