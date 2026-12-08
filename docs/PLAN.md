# PLAN — Chợ Tết Công đoàn 2027 trên nền ShopHub

> Kế hoạch theo mục 12 của `docs/SPEC.md`. Số giờ lấy từ `docs/GAP_ANALYSIS.md` (1 senior dev; chia theo người thì
> chia tương ứng). Nhánh làm việc: `chotet-congdoan-2027` (tách từ ShopHub `main` @ `c0027f2`).

## Nguyên tắc chung

- **Tái sử dụng tối đa ShopHub**: giữ tên `ShopHub.*` trong code, giữ cấu trúc thư mục, chỉ đổi thương hiệu ở giao diện. Module đang chạy tốt (catalog, giỏ, checkout, đơn, chat, đánh giá, trả hàng) không refactor nếu không cản trở yêu cầu mới.
- Mọi thay đổi DB qua EF Core migration; dữ liệu mẫu ShopHub vẫn seed được.
- Mỗi phase: chạy `dotnet test` + `vitest` + Playwright, cập nhật `docs/PROGRESS.md`, commit theo Conventional Commits, báo lại.
- Điểm mơ hồ của HSMT: chọn phương án hợp lý, ghi `// TODO-CONFIRM` và thêm vào `docs/QUESTIONS.md`.

## Các phase

| Phase | Nội dung | Hạng mục chính | Giờ | Điều kiện hoàn thành |
|---|---|---|---|---|
| 0 | Khảo sát | `GAP_ANALYSIS.md`, `PLAN.md`, `QUESTIONS.md` | — | Anh duyệt |
| 1 | Nền tảng & ATTT cấp độ 2 | Đổi thương hiệu + badge mã UC (Demo); khuôn CRUD dùng chung (mục 4); 8 vai trò + ma trận quyền + `UserPermission` (UC02); UC01, UC03, UC57; màn hình **Chính sách bảo mật** (1.2–2.2: PBKDF2-SHA512, quy tắc + lịch sử + hết hạn mật khẩu, cửa sổ đăng nhập sai, captcha, 2FA admin, idle timeout, whitelist IP); audit đăng nhập, giữ log 12 tháng; secret nhập qua UI mã hoá; gitleaks; tách vai trò API/Worker; tiền tố `/api/v1`; `deploy/db/check-compat.sql` + bỏ phụ thuộc `btree_gist` | 208 | Đăng nhập được 3 phân hệ, chính sách bảo mật cấu hình và có hiệu lực |
| 2 | Cửa hàng & danh mục | UC04 (admin tạo/duyệt shop, chi nhánh, nhân viên), UC05 shop liên kết, UC06–08 (đăng ký liền mạch có OTP, hồ sơ pháp lý dạng danh sách, rich text editor), UC09 (trường mới, SKU tự sinh, QR), UC10 đối tác, UC11 loại hàng dạng cây, UC13–16 danh mục màu/đơn vị/kệ/size + danh mục hệ thống | 220 | Shop đăng ký → duyệt → đăng sản phẩm |
| 3 | Sàn (người mua) | Cây tổ chức công đoàn + hồ sơ đoàn viên; UC28–34, UC39–42 (đăng ký có đơn vị CĐ, kích hoạt, xác minh, đồng ý DLCN); UC50–52 (giới hạn mua/người, ETA); UC54–56 (CSKH chat operator, bộ đếm truy cập HyperLogLog); lọc từ cấm trong chat | 139 | Mua hàng đầu–cuối trên web |
| 4 | Đơn hàng, kho, tài chính | `StockBalance` theo kho/kệ + `StockLedger` có giá vốn (**rủi ro cao**, làm đầu phase); UC23–25 phiếu nhập/xuất/trả (đơn online tự sinh phiếu xuất; trả hàng sàn sinh phiếu trả); UC20–22 phiếu thu/chi, công nợ; UC26 XNT (bảng tổng hợp job đêm); UC27 thống kê theo nhân viên/cảnh báo; UC44–49 đối chiếu trạng thái | 254 | Đơn online sinh phiếu xuất; báo cáo XNT khớp sổ kho |
| 5 | Voucher, e-gift, OTP | OTP/SMS đầy đủ (provider thứ 2, `SmsMessage` + webhook, hạn mức, captcha, hàng đợi, màn hình Giám sát SMS); e-gift voucher (đợt phát hành, mã checksum, số dư, OTP + `FOR UPDATE`, hoàn, đối soát shop); UC35, UC43; UC53 mua hộ/nhận hộ | 142 | Thanh toán bằng e-gift voucher có OTP; mua hộ có OTP gửi đoàn viên |
| 6 | CRM & bản tin | `Post` dùng chung: UC17–19 (shop + sàn), UC36–38 (bình luận, lượt xem, nổi bật, banner); UC58–64 (voucher CRM, Flash Sale sao chép, khách hàng 360°, trạng thái, hạng cấu hình + job, chiến dịch đa kênh, trình dựng landing page `/lp/{slug}`) | 222 | Tạo Flash Sale và landing page hiển thị trên sàn |
| 7 | Dữ liệu & báo cáo | Import 300.000 tài khoản (COPY → bảng tạm → merge, lô 5.000, tiến độ realtime); lệnh seed Bogus; dịch vụ tìm kiếm ảnh (FastAPI + CLIP + FAISS); dashboard TLĐ; xuất dữ liệu bàn giao | 108 | Import 300k < 10 phút; tìm ảnh trả kết quả |
| 8 | Mobile app | Expo RN: phân hệ C + UC53, OTP + sinh trắc học, deep link, quét QR, tìm ảnh bằng camera, push Expo, cache offline, EAS | 356 | APK + bản iOS chạy luồng mua hàng |
| 9 | Hiệu năng, hạ tầng, tài liệu | k6 (`tests/load`: trang chủ, tìm kiếm, chi tiết, giỏ, đặt hàng, OTP); Helm (HPA, PDB, profile Cao điểm/Thường); Prometheus/Grafana/Loki/OTel; backup + DR runbook; script chụp ảnh UC01–UC64 + `INDEX.md`; HDSD ×3, KIEN_TRUC, ATTT_CAP_DO_2, API, VAN_HANH | 124 | Đạt mục tiêu tải mục 2.5 |
| | **Tổng** | | **≈ 1.770** | |

