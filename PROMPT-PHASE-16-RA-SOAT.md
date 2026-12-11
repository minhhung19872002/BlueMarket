# Phase 16 — Rà soát ngày 11/12/2026 (SPEC 7.1, UC50–53, đối chiếu docs/08, docs/11, PROGRESS)

> Đợt việc do phiên rà soát gửi sang (theo yêu cầu của chủ repo). Các mục dưới đây chưa có trong sổ lỗi; đường dẫn tệp:dòng là bằng chứng lúc rà, mở ra xem lại trước khi sửa.

## 0. Luật (giữ luật Phase 14)
1. Mỗi mục là một lỗi: ghi docs/08 từ L245, kèm phép thử ĐỎ trước khi sửa, XANH sau khi sửa. Không tái hiện được thì ghi "không tái hiện được + lý do".
2. Tranh chấp đồng thời thử bằng ≥3 yêu cầu song song thật (Task.WhenAll).
3. Sửa cả lớp: mục "quét" thêm luật vào CodeRuleTests.
4. Lỗi để lại hậu quả trong CSDL demo thì kèm migration / việc nền dọn, ghi số trước / sau.
5. Không mở rộng phạm vi ngoài SPEC.

## A. Tiền của phiếu quà tặng (P0)
- A1. `LockAsync` (pg_advisory_xact_lock) gọi ngoài giao dịch nên không khoá gì: phát hành đợt (GiftAdminFeatures), đối soát shop (GiftReportFeatures), thu hồi phiếu. → Mọi LockAsync trong giao dịch; LockAsync tự ném khi không có giao dịch (+ test); phát hành trong một giao dịch hoặc idempotent + tính lại bộ đếm; chặn chồng kỳ đối soát; phiếu có concurrency token (xmin). Test song song cả ba.
- A2. `GiftWallet.RefundAsync` đọc số còn mở trước khi khoá phiếu; trả hàng chỉ khoá return:{id} → hai lượt trả cùng đơn chạy song song hoàn sai phiếu. → Khoá theo đơn hoặc khoá phiếu rồi mới đọc. Test song song.
- A3. Huỷ đơn trả bằng phiếu dùng-một-lần làm mất phần còn lại (Spend đặt số dư 0 nhưng chỉ ghi số tiền trừ). → Ghi phần bị bỏ, hoàn đủ; kiểm dữ liệu demo.
- A4. Không có gì đối chiếu số dư phiếu với nhật ký giao dịch. → Việc nền tính lại, lệch thì sửa và báo quản trị. Phép thử làm lệch bằng tay.
- A5. Đợt phát hành không có trần số lượng / ngân sách. → Thêm trần, chặn khi vượt, hiện số còn lại.

## B. Mua hộ và hạn mức (P0)
- B1. Đơn mua hộ (UC53) tính mọi hạn mức theo cán bộ (BuyerId) thay vì người hưởng (PlaceFor). → Tính theo `PlaceFor ?? BuyerId` ở mọi hạn mức; quét mọi chỗ đọc BuyerId để tính hạn mức; trần số đơn mua hộ → QUESTIONS nếu cần.
- B2. Trả hàng một phần / hoàn tiền tay trên đơn Đã hoàn thành vẫn tính vào hạn mức. → Trừ số lượng đã hoàn.
- B3. Hạn OTP "theo ngày" đang là 24 giờ trượt, câu báo "thử lại vào ngày mai". → Theo ngày giờ VN hoặc sửa câu báo.

## C. App iOS — luồng xanh nhờ bấm lại
open-me.yaml (L243) và tích lại ô đồng ý (L242) là thử lại, không phải sửa. Nghi vấn: `src/app/_layout.tsx` thay `<Onboarding>` bằng Stack + tabs dựng mới khi bấm "Bỏ qua". → Tìm nguyên nhân trong app, sửa ở app, bỏ bước bấm lại, chạy ios-e2e + android-e2e 8/8 không bấm lại, ghi từng lần chạy; xác nhận CI xanh trên HEAD.

## D. Phép thử
- D1. Chập chờn cùng gốc L244: VoucherHubTests (danh sách toàn cục cắt 100), IdentityTests (đếm cả sys.logs), đợi cố định (FoundationTests Task.Delay(500), SearchPriceIndexTests 9 s, ProviderTests 1,1 s), e2e.spec.cjs đọc /api/flash-sale không slotId, waitForTimeout trong 8 spec e2e. → Sửa từng chỗ; QUÉT cấm Task.Delay/Thread.Sleep cố định trong integration test, cấm waitForTimeout trong e2e.
- D2. Phép thử còn thiếu: Playwright cho sổ sách người bán UC20–27, CRM /admin/crm/*, tin tức UC36–38, trung tâm voucher UC35, tìm theo ảnh; API (cả ca âm) cho PUT/DELETE cash-vouchers/{id}, PUT trạng thái / hạng CRM, GET crm/customers/{userId}/vouchers. UC53 đã có f2-2-union-proxy.spec.cjs → gạch khỏi danh sách thiếu.

## E. Tài liệu cho khớp sự thật
- docs/11 (~382): docs/10 đã viết cho Chợ Tết → ✅.
- PROGRESS.md (~13, ~144–145, ~188 M6): sửa theo L236–L243 và kết quả C.
- docs/11: ô ✅ lấy Maestro register.yaml làm bằng chứng → chỉ giữ khi có lần chạy xanh được ghi.
- PROGRESS: mục "Chờ chủ đầu tư" (Q9, Q11, Q13/Q34/Q40, Q27, Q46, Q47, Q51/Q52, Q54, Q4, cổng thanh toán, hãng vận chuyển thật).

## Hết đợt
1. dotnet test + vitest ba gói + Playwright + android-e2e + ios-e2e xanh.
2. Triển khai lên bluemarket.bluestar.com.vn, kiểm lại A–B trên máy chủ thật bằng tài khoản thử, dọn dữ liệu thử. (Cần chủ repo duyệt trước khi triển khai.)
3. Chụp lại bộ ảnh UC trên máy chủ demo.
4. Báo: số lỗi mới, số đã sửa, mục không tái hiện được.