Ghi chú lệch so với bảng mục 12 của spec: UC35 dời sang Phase 5 (đi cùng kho voucher/e-gift), UC36–38 dời sang Phase 6 (đi cùng entity `Post` của UC17–19) để không dựng mô hình bài viết hai lần.

## Thứ tự & song song hoá

- Phase 1 là nền cho mọi phase (quyền, khuôn CRUD) → làm trước, tuần tự.
- Sau Phase 1, nếu có 2–3 người: **(a)** Phase 2 → 4 (người bán/kho), **(b)** Phase 3 → 5 (người mua/voucher), **(c)** Phase 8 mobile bắt đầu ngay khi API Phase 3 ổn định (dùng chung types OpenAPI).
- Phase 7 (import 300k) nên làm sớm hơn nếu chủ đầu tư cần dữ liệu đoàn viên để thử nghiệm.
- Ảnh minh hoạ dự thầu: chụp dần cuối mỗi phase, không dồn về Phase 9.

## Rủi ro & cách giảm

| Rủi ro | Mức | Cách giảm |
|---|---|---|
| Tách tồn kho theo kho/kệ làm hỏng giữ hàng, Flash Sale, huỷ/trả | Cao | Làm đầu Phase 4; giữ `Sku.Stock` là tổng (cột tính) để code cũ chạy; test song song bằng Testcontainers |
| Nghiệp vụ e-gift voucher chưa chốt | Cao | Mô hình hỗ trợ cả một lần/nhiều lần qua cấu hình đợt; `QUESTIONS.md` Q1–Q5 |
| FEP khác PostgreSQL thường (extension, ICU, COPY) | Trung bình | Bỏ `btree_gist`; `check-compat.sql`; xin môi trường FEP thử sớm |
| SMS thật: brandname, nhà mạng duyệt mẫu tin mất thời gian | Trung bình | Đăng ký brandname ngay; dev dùng `FakeSmsProvider` |
| Mobile app + phát hành store | Trung bình | Bắt đầu song song từ sau Phase 3; tài khoản Apple/Google của đơn vị |
| Tải cao điểm 300k người mua / 50–200 OTP/s | Trung bình | k6 từ Phase 5 cho OTP + checkout, không chờ Phase 9 |
| Khối lượng ≈ 1.770 giờ so với thời hạn chương trình Tết 2027 | Cao | Ưu tiên luồng cốt lõi (Phase 1–5) trước; Phase 6–9 có thể chia đợt |
