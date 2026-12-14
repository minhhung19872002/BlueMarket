# 11 — Đối chiếu HSMT lần cuối (Phase 15 D, 09/12/2026)

Đối chiếu **Chương V — Yêu cầu về kỹ thuật** (tệp PDF ở gốc repo, mục 3.1 – 3.2.7, bảng use-case trang 70–83) với
mã nguồn trên nhánh `chotet-congdoan-2027`. Mỗi hành động con trong bảng HSMT được kiểm **trong mã** (route, nút,
endpoint, phép thử) — không chép lại từ `docs/PROGRESS.md`.

> **Mục 3 "Tiêu chuẩn đánh giá kỹ thuật" chưa có trong repo** (`docs/hsmt/` chưa tồn tại). Tiêu chí 2.2 / 3.2 ở
> cuối tệp chỉ đối chiếu theo những gì Chương V và `docs/SPEC.md` mục 13 nêu; cần rà lại khi có tệp Mục 3.

**Trạng thái:** ✅ có và có phép thử / ảnh · 🟡 một phần (ghi lý do) · ❌ chưa có.
Các mục sửa trong đợt này ghi mã sổ lỗi (`docs/08-so-loi.md`, L225–L230).

**Viết tắt đường dẫn:** `a/` = `admin/src/pages/`, `s/` = `seller/src/pages/`, `w/` = `web/src/`, `m/` =
`mobile/src/app/`, `C/` = `backend/src/ShopHub.Api/Controllers/`, `IT` = `backend/tests/ShopHub.IntegrationTests/`,
`UT` = `backend/tests/ShopHub.UnitTests/`, `e2e/` = Playwright. **Ảnh:** `screenshots/UCxx_*.png` do
`tools/screenshots/capture.cjs` sinh (112 ảnh, đủ UC01–UC64, chụp 09/12/2026 trên stack Demo; thư mục không commit,
chụp lại trên môi trường demo chính thức khi nộp — xem `screenshots/INDEX.md`). Đường dẫn route là của từng ứng dụng
(admin `/admin/…`, seller `/seller/…`, web gốc).

## Tổng hợp

| Nhóm | ✅ | 🟡 | ❌ |
|---|---|---|---|
| A. Quản trị hệ thống (UC01–UC05) | 32 | 0 | 0 |
| B. Quản lý cửa hàng (UC06–UC27, gồm bản tin UC17–UC19) | 109 | 0 | 0 |
| C. Sàn thương mại (UC28–UC56) | 137 | 0 | 0 |
| D. CRM (UC57–UC64) | 52 | 0 | 0 |
| 3.1, 3.2.2 – 3.2.7, Mục 3 | 80 | 19 | 0 |
| **Cộng** | **410** | **19** | **0** |

Đếm lại 13/12/2026 (Phase 17 F) theo một quy tắc cố định (14/12: dòng ảnh minh hoạ chuyển ✅; Q56, Q57, Q59 chốt theo Shopee — UC04 chi nhánh chuyển ✅): mỗi dòng bảng tính số hành động con trong cột "Yêu cầu"
(các mục ngăn bởi " / "; "×N" = N hành động). Bảng ở Phase 15 đếm tay nên số theo nhóm khác. 🟡 chờ chủ đầu tư:
mục "Chờ chủ đầu tư" cuối tệp; còn lại là nhóm E.

Danh sách 🟡 và việc chuyển nhóm E: cuối tệp.

---

## A. Quản trị hệ thống (tác nhân QTHT — ứng dụng admin)

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| UC01 | Đăng nhập | `/dang-nhap` `a/LoginPage.tsx` (captcha sau N lần sai, 2 lớp TOTP tuỳ chọn); `POST /api/auth/login` `C/AuthController.cs` | IT `IdentityTests.Phone_otp_registration_then_password_login`, `SecurityPolicyTests.After_three_failures_sign_in_needs_a_captcha…`; e2e `admin.spec.cjs`; ảnh `UC01_admin-dang-nhap_desktop.png` | ✅ |
| UC01 | Đăng xuất | Menu người dùng `admin/src/App.tsx` ("Đăng xuất"); `POST /api/auth/logout` thu hồi refresh token | IT `IdentityTests.Logout_ends_the_session_immediately` | ✅ |
| UC02 | Xem danh sách nhóm quyền | `/vai-tro` `a/RolesPage.tsx`; `GET /api/admin/roles` `C/Admin/IamController.cs` | IT `IdentityTests.Role_permissions_reach_the_token_and_the_last_super_admin_is_protected`; ảnh `UC02_admin-vai-tro_desktop.png` | ✅ |
| UC02 | Thêm mới | Nút "Thêm vai trò"; `POST /api/admin/roles` | IT như trên, `SecurityPolicyTests.Roles_cannot_be_self_assigned_and_full_access_needs_full_access` | ✅ |
| UC02 | Xem chi tiết | Nút "Chi tiết" → ma trận quyền chỉ đọc, hiện cho mọi người có `ROLE.VIEW` (**L226**) | vitest `permission-matrix.test.ts` | ✅ |
| UC02 | Sửa | Nút "Sửa"; `PUT /api/admin/roles/{id}` | IT `RoleManagementTests.Editing_a_role_changes_what_its_holders_new_tokens_allow` (tên, mô tả, quyền; token mới của người giữ vai trò mang quyền mới) | ✅ |
| UC02 | Xoá | Nút "Xoá" (Popconfirm; vai trò hệ thống không xoá được); `DELETE /api/admin/roles/{id}` | IT `RoleManagementTests.A_system_role_or_one_still_held_cannot_be_deleted_an_empty_one_can` | ✅ |
| UC02 | Tìm kiếm | Ô "Tìm theo mã, tên, mô tả" → `GET /api/admin/roles?q=` tìm không dấu trên máy chủ (`unaccent`; Phase 17 mục 2 — trước đó lọc ở trình duyệt) | IT `RoleManagementTests.Role_search_runs_on_the_server_without_diacritics` | ✅ |
| UC02 | Phân quyền cho nhóm quyền | Ma trận phân hệ × hành động `admin/src/components/PermissionMatrix.tsx` trong form vai trò | vitest `permission-matrix.test.ts` | ✅ |
| UC02 | Phân quyền cho người dùng | `/nguoi-dung` "Gán vai trò" + "Quyền riêng" (cấp thêm / loại trừ); `PUT /api/admin/users/{id}/roles`, `PUT /api/admin/users/{id}/permissions` `C/Admin/SecurityAdminController.cs` | IT `SecurityPolicyTests.Per_user_grant_and_deny_change_the_effective_permissions` | ✅ |
| UC03 | Xem danh sách | `/nguoi-dung` `a/UsersPage.tsx` (10/20/50/100 dòng); `GET /api/admin/users` | IT `IdentityTests.Admin_user_search_pages_and_filters_in_sql`; ảnh `UC02_admin-nguoi-dung_desktop.png` | ✅ |
| UC03 | Thêm mới | "Thêm nhân viên" (phòng ban, chức vụ, mật khẩu tạm gửi email/SMS); `POST /api/admin/users/staff` | IT `SecurityPolicyTests.Staff_account_gets_a_temporary_password_by_email_and_must_change_it` | ✅ |
| UC03 | Xem chi tiết | "Chi tiết" → `admin/src/components/UserDetailDrawer.tsx`; `GET /api/admin/users/{id}` | Ảnh như trên | ✅ |
| UC03 | Sửa | "Sửa thông tin" (họ tên, SĐT, email, tên đăng nhập, phòng ban, chức vụ — không trùng); `PUT /api/admin/users/{id}/staff` | IT `StaffShopEditDeleteTests.Staff_account_is_edited_then_soft_deleted_and_can_no_longer_sign_in` | ✅ |
| UC03 | Xoá | "Xoá nhân viên" (xoá mềm, giữ họ tên cho nhật ký; chặn tự xoá / còn đơn / chủ shop / quản trị cuối — Q37); `DELETE /api/admin/users/{id}` | IT như trên | ✅ |
| UC03 | Tìm kiếm | Ô tìm + lọc trạng thái; `GET /api/admin/users?q=` | IT `Admin_user_search_pages_and_filters_in_sql` | ✅ |
| UC03 | Phân quyền | "Gán vai trò", "Quyền riêng" | IT `Per_user_grant_and_deny…` | ✅ |
| UC03 | Chỉnh sửa trạng thái | "Khoá tài khoản" / "Mở khoá" (cắt phiên ngay); `POST /api/admin/users/{id}/lock`, `/unlock` | IT `IdentityTests.Locking_a_signed_in_user_rejects_their_very_next_request` | ✅ |
| UC03 | Lấy lại mật khẩu | "Đặt lại mật khẩu" trong drawer → mật khẩu tạm, bắt đổi lần đầu; `POST /api/admin/users/{id}/reset-password` | IT `AdminReportTests.Cms_help_templates_password_reset_and_gateway_switch_work_end_to_end` | ✅ |
| UC04 | Xem danh sách | `/shop` `a/ShopsPage.tsx`; `GET /api/admin/shops` `C/Admin/CatalogAdminController.cs`; mở ra là mọi trạng thái (trước Phase 17 mục 4 mặc định "Chờ duyệt") | e2e `p17-admin.spec.cjs` › "UC04 Xem danh sách"; IT `ShopAdminTests.Created_shop_is_approved_and_its_new_owner_gets_a_temporary_password_by_email`; ảnh `UC04_admin-shop_desktop.png` | ✅ |
| UC04 | Thêm mới | "Tạo cửa hàng" (tự tạo / gắn tài khoản chủ shop); `POST /api/admin/shops` | IT `ShopAdminTests` | ✅ |
| UC04 | Xem chi tiết | "Chi tiết" → drawer (hồ sơ pháp lý, chi nhánh, nhân viên); `GET /api/admin/shops/{id}` | Ảnh như trên | ✅ |
| UC04 | Sửa | "Sửa" (tên, mô tả, tên pháp lý, MST không trùng); `PUT /api/admin/shops/{id}` | IT `StaffShopEditDeleteTests.Shop_is_edited_and_deleted_while_it_never_traded` | ✅ |
| UC04 | Xoá | "Xoá" chỉ khi chưa có đơn / phiếu kho / thu chi; `DELETE /api/admin/shops/{id}` | IT như trên + `A_shop_with_books_cannot_be_deleted_and_the_permission_is_checked` | ✅ |
| UC04 | Tìm kiếm | Ô tìm (tên / MST / chủ shop / SĐT) + lọc trạng thái, tỉnh | IT `ShopAdminTests` (tìm theo MST) | ✅ |
| UC04 | Chọn số bản ghi / trang | `sizeChanger` 10/20/50/100 (`admin/src/components/DataTable.tsx`) | Ảnh `UC04_admin-shop_desktop.png` | ✅ |
| UC04 | Thêm shop chi nhánh | `admin/src/components/ShopBranchesStaff.tsx` "Thêm chi nhánh"; `POST /api/admin/shops/{id}/branches`. Chi nhánh là địa điểm / kho của cùng shop như Shopee (một shop nhiều kho lấy hàng: tồn kho, kệ, phiếu kho theo chi nhánh; đơn tách kiện theo kho, trang sản phẩm ghi "Gửi từ" tỉnh của kho); shop con có trang riêng đi theo UC05 "Shop liên kết" — chốt 14/12/2026 (**Q56**) | IT `ShopAdminTests.Created_shop_is_approved…` | ✅ |
| UC04 | Xem danh sách nhân viên của cửa hàng | Cùng component, bảng nhân viên; `GET /api/admin/shops/{id}/staff` | IT như trên | ✅ |
| UC05 | Xem danh sách | `/shop-lien-ket` `a/ShopLinksPage.tsx`; `GET /api/admin/shop-links` | IT `ShopLinkTests.Linked_shops_list_each_other_in_order_until_the_group_is_turned_off`; ảnh `UC05_admin-shop-lien-ket_desktop.png` | ✅ |
| UC05 | Tìm kiếm | Ô tìm; `GET /api/admin/shop-links?q=` | Ảnh như trên | ✅ |
| UC05 | Cài đặt shop liên kết | "Thêm nhóm" / Sửa / Xoá, chọn shop, thứ tự, bật/tắt; khối "Shop liên kết" ở trang shop | IT `ShopLinkTests` | ✅ |

## B. Quản lý cửa hàng (tác nhân ND — ứng dụng seller)

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| UC06 | Đăng nhập | `/dang-nhap` `s/LoginPage.tsx` (mật khẩu + captcha / OTP SMS, 2 lớp) | IT `IdentityTests.Phone_otp_registration_then_password_login`; e2e `seller.spec.cjs`; ảnh `UC06_seller-dang-nhap_desktop.png` | ✅ |
| UC06 | Đăng xuất | Menu `seller/src/App.tsx` | IT `Logout_ends_the_session_immediately`; e2e `seller.spec.cjs` | ✅ |
| UC07 | Đăng ký tài khoản | "Đăng ký bán hàng" (SĐT → OTP → mật khẩu + đồng ý DLCN) → `/dang-ky-ban-hang` `s/RegisterShopPage.tsx` (MST không trùng, hồ sơ pháp lý) | IT `IdentityTests.Registration_needs_consent_strong_password_and_a_valid_ticket`, `LegalDocumentTests.A_tax_code_registers_one_shop_and_legal_papers_are_reviewed_one_by_one`; ảnh `UC07_seller-dang-ky-ban-hang_desktop.png` | ✅ |
| UC07 | Quên mật khẩu | "Quên mật khẩu" → OTP → đặt lại | IT `IdentityTests.Forgot_password_resets_and_ends_every_session` | ✅ |
| UC08 | Xem | `/thiet-lap` `s/ShopSettingsPage.tsx` | Ảnh `UC08_seller-thiet-lap_desktop.png` | ✅ |
| UC08 | Sửa thông tin tài khoản | `/thiet-lap`: mô tả ngắn, ảnh, giới thiệu; `PUT /api/seller/shops/{id}/profile` · `/thong-tin-tai-khoan` `s/AccountInfoPage.tsx` (menu tài khoản): họ tên, giới tính, ngày sinh, ảnh đại diện; đổi SĐT / email bằng mã gửi tới liên hệ mới (`/api/account/profile`, `/avatar`, `/contact`). Tên shop / MST / tên pháp lý: QTHT sửa (UC04) hoặc qua hồ sơ pháp lý · mô tả / ảnh / giới thiệu có hiệu lực ngay, không cần duyệt; **tên pháp lý, MST** đổi qua thẻ "Thông tin pháp lý" ở `/ho-so-phap-ly` → `PUT /api/seller/shops/{id}/legal-identity` → chờ quản trị duyệt trong ngăn chi tiết shop (`POST /api/admin/shops/{id}/legal-identity/review`; Phase 17 mục 5) | IT `ShopIdentityChangeTests` (`The_shops_own_description_is_live_at_once_and_stays_active`, `A_new_legal_name_and_tax_code_wait_for_an_operator_who_approves_or_rejects_them`, `Three_shops_asking_for_one_tax_code_at_once_only_one_is_approved`); IT `ShopProfileTests.Introduction_is_sanitised…`, `ShopProfileTests.Shop_owner_edits_their_own_name_avatar_and_phone_with_the_account_endpoints`; vitest seller `account-info.test.ts` | ✅ |
| UC08 | Sửa thông tin giới thiệu | Trình soạn rich text (lọc HTML ở server) | IT `ShopProfileTests` (như trên) | ✅ |
| UC08 | Chọn ảnh đại diện | Ô logo | Ảnh `UC08_seller-thiet-lap_desktop.png` | ✅ |
| UC08 | Chọn ảnh đầu trang | Ô ảnh bìa `/thiet-lap` → `PUT /api/seller/shops/{id}/profile` (`coverAssetId`, bản 1200 px) → nền thẻ shop trên `/shop/:slug` | IT `ShopProfileTests.The_cover_image_a_shop_chooses_is_the_one_its_public_page_shows`; e2e `p17-shop.spec.cjs` › "UC08 Chọn ảnh đầu trang" (Phase 17 mục 6 — dòng cũ trỏ nhầm phép thử ảnh bìa *sản phẩm*) | ✅ |
| UC08 | Chọn ảnh chân trang | Ô ảnh chân trang | IT `ShopProfileTests` | ✅ |
| UC08 | Cập nhật hồ sơ pháp lý | `/ho-so-phap-ly` `s/LegalDocumentsPage.tsx` (tải lại → chờ duyệt lại) | IT `LegalDocumentTests`; ảnh `UC08_seller-ho-so-phap-ly_desktop.png` | ✅ |
| UC08 | Đổi mật khẩu | `/doi-mat-khau` `s/ChangePasswordPage.tsx`; `PUT /api/account/password` | IT `IdentityTests.Changing_password_signs_out_other_devices_only`; ảnh `UC08_seller-doi-mat-khau_desktop.png` | ✅ |
| UC09 | Xem danh sách | `/san-pham` `s/ProductsPage.tsx`; `GET /api/seller/shops/{id}/products` | IT `CatalogTests.Two_tier_product_lifecycle_from_draft_to_selling`; ảnh `UC09_seller-san-pham_desktop.png` | ✅ |
| UC09 | Thêm mới | "Thêm sản phẩm" → `s/ProductEditorPage.tsx` | IT như trên | ✅ |
| UC09 | Import | `/san-pham/hang-loat` `s/BulkPage.tsx` (tệp mẫu, ảnh qua URL, chạy nền) | IT `BulkTests.An_import_sheet_creates_products_with_variants_and_images_and_lists_bad_rows_and_never_runs_twice` | ✅ |
| UC09 | Xem chi tiết | `/san-pham/:id` | IT `CatalogTests.Editing_keeps_sku_identity_and_sensitive_edits_need_re_review` | ✅ |
| UC09 | Sửa | Như trên; `PUT …/products/{id}` | IT như trên | ✅ |
| UC09 | Xoá | Menu dòng + thao tác hàng loạt; `POST …/products/{id}/actions/delete` | Mã `ProductsPage.tsx` | ✅ |
| UC09 | Tìm kiếm | Ô tìm + bộ lọc trạng thái / danh mục; `GET /api/seller/shops/{id}/products?q=` tìm tên không dấu (`unaccent`, **L260**) hoặc đúng mã SKU của shop | IT `SellerProductSearchTests.The_seller_finds_goods_by_name_without_diacritics_and_by_sku_in_their_shop_only`; luật quét `DiacriticFreeSearchTests` | ✅ |
| UC09 | Tải QRcode hàng hoá | "Tải mã QR" (PNG), chọn nhiều → "In mã QR" (PDF A4); `GET …/products/{id}/qr`, `POST …/products/qr-sheet` | IT `ProductTradeTests.Trade_fields_auto_codes_and_qr_codes` | ✅ |
| UC10 | Xem danh sách | `/doi-tac` `s/PartnersPage.tsx`; `C/SellerPartnersController.cs` | IT `PartnerTests.Partners_get_codes_addresses_and_are_found_without_accents`; ảnh `UC10_seller-doi-tac_desktop.png` | ✅ |
| UC10 | Thêm mới | "Thêm đối tác" | IT như trên | ✅ |
| UC10 | Import | Tệp mẫu + "Import Excel" (lỗi theo dòng) | IT `PartnerTests.Import_saves_valid_rows_reports_the_others_and_export_returns_a_sheet` | ✅ |
| UC10 | Xem chi tiết | "Xem" → drawer | IT `PartnerTests` | ✅ |
| UC10 | Sửa | "Sửa" | IT `PartnerTests` | ✅ |
| UC10 | Tìm kiếm | Ô tìm không dấu (tên / mã / SĐT / MST) | IT `…found_without_accents` | ✅ |
| UC10 | Thêm địa chỉ khách hàng | Drawer: nhiều địa chỉ + mặc định; `POST …/partners/{id}/addresses` | IT `PartnerTests` | ✅ |
| UC11 | Xem danh sách | `/danh-muc-shop` `s/ShopCategoriesPage.tsx` (cây 3 cấp) | IT `ShopCategoryTreeTests.Categories_form_a_three_level_tree_mapped_to_the_platform`; ảnh `UC11_seller-danh-muc-shop_desktop.png` | ✅ |
| UC11 | Thêm mới | "Thêm danh mục" | IT như trên; e2e `shop-design.spec.cjs` | ✅ |
| UC11 | Xem chi tiết | "Xem / sửa" (form đủ trường) + "Sản phẩm" của danh mục | Mã `ShopCategoriesPage.tsx` | ✅ |
| UC11 | Chỉnh sửa trạng thái | Công tắc hiển thị trên bảng | IT `ShopCategoryTreeTests` | ✅ |
| UC11 | Tìm kiếm | Ô tìm không dấu | Ảnh như trên | ✅ |
| UC13–UC16 | Xem danh sách (màu / đơn vị tính / kệ / size) | `/danh-muc/{mau,don-vi-tinh,ke-hang,size}` → `s/MasterDataPage.tsx`; `C/SellerMasterDataController.cs` | IT `MasterDataTests.A_shop_keeps_its_own_colours_and_copies_from_the_platform_list_skipping_what_it_has`, `…Units_convert_shelves_sit_in_a_branch…`; ảnh `UC13…UC16_seller-danh-muc-*` | ✅ ×4 |
| UC13–UC16 | Thêm mới thủ công | "Thêm mới" | IT như trên | ✅ ×4 |
| UC13–UC16 | Thêm mới từ dữ liệu có sẵn của hệ thống | "Thêm từ dữ liệu hệ thống" → chọn nhiều, bỏ qua mục đã có; `POST …/master/{kind}/from-system`; kệ (UC15) phải chọn chi nhánh / kho của shop (**L261**) | IT `ShopMasterDataKindsTests.Items_copied_from_the_system_list_skip_those_already_there` (4 loại), `…Shelves_copied_from_the_system_need_a_branch_of_the_shop`; `MasterDataTests` (màu) | ✅ ×4 |
| UC13–UC16 | Xem chi tiết | "Xem / sửa" | Ảnh như trên | ✅ ×4 |
| UC13–UC16 | Sửa | Như trên + công tắc trạng thái; `PUT …/master/{kind}/{id}` | IT `ShopMasterDataKindsTests.An_item_is_edited_a_taken_name_is_refused_and_another_shops_item_is_not_found` (4 loại: sửa, trùng tên 409, mục của shop khác 404) | ✅ ×4 |
| UC13–UC16 | Xoá | "Xoá" từng dòng / hàng loạt | Mã `MasterDataPage.tsx` | ✅ ×4 |
| UC13–UC16 | Tìm kiếm | Ô tìm (lọc trên URL) | Ảnh như trên | ✅ ×4 |
| UC17–UC19 | Xem danh sách (tin tức / hàng hoá / chân trang) | Seller `/ban-tin` `s/PostsPage.tsx`, admin `/ban-tin` `a/PostsPage.tsx` (lọc loại bài); `C/PostsControllers.cs` | IT `PostTests.Admin_publishes_and_readers_view_and_comment`, `PostTests.Footer_pages_are_listed_in_order_and_slugs_stay_unique`, `SellerPostTests.A_shop_writes_its_own_articles_shown_on_its_page`; ảnh `UC17_*` | ✅ ×3 |
| UC17–UC19 | Thêm mới | "Thêm bài viết" (rich text, Nháp / Xuất bản / Hẹn giờ, SEO; bài hàng hoá chỉ gắn SP của shop) | IT như trên | ✅ ×3 |
| UC17–UC19 | Sửa | "Sửa"; ảnh đại diện bài viết của shop tải lên như ảnh shop (trước Phase 17 mục 10 là ô nhập URL) | IT `SellerPostTests.Each_kind_of_shop_article_is_edited_and_found_without_diacritics` (×3 loại) | ✅ ×3 |
| UC17–UC19 | Xoá | "Xoá" (xác nhận) | IT `PostTests`, `SellerPostTests.Other_shops_and_staff_without_marketing_get_not_found` | ✅ ×3 |
| UC17–UC19 | Tìm kiếm | Ô "Tìm theo tiêu đề / đường dẫn"; `?q=`; phía shop `GET /api/seller/shops/{id}/posts?q=` (không dấu) | IT `SellerPostTests.Each_kind_of_shop_article_is_edited_and_found_without_diacritics` (phía shop, ×3 loại), `PostTests` (phía sàn); ảnh `UC17_*` | ✅ ×3 |
| UC20 | Xem danh sách phiếu thu | `/thu-chi` tab "Phiếu thu" `s/CashVouchersPage.tsx`; `C/SellerBooksControllers.cs` | IT `BooksTests.Receipt_and_sale_move_stock_cost_and_debt_only_when_approved`; ảnh `UC20_seller-thu-chi_desktop.png` | ✅ |
| UC20 | Thêm mới | "Lập phiếu thu" | IT như trên | ✅ |
| UC20 | Duyệt phiếu | "Duyệt" (quyền `CASH.APPROVE`) → ghi công nợ; khoá phiên bản `xmin` — duyệt và sửa cùng lúc không ghi lệch (**L262**) | IT như trên; `CashVoucherPostingTests.Three_approvals_at_once_post_the_voucher_once`, `…Approving_while_two_edits_race_posts_the_amount_the_voucher_keeps` | ✅ |
| UC20 | Sửa | Chỉ phiếu chờ duyệt; phiếu đã duyệt → 409, công nợ giữ nguyên | IT `BooksCrmEndpointTests.A_pending_cash_voucher_can_be_edited_and_deleted_an_approved_one_cannot`, `CashVoucherPostingTests.An_approved_voucher_is_neither_edited_nor_deleted_and_the_debt_stays_as_posted` | ✅ |
| UC20 | Xoá | Chỉ phiếu chờ duyệt; phiếu đã duyệt → 409, công nợ giữ nguyên | IT như trên | ✅ |
| UC20 | Huỷ phiếu đã duyệt (bổ sung, Phase 17 mục 12) | "Huỷ phiếu" trên phiếu đã duyệt → lý do bắt buộc; quyền riêng `CASH.CANCEL` (quản lý mặc định không có); phiếu giữ lại "Đã huỷ" (không sửa / xoá / duyệt lại), công nợ ghi bút toán đảo `CashVoucherCancel` ngày huỷ; nhật ký qua `AuditLog`; `POST …/cash-vouchers/{id}/cancel` | IT `CashVoucherPostingTests.Cancelling_an_approved_voucher_reverses_the_debt_keeps_the_voucher_and_needs_its_own_permission`, `…Three_cancels_at_once_reverse_the_voucher_once` | ✅ |
| UC20 | Tìm kiếm | Ô tìm + trạng thái / hình thức / khoảng ngày | Ảnh như trên | ✅ |
| UC20 | Chọn số bản ghi / trang | `showSizeChanger` 10/20/50/100 | Ảnh như trên | ✅ |
| UC20 | In | PDF mẫu 01-TT (TT 133), số tiền bằng chữ; `GET …/cash-vouchers/{id}/print` | IT `BooksTests` (in phiếu) | ✅ |
| UC20 | Thống kê | Tab "Thống kê": tổng thu / chi theo ngày / tháng, theo hình thức; `GET …/cash-vouchers/stats` | IT `BooksTests` | ✅ |
| UC21 | Xem danh sách / Thêm mới / Duyệt phiếu / Sửa / Xoá / Tìm kiếm / In / Thống kê | Cùng màn, tab "Phiếu chi" (mẫu 02-TT) | IT `BooksTests` (lập, duyệt, in phiếu chi) | ✅ ×8 |
| UC22 | Xem danh sách | `/cong-no` `s/DebtsPage.tsx` (đầu kỳ, tăng, giảm, cuối kỳ). **Quy ước (Phase 17 mục 13):** công nợ chỉ theo khách hàng / nhà cung cấp của shop (UC10) — đơn sàn (người mua là đoàn viên, đã thanh toán / COD qua sàn, đối soát ở mục đối soát shop) và phiếu bán lẻ không chọn đối tác chỉ trừ tồn, **không** sinh công nợ; bán sỉ cho đối tác và phiếu thu / chi có đối tác mới ghi | IT `BooksTests.A_retail_sale_writes_no_debt_a_sale_to_a_partner_does`, `BooksTests.Confirmed_market_order_becomes_an_approved_online_sales_invoice` (không dòng công nợ); ảnh `UC22_seller-cong-no_desktop.png` | ✅ |
| UC22 | Xem chi tiết công nợ theo khách hàng | Tên đối tác → sổ chi tiết có số dư luỹ kế; `GET …/books/debts/{partnerId}` | IT `BooksTests` | ✅ |
| UC22 | Tìm kiếm | Ô tìm + kỳ + phía (phải thu / phải trả) | Ảnh như trên | ✅ |
| UC22 | Chọn số bản ghi / trang | `showSizeChanger` | Ảnh như trên | ✅ |
| UC22 | Thống kê | Tab thống kê: top nợ, nợ quá hạn; Xuất Excel | IT `BooksTests` (xuất Excel) | ✅ |
| UC23 | Xem danh sách / Thêm mới / Duyệt đơn / Sửa / Xoá / Tìm kiếm | `/nhap-hang` `s/StockDocumentsPage.tsx`; duyệt mới cộng tồn + ghi nợ NCC; sửa / xoá chỉ khi chờ duyệt; duyệt có khoá phiên bản `xmin`, giá vốn bình quân `numeric(18,4)` tính trong một câu UPDATE (**L263**) | IT `BooksTests.Receipt_and_sale_move_stock_cost_and_debt_only_when_approved`; ảnh `UC23_seller-nhap-hang_desktop.png`; `StockApprovalConcurrencyTests.A_receipt_with_a_zero_total_approved_three_times_at_once_adds_the_stock_once`, `…Receipts_of_one_sku_approved_at_once_weigh_the_average_cost_over_all_of_them`, `…The_average_cost_keeps_the_part_of_a_dong_a_receipt_divides_into` | ✅ ×6 |
| UC23 | In phiếu nhập | PDF mẫu 01-VT; `GET …/stock-documents/{id}/print` | IT `BooksTests` | ✅ |
| UC23 | In barcode | Tem Code 128, số tem = số lượng nhập; `GET …/{id}/labels`; mã có dấu in không dấu, ký tự không in được → 409 nêu tên hàng, vạch co theo ô tem (**L266**) | IT `BooksTests.Barcode_labels_need_a_code_and_other_shops_see_nothing` (tệp `%PDF-`), `BooksTests.Labels_of_a_sku_code_with_diacritics_print_it_without_them_and_a_code_that_cannot_be_printed_is_named`; unit `BarcodeLabelPdfTests.A_label_sheet_is_a_real_pdf_whatever_the_length_of_the_code` | ✅ |
| UC24 | Xem danh sách / Thêm mới / Duyệt đơn / Sửa / Xoá / Tìm kiếm | `/xuat-ban` (cùng component; lọc tại cửa hàng / đơn trên sàn; đơn sàn tự sinh phiếu xuất); duyệt song song chỉ một lệnh thắng (**L263**); đơn sàn bị huỷ ở Chờ lấy hàng / hoàn về / hoàn tiền không trả hàng → phiếu TH đảo liên kết PX (**L265**) | IT `BooksTests.Confirmed_market_order_becomes_an_approved_online_sales_invoice`; ảnh `UC24_seller-xuat-ban_desktop.png`; `StockApprovalConcurrencyTests.A_retail_sale_approved_three_times_at_once_takes_the_stock_once`; `OnlineBookReversalTests.An_order_cancelled_while_waiting_for_pickup_reverses_its_sales_invoice`, `…A_parcel_the_carrier_brings_back_reverses_the_sales_invoice`, `…A_refund_without_the_goods_lowers_revenue_but_not_the_cost` | ✅ ×6 |
| UC24 | Kết xuất excel | "Xuất Excel"; `GET …/stock-documents/export` | IT `BooksTests` (export) | ✅ |
| UC24 | In phiếu xuất | PDF mẫu 02-VT | IT `BooksTests` | ✅ |
| UC24 | In barcode | Như UC23 | IT `BooksTests.Barcode_labels…` | ✅ |
| UC25 | Xem danh sách / Thêm mới / Duyệt đơn / Sửa / Xoá / Tìm kiếm / In phiếu nhập / In barcode | `/phieu-tra-hang` (khách trả / trả NCC, liên kết phiếu gốc; trả hàng sàn tự sinh phiếu `TH…`); duyệt song song chỉ một lệnh thắng (**L263**); phiếu gốc bắt buộc (khách trả ← phiếu xuất bán, trả NCC ← phiếu nhập, đã duyệt), số trả ≤ đã xuất / nhập − đã trả, đối tác theo phiếu gốc, sửa giữ liên kết (**L264**) | UT `BooksTests.Approved_documents_are_frozen_and_debt_signs_follow_the_kind`; IT luồng trả hàng sàn → phiếu `TH`; `StockApprovalConcurrencyTests.A_customer_return_without_a_partner_approved_three_times_at_once_puts_the_goods_back_once`; `StockReturnTests.A_supplier_return_takes_the_goods_out_and_lowers_what_the_shop_owes`, `…A_customer_return_puts_the_goods_back_at_their_cost_and_lowers_what_the_customer_owes`, `…A_return_needs_an_approved_document_of_the_matching_kind_with_the_goods_and_the_partner_of_that_document`, `…Earlier_returns_count_and_an_edit_keeps_the_link_to_the_source_document`, `…Three_returns_of_one_sale_saved_at_once_take_back_no_more_than_was_sold` | ✅ ×8 |
| UC26 | Chọn thời gian báo cáo | `/xuat-nhap-ton` `s/XntReportPage.tsx`: hôm nay / tuần / tháng / quý / tuỳ chọn | IT `BooksTests` (XNT) | ✅ |
| UC26 | Báo cáo tổng hợp XNT | Tab "Tổng hợp"; giá trị theo giá vốn ghi trên từng dòng sổ kho lúc biến động, không theo giá vốn hôm nay (**L267**) | IT `BooksTests`, `XntValueTests.Two_months_bought_at_different_prices_keep_each_months_own_values` (đối chiếu SQL độc lập trên chứng từ) | ✅ |
| UC26 | XNT theo nhà cung cấp | Tab "Theo NCC": phiếu nhập / trả NCC tính đúng NCC của phiếu; bán, đơn sàn, tồn đầu chia theo tỷ lệ đã nhập từ mỗi NCC (**L267**) | IT `XntValueTests.A_sku_bought_from_two_suppliers_is_split_between_them_by_their_own_documents` | ✅ |
| UC26 | XNT theo loại hàng | Tab "Theo loại hàng" + xuất Excel (Phase 17 mục 21: không tái hiện lỗi — tệp đã đúng, thiếu phép thử mở tệp) | IT `XntValueTests.The_excel_file_by_category_and_by_product_holds_the_rows_and_the_totals_of_the_screen` (đọc tệp xlsx: tiêu đề, từng dòng khớp màn hình, dòng Tổng cộng) | ✅ |
| UC26 | XNT theo hàng hoá | Tab "Theo hàng hoá" + xuất Excel / PDF | IT `BooksTests` (PDF), `XntValueTests.The_excel_file_by_category_and_by_product_holds_the_rows_and_the_totals_of_the_screen` (xlsx) | ✅ |
| UC27 | Thống kê doanh số theo biểu đồ | `/thong-ke` tab "Doanh số & doanh thu": biểu đồ "Doanh số của cửa hàng" (số phiếu bán, số lượng bán thuần). **Định nghĩa (L268):** doanh số và doanh thu cùng một nguồn — phiếu xuất bán đã duyệt (tại quầy + đơn sàn) trừ phiếu khách trả, theo ngày chứng từ; doanh số = số phiếu + số lượng, doanh thu = tiền chưa VAT. Trang `/phan-tich` ghi "Giá trị đơn sàn" (đơn sàn đã đặt, phân tích lượt xem) | IT `SalesStatsTests.Doanh_so_and_doanh_thu_come_from_the_same_documents_and_match_an_independent_query` (đối chiếu SQL độc lập), `AdminReportTests.Funnel_and_seller_analytics_follow_views_cart_adds_and_orders` | ✅ |
| UC27 | Thống kê doanh thu theo biểu đồ | `/thong-ke` tab "Doanh thu": biểu đồ "Doanh thu thuần của cửa hàng" (**L227**, `StaffRevenuePointDto.Total`) | IT `BooksTests.Receipt_and_sale…` (kiểm `series[].total`) | ✅ |
| UC27 | Thống kê doanh thu nhân viên theo biểu đồ | Cùng tab, cột chồng top 5 nhân viên `s/SalesStatsPage.tsx`; phiếu xuất bán có ô "Nhân viên bán", phiếu khách trả (tay và đơn sàn) tính cho nhân viên của phiếu bán gốc (**L268**) | IT `BooksTests` (staff-revenue), `SalesStatsTests.The_seller_is_chosen_on_the_invoice_and_a_return_counts_against_the_seller_of_the_sale`, `OnlineBookReversalTests.An_order_cancelled_while_waiting_for_pickup_reverses_its_sales_invoice` | ✅ |
| UC27 | Thống kê đơn hàng cảnh báo | Tab "Đơn hàng cảnh báo" (quá hạn xác nhận / gửi / giao, khiếu nại, yêu cầu huỷ); mỗi đơn một loại theo ưu tiên khiếu nại → yêu cầu huỷ → quá hạn giao → quá hạn gửi → quá hạn xác nhận, đếm trên toàn bộ đơn, danh sách phân trang (**L269**) | IT `SalesStatsTests.Each_order_is_warned_once_under_its_most_urgent_kind_and_every_kind_is_counted_without_a_cap` (đủ 5 loại) | ✅ |
| UC27 | Thống kê doanh thu của nhân viên | Bảng doanh thu / trả / thuần / giá vốn / lãi gộp | IT `BooksTests` | ✅ |

## C. Sàn thương mại (tác nhân ND — web + app di động)

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu (web · app) | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| UC28 | Xem danh sách danh mục | Trang chủ lưới danh mục `w/pages/HomePage.tsx` · `m/(tabs)/danh-muc.tsx` | IT `CatalogTests.Category_tree_is_public_and_admin_cannot_create_cycles_or_a_fourth_level`; e2e `e2e.spec.cjs` "Click danh mục…"; ảnh `UC28_web-trang-chu_*` | ✅ |
| UC28 | Xem sản phẩm theo danh mục | `/danh-muc/:slug` (lọc giá, thương hiệu, nơi bán, đánh giá, Hàng Việt Nam) · `m/danh-muc/[slug].tsx` | e2e như trên; IT `MobileGapsTests.Shop_reviews_flash_sale_filter_category_sort_and_product_vouchers` | ✅ |
| UC29 | Nhập tìm kiếm | Ô tìm header (gợi ý, không dấu, sai chính tả, lịch sử, từ khoá hot) · `m/tim-kiem.tsx`; `GET /api/search/products`, `/search/suggest` | IT `StorefrontTests.Accent_insensitive_typo_tolerant_and_synonyms`; e2e "Tìm dien thoai (không dấu)…" | ✅ |
| UC29 | Tìm kiếm theo ảnh | Nút camera → `/tim-kiem-theo-anh` `w/pages/ImageSearchPage.tsx` · `m/tim-kiem-anh.tsx`; `POST /api/search/image` → dịch vụ `image-search/` (CLIP + FAISS) | IT `ImageSearchTests.A_photo_returns_visible_products_in_the_services_order`; pytest `image-search/` (3) | ✅ |
| UC29 | Sắp xếp mới nhất / bán chạy / giá thấp→cao / giá cao→thấp | `w/pages/SearchResults.tsx` · `mobile/src/features/discovery/components.tsx`; `sort=Newest/BestSelling/PriceAsc/PriceDesc` | e2e "Sắp xếp theo giá tăng dần hoạt động", g2-ui "Bộ lọc và sắp xếp nằm trên URL…" | ✅ ×4 |
| UC30 | Xem danh sách / Xem chi tiết sản phẩm nổi bật | Khối "Sản phẩm nổi bật" trang chủ (QTHT chọn ở Marketing) · `m/(tabs)/index.tsx`; `GET /api/home/featured` | IT `FeaturedProductTests.Admin_picks_featured_products_in_order` | ✅ ×2 |
| UC31 | Xem danh sách sản phẩm | Gợi ý hôm nay / lưới tìm kiếm | e2e "Nút Xem Thêm tải thêm sản phẩm gợi ý" | ✅ |
| UC31 | Thêm vào yêu thích | Tim ở trang chi tiết / thẻ SP · `m/product/[id].tsx` | e2e "Yêu thích: khách bị chuyển tới đăng nhập…" | ✅ |
| UC31 | Xem chi tiết | `/san-pham/:id` (ảnh + video, giá Chợ Tết, bảo hành, Hàng Việt Nam) | e2e "Click sản phẩm mở trang chi tiết đầy đủ", `product-page.spec.cjs` | ✅ |
| UC31 | Xem đánh giá | `w/components/ProductReviews.tsx` (lọc sao, ảnh) · `m/danh-gia/[productId].tsx` | IT `Reviews_can_be_filtered_by_the_variant_bought…`; e2e g2-ui "Đánh giá Hữu ích…" | ✅ |
| UC31 | Chọn thuộc tính | Chip phân loại → giá / tồn / ảnh | e2e "Bắt buộc chọn phân loại…" | ✅ |
| UC31 | Thêm vào giỏ hàng | "Thêm vào giỏ"; `POST /api/cart/items` | e2e g2-ui "Chọn phân loại… thêm vào giỏ đúng SKU" | ✅ |
| UC31 | Mua ngay | "Mua ngay" | e2e `product-page.spec.cjs` "Mua ngay: sang thẳng thanh toán…" | ✅ |
| UC31 | Xem shop bán sản phẩm | "Xem shop" | IT `The_shop_block_of_a_product_and_the_shop_page_show_the_shops_rating` | ✅ |
| UC31 | Nhắn tin với shop | "Chat ngay" kèm thẻ SP (SignalR) | e2e `chat.spec.cjs` | ✅ |
| UC32 | Xem danh sách / chi tiết SP liên quan | "Có thể bạn cũng thích"; `GET /api/products/{id}/related` · app có | Mã `ProductDetail.tsx`; ảnh trang chi tiết | ✅ ×2 |
| UC33 | Xem danh sách / chi tiết SP khác (cùng shop) | Khối SP của shop; `GET /api/products/{id}/shop-products` · app có | Mã như trên | ✅ ×2 |
| UC34 | Xem thông tin | `/shop/:slug` tab "Hồ sơ shop" `w/pages/ShopPage.tsx` · `m/shop/[id].tsx` | IT `ShopProfileTests`; ảnh `UC34_*` | ✅ |
| UC34 | Xem danh sách sản phẩm / Xem chi tiết sản phẩm | Tab "Tất cả sản phẩm", danh mục của shop | e2e `storefront-extras.spec.cjs` "…trang shop tìm trong shop…" | ✅ ×2 |
| UC34 | Theo dõi | "Theo dõi" / bỏ theo dõi | e2e "Trang Shop: theo dõi tăng số người theo dõi" | ✅ |
| UC34 | Nhắn tin với shop | "Chat ngay" | e2e `chat.spec.cjs` | ✅ |
| UC34 | Xem số người theo dõi / Xem số sản phẩm | Đầu trang shop | e2e theo dõi (như trên) | ✅ ×2 |
| UC34 | Xem đánh giá shop | Web: tab "Đánh giá" (**L230**, `w/components/ShopReviews.tsx`) · app: tab đánh giá; `GET /api/shops/{id}/reviews` | IT `MobileGapsTests.Shop_reviews_…` | ✅ |
| UC35 | Xem danh sách / Tìm kiếm / Xem thời hạn / Lấy mã / Mua ngay | `/ma-giam-gia` `w/pages/VoucherHubPage.tsx` · `m/trung-tam-voucher.tsx` | IT `VoucherHubTests.Hub_lists_platform_and_shop_vouchers_and_searches_by_shop_name`; ảnh `UC35_*` | ✅ ×5 |
| UC36 | Xem danh sách tin tức | `/tin-tuc` `w/pages/NewsPage.tsx` · `m/tin-tuc/index.tsx` | IT `PostTests.Admin_publishes_and_readers_view_and_comment`; ảnh `UC36_*` | ✅ |
| UC36 | Xem chi tiết | `/tin-tuc/:slug` `w/pages/PostPage.tsx` | IT như trên | ✅ |
| UC36 | Xem tên tác giả / thời gian đăng / số lượt xem | Thẻ bài `w/components/PostTile.tsx` và trang chi tiết · app có | IT `PostTests` (lượt xem) | ✅ ×3 |
| UC36 | Xem số lượt bình luận | Cả danh sách (`PostTile.tsx`) và chi tiết (`PostPage.tsx`) · app có | IT `PostTests` | ✅ |
| UC36 | Xem bình luận / Bình luận | `PostPage.tsx` (phải đăng nhập, lọc từ cấm `CONTENT.BANNED_WORDS`, QTHT ẩn / xoá) | IT `PostTests` | ✅ ×2 |
| UC37 | Xem danh sách / chi tiết bài viết nổi bật | Khối "Bài viết nổi bật" trang chủ · app có | IT `PostTests` (cờ nổi bật) | ✅ ×2 |
| UC38 | Xem bài viết banner / chi tiết | Slider đầu `/tin-tuc` (`posts?banner=true`); banner trang chủ trỏ được tới bài viết · app: trang chủ có slider bài viết banner dưới banner marketing (`m/(tabs)/index.tsx`, `features/discovery/bannerPosts.ts`), chạm mở bài | IT `PostTests`; mobile `test/phase15.test.mjs` | ✅ |
| UC39 | Đăng nhập | `/dang-nhap` (SĐT / email / mã đoàn viên + mật khẩu, OTP SMS) · `m/dang-nhap.tsx` (+ vân tay / Face ID) | IT `IdentityTests.Phone_otp_registration_then_password_login`, `Login_with_otp`; e2e "Đăng nhập cập nhật trạng thái header"; Maestro `session.yaml` (xanh trên Android + iOS, lượt `android-e2e` 48715698548 / `ios-e2e` 48715698672, 11/12/2026) | ✅ |
| UC39 | Đăng xuất | Header, trang tài khoản · tab "Tôi" | IT `Logout_ends_the_session_immediately` | ✅ |
| UC40 | Đăng ký tài khoản | `/dang-ky` (đơn vị công đoàn, tỉnh / xã, OTP; SĐT đã import → `/kich-hoat`) · `m/tai-khoan/dang-ky.tsx` | e2e "Đăng ký bằng SĐT + OTP…", `register-email.spec.cjs`; Maestro `register.yaml`, `activate.yaml` (xanh trên Android + iOS, lượt `android-e2e` 48715698548 / `ios-e2e` 48715698672, 11/12/2026) | ✅ |
| UC40 | Quên mật khẩu | `/quen-mat-khau` · `m/tai-khoan/quen-mat-khau.tsx` | IT `Forgot_password_resets_and_ends_every_session` | ✅ |
| UC41 | Xem / Sửa / Chọn ảnh đại diện / Đổi mật khẩu | `/tai-khoan/ho-so`, `/tai-khoan/mat-khau` · `m/tai-khoan/thong-tin.tsx` | IT `Profile_update_and_phone_change_via_otp`; e2e `account.spec.cjs` "Đổi ảnh đại diện…" | ✅ ×4 |
| UC42 | Xem / Thêm / Sửa / Xoá / Đặt mặc định | `/tai-khoan/dia-chi` (tỉnh – xã 2 cấp) · `m/so-dia-chi/` | IT `First_address_becomes_default_and_hierarchy_is_validated`, `Parallel_set_default_leaves_exactly_one_default`, `Deleting_the_default_promotes_another_address`; e2e `address-map.spec.cjs` | ✅ ×5 |
| UC43 | Xem thông tin | `/tai-khoan/voucher` (phiếu quà tặng Công đoàn + voucher shop / sàn) · `m/kho-voucher.tsx` | IT `GiftVoucherTests`; ảnh `UC43_*` | ✅ |
| UC43 | Xem thời gian còn lại | Phiếu quà tặng + voucher shop / sàn "Còn x ngày / giờ / phút" (**L229**) | vitest `gift-time-left.test.ts` | ✅ |
| UC43 | Mua ngay với voucher | Nút "Mua ngay" (**L229**, `voucherBuyNowPath`) mang mã tới thanh toán và áp sẵn (**L270**: web `carryVoucherToCheckout`, app `carriedVoucher`) | e2e `p17-market.spec.cjs` › "UC43 Mua ngay với voucher"; Maestro `wallet-voucher.yaml`; vitest `voucher-search.test.ts` › "carrying a wallet voucher to the checkout" | ✅ |
| UC44 | Xem danh sách đơn chờ xác nhận | `/tai-khoan/don-mua` tab "Chờ xác nhận" · `m/don-hang/index.tsx` tab "Chờ xác nhận" (có số đếm); `GET /api/orders?tab=PendingConfirm`, `GET /api/orders/counts` → `pendingConfirm` | IT `MobileGapsTests.Pending_confirm_and_awaiting_pickup_are_separate_tabs_with_their_own_counts`; vitest `order-tabs.test.ts`; mobile `test/phase15.test.mjs` | ✅ |
| UC44 | Xem chi tiết đơn / Xem thông tin shop | `/tai-khoan/don-mua/:code` (hành trình, shop, chat) · `m/don-hang/[code].tsx` | e2e `orders.spec.cjs` "Đơn mua → Liên hệ shop…" | ✅ ×2 |
| UC44 | Huỷ đơn | "Huỷ đơn" (lý do, hoàn voucher / phiếu quà tặng) | IT `Buyer_cancels_before_confirmation…`; e2e `orders.spec.cjs` "Huỷ trước xác nhận…"; Maestro `cancel-refund.yaml` (xanh trên Android + iOS, lượt `android-e2e` 48715698548 / `ios-e2e` 48715698672, 11/12/2026) | ✅ |
| UC45 | Xem danh sách đơn chờ lấy hàng | Tab "Chờ lấy hàng" riêng trên web và app; `tab=AwaitingPickup`, đếm `awaitingPickup` | IT, vitest, mobile như UC44 | ✅ |
| UC45 | Xem chi tiết / Xem thông tin shop | Như UC44 | e2e như trên | ✅ ×2 |
| UC45 | Huỷ đơn | **Cách hiểu (Phase 17 mục 26):** đơn chờ lấy hàng shop đã chuẩn bị, nên "Huỷ đơn" ở tab này là *yêu cầu huỷ* — nút "Gửi yêu cầu huỷ" (web, app), shop đồng ý thì huỷ, từ chối kèm lý do thì đơn vẫn đi; ghi trong `HDSD_NguoiMua.md`. `POST /api/orders/{code}/cancel-request` | IT `After_confirmation_the_buyer_must_ask_and_the_shop_may_refuse` | ✅ |
| UC46 | Xem danh sách / chi tiết / thông tin shop (đang giao) | Tab "Chờ giao hàng" + dòng thời gian vận chuyển | e2e `orders.spec.cjs` "Người bán xác nhận → … Đã nhận" | ✅ ×3 |
| UC47 | Xem danh sách / chi tiết / thông tin shop (đã giao) | Tab "Hoàn thành" | e2e `orders.spec.cjs` | ✅ ×3 |
| UC47 | Mua lại | "Mua lại"; `POST /api/orders/{code}/buy-again` · app có | Mã `CommercePages.tsx` | ✅ |
| UC48 | Xem danh sách / chi tiết / thông tin shop (đã huỷ) / Mua lại | Tab "Đã huỷ" + "Mua lại" | e2e `orders.spec.cjs` (huỷ) | ✅ ×4 |
| UC49 | Xem danh sách / chi tiết đơn trả hàng | `/tai-khoan/tra-hang` `w/pages/account/AftercarePages.tsx` · `m/tra-hang/[code].tsx` | IT `Partial_returns_refund_exactly…`; e2e `orders.spec.cjs` "Trả 1 phần…" | ✅ ×2 |
| UC49 | Xem thông tin shop | Tên shop + nút "Liên hệ shop" trong chi tiết | Mã `AftercarePages.tsx` | ✅ |
| UC50 | Xem danh sách / chi tiết / Bỏ yêu thích | `/yeu-thich` · `m/yeu-thich.tsx` | e2e "Yêu thích…" | ✅ ×3 |
| UC51 | Xem danh sách / chi tiết / Xem shop | `/gio-hang` (nhóm theo shop, cảnh báo hết hàng / đổi giá, đồng bộ web ↔ app) · `m/(tabs)/gio-hang.tsx` | e2e "Giỏ hàng: checkbox…", "Cập nhật số lượng và xóa…" | ✅ ×3 |
| UC52 | Chọn sản phẩm mua hàng / Chọn mua hàng | Tick dòng trong giỏ → "Mua hàng" | e2e "Giỏ hàng: checkbox chọn item…", g2-ui "Thanh toán COD từ giỏ…" | ✅ ×2 |
| UC52 | Chọn / Thay đổi địa chỉ nhận hàng | `/thanh-toan` "Thay đổi" · `m/thanh-toan.tsx` | e2e `storefront-extras.spec.cjs` "Thanh toán: thêm địa chỉ mới…" | ✅ ×2 |
| UC52 | Chọn mã giảm giá | `w/components/VoucherPicker.tsx` (voucher shop + sàn + phiếu quà tặng Công đoàn) | e2e `commerce.spec.cjs` "Giỏ 2 shop + voucher…", `cart-voucher.spec.cjs` | ✅ |
| UC52 | Tìm kiếm mã giảm giá | Ô "Tìm theo mã hoặc tên voucher" (**L228**) + "Nhập mã" · app có | vitest `voucher-search.test.ts` › "voucher search in checkout" | ✅ |
| UC52 | Đặt hàng | "Đặt hàng" (tách đơn theo shop, Idempotency-Key; phiếu quà tặng bắt OTP) | e2e "Thanh toán cần đăng nhập; COD tạo đơn thật"; IT `CheckoutTests`, `GiftVoucherTests` | ✅ |
| UC52 | Xem thời gian dự kiến gửi hàng | "Shop gửi hàng dự kiến trước …" từng shop (`expectedShipDate`) | e2e `gvis4.spec.cjs` "Vận chuyển: một dòng…" | ✅ (app hiện ngày nhận dự kiến) |
| UC53 | Chọn sản phẩm / Chọn mua hàng | `/tai-khoan/mua-ho` `w/pages/account/GiftPages.tsx` → giỏ · `m/mua-ho.tsx`, `m/mua-ho/danh-sach.tsx` | IT `GiftVoucherTests.Officer_buys_for_a_member_of_their_union…`; Maestro `proxy.yaml` (xanh trên Android + iOS, lượt `android-e2e` 48715698548 / `ios-e2e` 48715698672, 11/12/2026); vitest `proxyBatch.test.ts` | ✅ ×2 |
| UC53 | Chọn người mua hộ, nhận hộ | Tìm đoàn viên trong đơn vị mình quản lý (tên / SĐT / mã); `GET /api/union/members` | IT như trên | ✅ |
| UC53 | Thay đổi thông tin người mua hộ, nhận hộ | Web: "Đổi đoàn viên", chọn địa chỉ của đoàn viên hoặc "+ Nhập người nhận khác" (tên, SĐT, tỉnh / xã, địa chỉ — `w/components/ProxyReceiverForm.tsx`, gửi `receiver`, không lưu sổ địa chỉ) · app: nhập tay người nhận. Đoàn viên thấy đơn với nhãn "Đặt hộ bởi …", chỉ xem | IT `MobileGapsTests.Officer_order_for_a_member_with_a_typed_receiver…`; vitest `proxy-receiver.test.ts`, `order-proxy.test.ts` | ✅ |
| UC53 | Chọn mã giảm giá / Tìm kiếm mã giảm giá | Cùng `VoucherPicker` (**L228**); phiếu quà tặng của đoàn viên, OTP gửi SĐT đoàn viên | IT `GiftVoucherTests`; vitest `voucher-search.test.ts` | ✅ ×2 |
| UC53 | Đặt hàng | Đặt một đơn hoặc đặt gộp nhiều đoàn viên (mỗi người một đơn) | IT `GiftVoucherTests`; vitest `proxyBatch.test.ts` | ✅ |
| UC53 | Theo dõi hành trình đơn hàng | Bảng "Đơn đã đặt hộ" → `/tai-khoan/don-mua/:code` (dòng thời gian vận chuyển) · `m/mua-ho/don-da-dat.tsx`; `GET /api/union/orders` | IT `MobileGapsTests` (đơn đặt hộ) | ✅ |
| UC54 | Xem thông tin giới thiệu / tuyển dụng / chính sách bảo mật | Bài chân trang "Giới thiệu chương trình", "Thông tin tuyển dụng" (`ContentSeeder.cs`), `/trang/chinh-sach-bao-mat` · `m/gioi-thieu.tsx` | IT `PostTests.Footer_pages_are_listed_in_order…`; vitest `uc55-pages.test.ts`; ảnh `UC54_*` | ✅ ×3 |
| UC55 | Trung tâm trợ giúp | `/tro-giup` (FAQ có tìm, hotline, chat CSKH) · `m/tro-giup.tsx` | IT `HelpPagesTests.Help_center_lists_every_UC55_page…`; ảnh `UC55_*` | ✅ |
| UC55 | HD mua hàng / HD bán hàng / đổi trả / thanh toán / bảo hành / điều khoản | `/trang/{huong-dan-mua-hang, huong-dan-ban-hang, chinh-sach-tra-hang, chinh-sach-thanh-toan, chinh-sach-bao-hanh, dieu-khoan-su-dung}` (link ở footer) | IT `HelpPagesTests` (7 trang); vitest `uc55-pages.test.ts` | ✅ ×6 |
| UC55 | Xem chính sách quyền riêng tư | Trang riêng `/trang/chinh-sach-quyen-rieng-tu` (gieo nếu thiếu, `ContentSeeder`; nội dung theo NĐ 13/2023 đúng các chức năng đã làm: bản ghi đồng ý, CCCD mã hoá, che SĐT, OTP mua hộ, nhật ký xem / xuất dữ liệu, tải dữ liệu, xoá tài khoản); link ở footer, trợ giúp web và `m/tro-giup.tsx`; badge UC55 | IT `HelpPagesTests.Privacy_policy_is_its_own_page…`; vitest `uc55-pages.test.ts`; mobile `test/phase15.test.mjs` | ✅ |
| UC56 | Xem địa chỉ / SĐT / email | Footer `w/components/Footer.tsx` (từ `GET /api/site/info`) · `m/lien-he.tsx` | e2e "Footer hiển thị đầy đủ" | ✅ ×3 |
| UC56 | Xem số lượt truy cập | Footer: tổng / hôm nay / đang trực tuyến (Redis HyperLogLog, flush `engage.visit_stats`) · `m/lien-he.tsx` | IT `VisitCounterTests.Distinct_visitors_are_counted_once_and_flushed_to_the_database` | ✅ |
| UC29 | Sắp xếp (phép thử giao diện, Phase 17 mục 27) | Thanh sắp xếp kết quả tìm kiếm của app | Maestro `search-sort.yaml` (Android + iOS); IT tìm kiếm như trên | ✅ |
| UC29 | Tìm kiếm theo ảnh (phép thử giao diện, mục 27) | Chọn ảnh từ thư viện → dịch vụ tìm ảnh | Maestro `image-search.yaml`; e2e `d2-coverage.spec.cjs` › "UC29: tìm kiếm theo ảnh" | ✅ |
| UC36 | Bình luận (phép thử giao diện, mục 27) | Đã đăng nhập → gửi bình luận → thấy bình luận | Maestro `news-comment.yaml`; e2e `d2-coverage.spec.cjs` › "UC36–38" | ✅ |
| UC42 | Xem / Thêm / Sửa / Cài mặc định / Xoá (phép thử giao diện, mục 27) | Sổ địa chỉ của app, 5 thao tác trên một địa chỉ mới | Maestro `address-book.yaml` | ✅ |
| UC50 | Thêm / bỏ yêu thích (phép thử giao diện, mục 27) | Tim ở trang sản phẩm → danh sách yêu thích → bỏ | Maestro `wishlist.yaml` | ✅ |
| UC35 / UC43 | Lấy mã (phép thử giao diện, mục 27) | App: trung tâm voucher "Lấy mã" → kho voucher; web: kho voucher "Lưu" | Maestro `voucher-claim.yaml`; e2e `p17-market.spec.cjs` › "UC43 lấy mã ngay ở kho voucher" | ✅ |
| UC34 | Theo dõi (phép thử giao diện, mục 27) | Theo dõi / bỏ theo dõi shop trên app | Maestro `shop-follow.yaml` | ✅ |
| UC64 | Landing page `/lp/:slug` (phép thử giao diện, mục 27) | Web và app mở trang theo slug, khối văn bản, nút CTA, lượt xem tăng; slug không có → báo không tìm thấy | e2e `p17-market.spec.cjs` › "UC64 landing page /lp/:slug"; Maestro `landing-page.yaml` | ✅ |
| UC59 | Quản trị Flash Sale (phép thử giao diện, mục 27) | Tạo chương trình trên màn quản trị, đổi khung giờ | e2e `p17-admin.spec.cjs` › "UC59 Flash Sale" | ✅ |

## D. CRM (ứng dụng admin, vai trò `CRM_MANAGER`)

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| UC57 | Đăng nhập / Đăng xuất | Đăng nhập admin (chính sách như UC01), nhóm menu "CRM" theo quyền (`admin/src/App.tsx`) | IT `IdentityTests` (đăng nhập, đăng xuất); ảnh `UC01_admin-dang-nhap_desktop.png` | ✅ ×2 |
| UC58 | Xem danh sách | `/voucher` `a/VouchersPage.tsx`; `GET /api/admin/vouchers` `C/Admin/CommerceAdminControllers.cs` | IT `CrmVoucherTests.Used_vouchers_keep_their_value_cannot_be_deleted_and_list_their_users`; e2e `admin-vouchers.spec.cjs`; ảnh `UC58_admin-voucher_desktop.png` | ✅ |
| UC58 | Thêm mới | "Tạo voucher" (phạm vi, đối tượng: đơn vị công đoàn / tỉnh / hạng) | IT `CrmVoucherTests.Targeted_vouchers_apply_only_to_members_of_the_province_or_union` | ✅ |
| UC58 | Xem chi tiết | "Xem / sửa" (form đủ trường) | IT `CrmVoucherTests` | ✅ |
| UC58 | Xem chi tiết người dùng đã sử dụng voucher | "Người đã dùng" → drawer; `GET /api/admin/vouchers/{id}/usages` | IT `…list_their_users` | ✅ |
| UC58 | Sửa | Khoá giá trị khi đã có lượt dùng; `PUT /api/admin/vouchers/{id}` | IT `…keep_their_value…` | ✅ |
| UC58 | Xoá | Chỉ khi chưa ai dùng | IT `…cannot_be_deleted…` | ✅ |
| UC58 | Tìm kiếm | Ô tìm + lọc trạng thái / loại | IT `CrmVoucherTests` (`?q=&state=`) | ✅ |
| UC58 | Thay đổi trạng thái | "Dừng voucher" / "Bật lại" | IT `CrmVoucherTests` | ✅ |
| UC59 | Xem danh sách | `/crm/flash-sale` `a/FlashProgramsPage.tsx`; `C/MarketingControllers.cs` | IT `CrmFlashSaleTests.The_crm_runs_a_flash_sale_programme_end_to_end`; ảnh `UC59_admin-crm-flash-sale_desktop.png` | ✅ |
| UC59 | Tạo chương trình / Xem chi tiết / Sửa / Sao chép / Xoá / Tìm kiếm / Thay đổi trạng thái | Nút "Tạo chương trình", "Chi tiết" (drawer: sản phẩm, duyệt đăng ký, đổi tên), "Sao chép", "Xoá" (khi chưa bán), ô tìm, "Huỷ" / "Mở lại". Sàn: đếm ngược + thanh "đã bán", trừ suất Redis | IT `CrmFlashSaleTests` (cả luồng); e2e `flash.spec.cjs` | ✅ ×7 |
| UC59 | Sửa khung giờ | Nút "Đổi khung giờ" (chưa bắt đầu); đang diễn ra / đã kết thúc → chặn kèm lý do; giá Flash dời theo (**L271**). `PUT …/flash-programs/{id}/time` | IT `CrmFlashSaleTests.An_upcoming_programme_moves_to_another_hour_with_its_prices_a_running_one_is_refused_with_the_reason`, `CrmFlashSaleTests.Three_programmes_moved_to_the_same_hour_at_once_leave_one_programme_there` | ✅ |
| UC60 | Xem danh sách | `/crm/khach-hang` `a/CrmCustomersPage.tsx`; `C/Admin/CrmControllers.cs` | IT `CrmCustomerTests.Customers_are_created_imported_and_ranked_into_tiers`; ảnh `UC60_*` | ✅ |
| UC60 | Import excel | "Nhập Excel" (tệp mẫu, lỗi theo dòng) | IT như trên | ✅ |
| UC60 | Thêm mới khách hàng | "Thêm khách hàng" | IT như trên | ✅ |
| UC60 | Xem chi tiết | "Xem" → hồ sơ 360° | IT `Customer_pages_need_the_crm_permission_and_unknown_customers_are_not_found` | ✅ |
| UC60 | Xem lịch sử mua hàng | Tab "Lịch sử mua hàng"; `GET …/customers/{id}/orders` | IT như trên | ✅ |
| UC60 | Xem người dùng sử dụng voucher | Tab "Voucher đã dùng"; `GET …/customers/{id}/vouchers` | Mã `CrmCustomersPage.tsx`; phía voucher: IT `CrmVoucherTests` (`/usages`) | ✅ |
| UC60 | Tìm kiếm | Ô tìm không dấu + lọc hạng / trạng thái / chi tiêu | IT `Customers_are_created…` (`?q=`) | ✅ |
| UC61 | Xem danh sách / Thêm mới / Xem chi tiết / Sửa / Xoá / Tìm kiếm | `/crm/trang-thai` `a/CrmCatalogPages.tsx` ("Xem / sửa" form đủ trường; không xoá trạng thái đang dùng) | IT `CrmCustomerTests.Statuses_are_managed_and_a_used_status_cannot_be_deleted`; ảnh `UC61_*` | ✅ ×6 |
| UC61 | Tác dụng của trạng thái (Phase 17 mục 29) | **Chọn: thuộc tính phân loại** — lọc danh sách khách hàng, xuất Excel, chọn tập nhận chiến dịch; không tự chặn / cấp quyền. Ghi rõ trên `/crm/trang-thai` và HDSD. Chốt 14/12/2026 theo Shopee (**Q57**): trạng thái không chặn mua; ưu đãi theo nhóm khách đi bằng voucher — thêm đối tượng "Khách hàng mua lại" (đã có đơn hoàn thành; voucher shop tính đơn ở chính shop đó, "Khách hàng mới" cũng vậy) cho voucher shop và voucher sàn | IT `CrmCustomerTests.Statuses_are_managed_and_a_used_status_cannot_be_deleted` (lọc theo trạng thái), `FulfilmentTests.Shop_vouchers_for_new_and_repeat_buyers_count_orders_at_that_shop_only`; vitest seller `voucher-form.test.ts` | ✅ |
| UC62 | Xem danh sách / Thêm mới / Xem chi tiết / Sửa / Xoá / Tìm kiếm | `/crm/hang` (điều kiện, quyền lợi, biểu tượng; job đêm `crm.customer-ranking`) | IT `Customers_are_created_imported_and_ranked_into_tiers`; ảnh `UC62_*` | ✅ ×6 |
| UC62 | Quyền lợi theo hạng → giới hạn voucher, hiện cho người mua (Phase 17 mục 30) | Voucher nhắm hạng ghi "Dành cho hạng …" (web `/ma-giam-gia`, `/tai-khoan/voucher`; app trung tâm + kho voucher); người khác hạng thấy lý do nêu tên hạng; thẻ "Hạng … — quyền lợi" (quyền lợi + voucher của hạng, lưu ngay) ở kho voucher web + app; quản trị `/crm/hang` cột "Voucher theo hạng" | IT `CrmVoucherTests.A_tier_voucher_names_its_tier_to_other_buyers_and_the_tier_card_lists_it_with_the_benefits`; vitest `tier-note.test.ts` | ✅ |
| UC63 | Xem danh sách / Thêm mới / Xem chi tiết / Sửa / Xoá / Tìm kiếm | `/crm/chien-dich` `a/CrmCampaignsPage.tsx` (tập khách theo bộ lọc, kênh in-app / push / SMS / email, thống kê nhận / mở / click / đơn) | IT `CrmCampaignTests.A_campaign_reaches_its_target_set_and_counts_opens_and_clicks`, `A_scheduled_campaign_waits_for_its_time_and_can_be_cancelled_and_deleted`; ảnh `UC63_*` | ✅ ×6 |
| UC63 | Chiến dịch nhắm một hạng → thông báo trong ứng dụng (Phase 17 mục 31) | Tập khách theo hạng (UC62): chỉ khách trong hạng nhận thông báo, người ngoài hạng không; máy chủ đã đúng — không tái hiện lỗi, bổ sung phép thử | IT `CrmCampaignTests.A_campaign_aimed_at_a_tier_notifies_that_tiers_members_in_the_app_and_nobody_else`; e2e `p17-admin.spec.cjs` › "UC63 chiến dịch nhắm một hạng" | ✅ |
| UC64 | Xem danh sách / Thêm mới / Xem chi tiết / Sửa / Xoá | `/crm/landing-page` `a/LandingPagesPage.tsx` (trình dựng khối, xem trước desktop / mobile); sàn `/lp/{slug}` `w/pages/CampaignPage.tsx`; mẫu `/lp/cho-tet-cong-doan-2027` | IT `CrmCampaignTests.A_landing_page_has_text_image_and_cta_blocks_counts_views_and_previews_before_it_is_switched_on`; ảnh `UC64_*` | ✅ ×5 |

---

## 3.1 Yêu cầu chung đối với dịch vụ

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| 3.1 Dữ liệu | Dữ liệu thuộc sở hữu TLĐ; chuyển giao toàn bộ khi kết thúc / khi có yêu cầu, dạng truy xuất được | Admin `/ban-giao-du-lieu` `a/HandoverPage.tsx` (quyền `SYS.DATA.HANDOVER`, TLD_ADMIN): ZIP **mã hoá AES-256 bằng mật khẩu bàn giao** (hệ thống không lưu mật khẩu) gồm CSV từng bảng — cột mã hoá (CCCD, ngày sinh, số tài khoản) **đã giải mã** — + `SCHEMA.md` + toàn bộ tệp MinIO (`media/<bucket>/…`, `media/INDEX.csv`) + `database.dump`; ghi nhật ký tạo / tải — `b/Infrastructure/Ops/HandoverExport.cs` | IT `HandoverExportTests.Export_is_password_protected_decrypts_the_encrypted_columns_carries_the_files_and_the_download_is_audited` (KB71: đếm dòng, đọc CCCD rõ); ảnh `Muc11_admin-ban-giao-du-lieu_desktop.png` | ✅ |
| 3.1 Tài khoản chủ trì thuê | TLĐ có tài khoản hệ thống để truy cập, quản lý dữ liệu | Vai trò `TLD_ADMIN` (xem toàn bộ, báo cáo, nhật ký) — `docs/ATTT_CAP_DO_2.md` "Vai trò mặc định" | UT `OperatorAccessUnitTests.Only_tld_reads_the_system_logs_and_approves_break_glass` | ✅ |
| 3.1 Không truy cập dữ liệu | Nhà cung cấp vận hành mà không truy cập, khai thác dữ liệu của TLĐ | Vai trò `TECH_OPS` chỉ quyền vận hành; truy cập khẩn cấp phải TLĐ duyệt, tự thu hồi (`/truy-cap-khan-cap` `a/BreakGlassPage.tsx`); tài khoản CSDL riêng từng kỹ thuật viên không đọc bảng nghiệp vụ (`deploy/db/create-ops-user.sql`) | IT `OperatorAccessTests.Tech_ops_is_refused_on_every_business_and_personal_data_route`, `BreakGlass…Break_glass_needs_tld_approval_logs_every_request_and_is_revoked_automatically_at_expiry`; UT `Tech_ops_holds_only_operational_permissions` | ✅ |
| 3.1 Log | Giám sát qua log máy chủ, CSDL, log phần mềm; chủ trì thuê tra cứu được | `/nhat-ky-he-thong` `a/SystemLogsPage.tsx` 3 tab (phần mềm / CSDL / máy chủ, đọc Loki, mỗi lần tra cứu ghi nhật ký); thu log `deploy/monitoring/alloy/config.alloy`; `/nhat-ky` nhật ký thao tác | IT `Log_search_builds_logql_from_filters_bounds_range_and_lines_and_is_journaled`; UT `Log_queries_come_from_filters_and_quote_free_text`; `docs/VAN_HANH.md` 4.1 | ✅ Nhật ký CSDL đã bật sẵn trong `docker-compose.yml` và `deploy/docker-compose.bluemarket-vm.yml` (`log_connections`, `log_disconnections`, `log_statement=ddl`, `log_line_prefix` có `user=%u`; tài khoản người vận hành `log_statement=all` / pgaudit qua `create-ops-user.sql`), giữ bằng UT `DatabaseLogConfigTests`. Helm không chạy PostgreSQL (CSDL dịch vụ): đặt tham số ở nhà cung cấp theo `docs/VAN_HANH.md` 4.1; tên tham số audit trên FEP thật — nhóm E (Q9, dòng 3.2.2) |
| 3.1 Bàn giao khi chấm dứt sớm | Cung cấp toàn bộ dữ liệu, tài sản dạng truy xuất được; cam kết bảo mật | Như "3.1 Dữ liệu"; quy trình `docs/VAN_HANH.md` | Như trên | ✅ |
| 3.1 Bản quyền | Tài liệu chứng minh không vi phạm bản quyền; giấy chứng nhận quyền tác giả; sản xuất / chỉnh sửa tại Việt Nam | Hồ sơ pháp lý của nhà thầu (không thuộc mã nguồn). Mã: phụ thuộc mã nguồn mở có giấy phép (.NET, React, PostgreSQL…) | — | 🟡 Thủ tục pháp lý ngoài mã — chuẩn bị giấy chứng nhận đăng ký quyền tác giả cho ShopHub / Chợ Tết (nhóm E) |
| 3.1 Tài liệu phát sinh | Bàn giao tài liệu phát sinh | `docs/` (HDSD 3 vai trò, KIEN_TRUC, VAN_HANH, ATTT_CAP_DO_2, API) | — | ✅ |

## 3.2.2 Nền tảng công nghệ

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| 3.2.2 | HĐH máy chủ database / thành phần: Linux/Ubuntu | Image chạy Linux (`backend/Dockerfile` Debian bookworm, `image-search/Dockerfile` python-slim, nginx alpine); node K8s và VM triển khai Ubuntu | `deploy/helm/chotet`, `docs/VAN_HANH.md` | ✅ |
| 3.2.2 | HQT CSDL: Fujitsu Enterprise PostgreSQL | Chỉ dùng tính năng PostgreSQL chuẩn, extension trong danh sách cho phép; `deploy/db/check-compat.sql` | `docs/SPEC.md` 2.4; CI chạy PostgreSQL 16 | 🟡 Chưa chạy trên FEP thật (Q9, nhóm E) |
| 3.2.2 | Phần mềm lớp giữa: Nginx | Gateway `deploy/nginx/gateway.conf`, `gateway-https.conf`; Helm dùng đúng tệp này | UT `NginxConfigParityTests` | ✅ |
| 3.2.2 | Ngôn ngữ: Angular, C#, Python | C# (.NET 8 — backend), Python 3.12 (`image-search/`). Web dùng **React 18 + TypeScript** thay Angular — quyết định 09/12/2026 (**Q36**): cùng họ SPA TypeScript, giải trình tương đương trong Bảng đáp ứng kỹ thuật của hồ sơ | `docs/QUESTIONS.md` Q36, `docs/SPEC.md` mục 0 | 🟡 Lệch chữ HSMT (React ↔ Angular) — cần giải trình tương đương trong HSDT |
| 3.2.2 | Thành phần ngoài danh sách: Meilisearch (tìm kiếm) | Giữ Meilisearch (**Q10**); tự chuyển sang PostgreSQL (`unaccent` + `pg_trgm`) khi Meilisearch lỗi — `ResilientProductSearch` / `PostgresProductSearch` (`backend/src/ShopHub.Infrastructure/Search/ProductSearchServices.cs`) | `docs/QUESTIONS.md` Q10; PROGRESS Phase 8 (dispatcher không dừng khi Meilisearch chậm) | ✅ (ghi chú trong HSDT) |
| 3.2.2 | Công cụ: Visual Studio 2022, VS Code | `backend/ShopHub.sln` (mở bằng VS 2022), các gói TypeScript (VS Code) | — | ✅ |

## 3.2.3 An toàn thông tin cấp độ 2 (QĐ 742/QĐ-BTTTT)

Chi tiết từng dòng, mã nguồn, phép thử: `docs/ATTT_CAP_DO_2.md`. Màn hình cấu hình: admin `/chinh-sach-bao-mat`
`a/SecurityPage.tsx`.

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| 1.1 a | Giao diện quản lý tài khoản | `/nguoi-dung` (UC03), `/doan-vien`, `/crm/khach-hang` | IT `IdentityTests.Admin_user_search_pages_and_filters_in_sql` | ✅ |
| 1.1 b, c | Xác thực khi quản trị / cấu hình và khi sử dụng | JWT + `[RequirePermission]`; mỗi endpoint khai báo đúng một chế độ truy cập | UT `EndpointAuthorisationTests.Every_endpoint_declares_exactly_one_access_mode`; IT `CrossAccessTests.An_admin_without_the_permission_is_refused_on_every_admin_route` | ✅ |
| 1.2 | Lưu thông tin xác thực bằng hash SHA-256/512/SHA-3 | PBKDF2-HMAC-SHA512, 210.000 vòng (`backend/src/ShopHub.Infrastructure/Identity/SecurityImplementations.cs` `Pbkdf2PasswordHasher`) | `docs/ATTT_CAP_DO_2.md` 1.2 | ✅ |
| 1.3 a | Bắt đặt mật khẩu mới khi đăng nhập lần đầu bằng mật khẩu mặc định | `MustChangePassword` → `PasswordChangeGateMiddleware`. Mọi mật khẩu hệ thống cấp đều gắn cờ: admin gieo sẵn, nhân viên / chủ shop do quản trị tạo, mật khẩu tạm khi đặt lại, tài khoản mẫu và cán bộ công đoàn mẫu (seed in mật khẩu ra). Đoàn viên import không có mật khẩu — tự đặt khi kích hoạt (UC40). Migration `ForcePasswordChangeForIssuedPasswords` gắn cờ cho tài khoản đã có còn dùng mật khẩu được cấp (Phase 17 mục 32) | IT `IdentityTests.Seeded_admin_must_change_password_before_doing_anything_else`, `SecurityPolicyTests.Staff_account_gets_a_temporary_password…`, `IssuedPasswordTests.Sample_accounts_seeded_with_a_printed_password_must_change_it_at_the_first_sign_in`, `IssuedPasswordTests.Accounts_still_on_an_issued_password_are_flagged_by_the_backfill_and_chosen_passwords_are_left_alone`, `UnionDemoSeedTests.Demo_union_officer_members_and_gift_batch_are_seeded_once` | ✅ |
| 1.3 b | Quy tắc mật khẩu (số ký tự, loại ký tự) | `SECURITY.PASSWORD_MIN_LENGTH`, `…REQUIRE_UPPER/LOWER/DIGIT/SPECIAL`, `…HISTORY_COUNT` | IT `SecurityPolicyTests.New_password_follows_the_rules_and_may_not_repeat_a_recent_one` | ✅ |
| 1.3 c, d | Thời gian yêu cầu thay đổi mật khẩu / thời gian mật khẩu hợp lệ | Màn "Chính sách bảo mật" ghi đúng chữ HSMT: c) "Thời gian yêu cầu thay đổi mật khẩu (số ngày trước khi hết hạn)" = `SECURITY.PASSWORD_EXPIRY_WARN_DAYS`; d) "Thời gian mật khẩu hợp lệ – tài khoản quản trị / người dùng (ngày)" = `SECURITY.PASSWORD_MAX_AGE_DAYS_STAFF/MEMBER`. Trong thời gian yêu cầu thay đổi, cả 4 ứng dụng hiện băng nhắc kèm số ngày còn lại và lối đổi mật khẩu: quản trị, người bán, web người mua (`PasswordExpiryBanner`), app (tab Trang chủ và Tôi) (Phase 17 mục 34) | IT `SecurityPolicyTests.Me_reports_password_expiry_and_idle_timeout`, `SecurityPolicyTests.Password_age_settings_are_named_as_in_the_tender_1_3c_and_1_3d`; e2e `p17-market` "1.3c: mật khẩu sắp hết hạn → web người mua và kênh người bán nhắc đổi, ghi số ngày còn lại (mục 34)"; vitest `password-expiry.test.ts` (web, seller); node test `phase15.test.mjs` "ATTT 1.3c (Phase 17 item 34)…" (app) | ✅ |
| 1.3 đ, e | Khoá khi hết hạn, mở khi đổi thành công | `PasswordExpiry` (`AuthCommands.cs`). Cả bốn ứng dụng có màn đổi mật khẩu bắt buộc thay toàn bộ ứng dụng: quản trị, người bán, app di động, và web người mua (`PasswordChangeGate`, Phase 17 mục 33 — nói rõ "đã hết hạn" hay "mật khẩu hệ thống cấp"; đổi xong làm mới phiên và mua tiếp, không đăng nhập lại) | IT `SecurityPolicyTests.Expired_staff_password_only_allows_changing_it_then_unlocks`, `SecurityPolicyTests.Expired_member_password_is_gated_and_after_the_change_a_refresh_frees_the_same_session`; e2e `p17-market` "1.3đ/e: mật khẩu người mua hết hạn → chỉ còn màn đổi mật khẩu; đổi xong mua tiếp (mục 33)"; vitest `password-gate.test.ts` | ✅ |
| 1.4 a | Giao diện thiết lập giới hạn đăng nhập sai | `AUTH.MAX_FAILED_LOGIN`, `SECURITY.FAILED_LOGIN_WINDOW_MINUTES`, `AUTH.LOCKOUT_MINUTES` ở tab chính sách | IT `IdentityTests.Repeated_wrong_passwords_lock_the_account_temporarily`, `Parallel_wrong_passwords_still_trigger_the_lockout` | ✅ |
| 1.4 b | Cảnh báo người dùng khi vi phạm | "Bạn còn x lần thử" | IT `SecurityPolicyTests.Wrong_password_warns_tries_left_the_same_way_for_unknown_accounts` | ✅ |
| 1.4 c | Ngăn đăng nhập tự động | Captcha sau N lần sai, giới hạn tốc độ IP + tài khoản | IT `SecurityPolicyTests.After_three_failures_sign_in_needs_a_captcha_for_known_and_unknown_identifiers` | ✅ |
| 2.1 a, b | Timeout phiên, thông báo, đóng phiên, đăng nhập lại | `SECURITY.IDLE_TIMEOUT_MINUTES`; hộp "Phiên làm việc sắp hết" admin / seller / web (`useIdleTimeout.ts`, `w/components/IdleSessionGuard.tsx`), app `mobile/src/lib/idle.ts`. **Máy chủ cũng thực thi** (Phase 17 mục 35): mỗi yêu cầu có xác thực ghi `iam.refresh_tokens.last_activity_at` của phiên (`SessionActivityTracker`, tối đa 1 lần / phút); quá ngưỡng thì access token bị từ chối, làm mới token bị từ chối (làm mới không tính là hoạt động), cả phiên thu hồi `IDLE_TIMEOUT` + nhật ký `SESSION_IDLE_TIMEOUT` — kể cả khi tab đã đóng / app đã tắt. Màn đăng nhập (web: thông báo; người bán, quản trị: hộp cảnh báo; app: băng "phiên hết hạn") nói lý do. App mở khoá sinh trắc học = xác thực lại (nhật ký `SESSION_REAUTH`, Q58) | IT `SecurityPolicyTests.Me_reports_password_expiry_and_idle_timeout`, `SessionIdleTimeoutTests.*` (4); vitest `idle-end.test.ts` (web, seller, admin); node test `phase15.test.mjs` "ATTT 2.1 / 2.1b (Phase 17 item 35)…" | ✅ |
| 2.2 a, b | Quản lý và thực thi giới hạn địa chỉ mạng quản trị | Tab "Địa chỉ IP quản trị" (`IpRulesPanel`); `AdminIpWhitelistMiddleware`; Nginx `/admin` | IT `SecurityPolicyTests.Admin_ip_whitelist_blocks_other_addresses_and_refuses_to_lock_out_its_author` | ✅ |
| 2.2 b (thứ hai) | Thực thi chính sách phân quyền | `[RequirePermission]`, guard route admin, quyền riêng cấp thêm / loại trừ | IT `CrossAccessTests` (3), `Per_user_grant_and_deny…`; UT `EndpointAuthorisationTests` | ✅ |
| 3.1 | Ghi nhật ký hệ thống | `iam.audit_logs` (ai, khi nào, IP, trước / sau, che trường nhạy cảm), đăng nhập / thất bại / đăng xuất; `/nhat-ky`, `/nhat-ky-he-thong`; giữ ≥ 12 tháng | IT `FoundationTests.Audit_log_search_rejects_inverted_range_and_pages_stably`, `SecurityPolicyTests.Audit_entries_are_kept_at_least_twelve_months`, `OperatorAccessTests.Opening_or_exporting_personal_data_writes_an_audit_row_with_who_what_ip_and_reason`; ảnh `ATTT3.1_admin-nhat-ky_desktop.png` | ✅ |
| 4.1 | Kiểm tra dữ liệu đầu vào | FluentValidation (`ValidationBehavior`), HtmlSanitizer, magic bytes mọi tệp tải lên (`backend/src/ShopHub.Api/Common/UploadedFile.cs`, L221) | UT `UploadEndpointTests.Every_endpoint_taking_a_file_goes_through_the_shared_magic_bytes_check`; IT `MalformedInputTests` | ✅ |
| 4.4 | Bí mật không nằm trong mã nguồn, nhập qua giao diện cấu hình | Tab "Khoá bí mật" (`SecretsPanel`, AES-256-GCM, chỉ hiện 4 ký tự cuối) cho mọi khoá nghiệp vụ: SMS, SMTP, captcha, Client ID Google, VNPay / MoMo / ZaloPay — đọc lúc chạy (`PaymentGatewayKeys`, `KeyedGateway`), không cần triển khai lại; khoá hạ tầng giữ biến môi trường / Kubernetes Secret, giải trình ở `docs/ATTT_CAP_DO_2.md` mục 4.4 (Phase 17 mục 38); gitleaks trong CI `.github/workflows/ci.yml` | IT `MobileSupportTests.A_store_review_number_gets_the_fixed_code_and_no_sms` (đọc khoá từ kho), `BusinessKeysTests` (Client ID Google, khoá VNPay thay ngay); unit `KeyedGatewayTests`; CI gitleaks | ✅ |
| Bổ sung | HTTPS / TLS 1.2+, HSTS, header bảo mật; DLCN (NĐ 13/2023) | `deploy/nginx/security-headers.inc`, `gateway-https.conf` (`ssl_protocols TLSv1.2 TLSv1.3`); CCCD + ngày sinh mã hoá (L222), che SĐT (L223), bản ghi đồng ý | IT `PersonalDataTests.A_birth_date_is_stored_encrypted_and_read_back_as_a_date`, `…Back_office_lists_mask_phone_numbers_unless_the_viewer_may_see_them_in_full`; UT `CodeRuleTests` | ✅ |

## 3.2.4 Hạ tầng máy chủ

Nhà thầu giao **mã triển khai** (Helm, cấu hình giám sát, script sao lưu, runbook); phần **dịch vụ hạ tầng** (cụm K8s
được quản lý, DB-as-a-service, 2 trung tâm dữ liệu) do nhà cung cấp cloud cung cấp và được chứng minh bằng tài liệu
của họ trong HSDT.

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu — phần nhà thầu (mã / tài liệu) | Bằng chứng / phần nhà cung cấp cloud | Trạng thái |
|---|---|---|---|---|
| 3.2.4 a | Vận hành 24/7, 300.000 người mua tháng cao điểm | Profile `values-peak.yaml` (API 6→12, gateway 4→8) / `values-normal.yaml` (API 2→4); k6 `e2e/load/peak.js` đạt 547 req/s, lỗi 0,03 % (PROGRESS Phase 9) | Năng lực cụm theo bảng cấu hình HSMT | ✅ |
| 3.2.4 a | 2 trung tâm dữ liệu (chính + dự phòng), tài liệu chứng minh | DR runbook 9 bước `docs/VAN_HANH.md` §7 (RPO ≤ 15 phút / RTO ≤ 2 giờ đề xuất — Q33), mô hình 2 TTDL `docs/KIEN_TRUC.md` | Hạ tầng 2 TTDL, ISO 27001, tài liệu chứng minh | 🟡 Tài liệu của nhà cung cấp cloud — nhóm E |
| K8s | Giám sát tài nguyên Node / Pod | `deploy/monitoring/` (Prometheus, Grafana dashboard "Tổng quan vận hành", 8 cảnh báo `alerts.yml`), ServiceMonitor trong Helm | metrics-server / giám sát của cụm | ✅ |
| K8s | Tự phục hồi pod / node lỗi | liveness / readiness / startup probe, PDB (`templates/api.yaml`, `gateway.yaml`, `frontends.yaml`) | Tự thay node lỗi | ✅ |
| K8s | Tuỳ chỉnh số node / replica tối thiểu – tối đa; tự mở rộng | HPA `minReplicas` / `maxReplicas` theo profile (CPU + RAM) | Cluster autoscaler theo node group | ✅ |
| K8s | Kết nối Database theo đường private | Chuỗi kết nối qua Secret (`SH_DATABASE_URL`), không công khai DB | VPC / private link | ✅ (phần cloud: nhóm E) |
| K8s | Lịch sử thao tác người dùng trên cụm; node group; nâng cấp K8s trên portal | — | Audit log cụm, node pool, nâng cấp trên portal | 🟡 Tính năng portal của nhà cung cấp — nhóm E |
| Database | Giám sát cảnh báo theo query / connection / transaction | `pg_stat_statements` (check-compat), cảnh báo `DbPoolExhausted`, số đo pool Npgsql | Giám sát DBaaS | ✅ |
| Database | Tuỳ chỉnh tham số DB; tạo user và gán quyền vào schema | `deploy/db/create-ops-user.sql` (user riêng từng kỹ thuật viên), schema theo phân hệ | Giao diện tham số DBaaS | ✅ |
| Database | Backup theo chu kỳ mong muốn | Job `sys.backup` (`JOB.*`, `BACKUP_KEEP_COUNT`), `deploy/scripts/backup-drill.sh`, `restore.sh`; `docs/VAN_HANH.md` §6 | Snapshot + WAL của DBaaS | ✅ |
| Cấu hình | Bảng cấu hình máy chủ tháng cao điểm / các tháng khác | Profile Helm tương ứng | Cung cấp đúng cấu hình | 🟡 Báo giá / hợp đồng hạ tầng — nhóm E |

## 3.2.5 Dịch vụ xác nhận OTP qua SMS (≥ 600.000 tin / 12 tháng)

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| Gói 600.000 tin | Đủ OTP cho toàn bộ người dùng 12 tháng | `SMS.PACKAGE_QUOTA` (600.000), `SMS.PACKAGE_START`; `/giam-sat-sms` hiện số còn lại | IT `SmsMonitorTests.Every_sms_is_logged_with_the_code_masked_and_shows_in_the_monitor` | ✅ |
| a | Tạo tài khoản dịch vụ, cấp API Key / Secret, Brandname, kiểm tra quyền / hạn mức tài khoản | Khoá eSMS / SpeedSMS nhập ở "Khoá bí mật" (mã hoá); hai nhà cung cấp `EsmsSmsSender`, `SpeedSmsSender` | UT `SpeedSmsTests.Sends_a_brandname_sms_with_basic_auth_keeps_the_tranId_and_a_refused_one_throws` | 🟡 Mã sẵn; tài khoản + brandname thật cần ký với nhà cung cấp — nhóm E |
| b | Webhook / callback nhận delivery report | `POST /api/sms/callback/{esms\|speedsms}?token=` (mã bí mật + `SMS.CALLBACK_IPS`) | IT `SmsMonitorTests.Delivery_report_webhook_needs_the_token_and_updates_the_message`; UT `SpeedSmsTests.Delivery_report_status` | ✅ |
| b | Tích hợp REST API gửi OTP theo nghiệp vụ | `OtpService` → outbox → `TrackedSmsSender` (đăng ký, đăng nhập, quên mật khẩu, phiếu quà tặng, kích hoạt) | IT `GiftVoucherTests`, `IdentityTests.Login_with_otp` | ✅ |
| b | Tham số gửi tin: loại tin Brandname, độ ưu tiên, retry, timeout | `SMS.BRANDNAME`, `SMS.SMS_TYPE`, `SMS.REQUEST_TIMEOUT_SECONDS` trên màn Tham số (**L225**); retry `JOB.OUTBOX_MAX_ATTEMPTS`; ưu tiên: OTP đánh thức bộ gửi ngay (`IOutboxSignal.Kick`), không chờ lô | UT `SpeedSmsTests.Brandname_type_and_timeout_set_on_screen_win_over_the_deployment` | ✅ |
| b | Mapping phone, content, client_id, request_id | `sys.sms_messages` (client_id = id của ta gửi làm `RequestId`, request_id = SMSID / tranId) | IT `SmsMonitorTests` | ✅ |
| b | Hạn mức OTP mỗi phút / giờ / ngày | `AUTH.OTP_MAX_PER_DAY` (SĐT), `AUTH.OTP_MAX_PER_IP_HOUR`, `AUTH.OTP_MAX_SYSTEM_PER_MINUTE`, chờ gửi lại | IT `SmsMonitorTests.Otp_daily_limit_per_phone`, `IdentityTests.Otp_resend_has_a_cooldown` | ✅ |
| c | Gửi OTP thực tế đến danh sách số test | — | — | 🟡 Cần tài khoản brandname thật — nhóm E |
| c | Ghi log trạng thái, kiểm thử delivery report | Như mục b | IT `Delivery_report_webhook…` | ✅ |
| c | Mô phỏng lỗi (sai số, nghẽn mạng, quá tải, quá giới hạn) | Nhà cung cấp từ chối → ném lỗi, outbox gửi lại; timeout (L225); hạn mức → từ chối kèm thông báo | UT `SpeedSmsTests` (từ chối, timeout); IT `Otp_daily_limit_per_phone`, `Parallel_otp_guessing_never_exceeds_the_attempt_cap` | ✅ |
| c | Độ trễ OTP ≤ 3–5 giây | Đo `latency_ms` từng tin, tỉ lệ gửi trong 5 giây ở `/giam-sat-sms`; cảnh báo `SmsSlow` | IT `SmsMonitorTests`; k6 p95 OTP 16–22 ms (nhà cung cấp mô phỏng) | 🟡 Độ trễ tới máy thật chỉ đo được với nhà mạng thật — nhóm E |
| c | Stress test 50–200 OTP/giây | k6 `e2e/load/peak.js` kịch bản `otp` (`OTP_RPS` 50 → 200) | PROGRESS Phase 9: 200 OTP/s, p95 22 ms, lỗi 0,07 % | ✅ |
| d | Whitelist IP của sàn TMĐT | Cấu hình phía tài khoản nhà cung cấp SMS; phía ta: IP callback `SMS.CALLBACK_IPS` | — | 🟡 Đăng ký IP sàn ở portal nhà cung cấp — nhóm E |
| d | Chặn request từ IP / region không hợp lệ | `SECURITY.OTP_BLOCKED_IPS`, `SECURITY.OTP_ALLOWED_COUNTRIES` (Q38) | UT `OtpOriginTests` | ✅ |
| d | HTTPS / TLS cho kênh gửi OTP | Gateway TLS 1.2/1.3 + HSTS; gọi nhà cung cấp qua HTTPS | UT `OtpTransportTests.The_public_gateway_speaks_only_tls_1_2_and_1_3_with_hsts`, `Sms_providers_are_called_over_https_by_default` | ✅ |
| d | Captcha khi gửi OTP | `SECURITY.OTP_CAPTCHA_AFTER` (Turnstile / reCAPTCHA). Nhà cung cấp, site key, secret key nhập ở Chính sách bảo mật → **Khoá bí mật** (`CAPTCHA.*`, mã hoá AES-256, không cần triển khai lại; biến `SH_CAPTCHA_*` là dự phòng). Kiểm tra trước mở bán có mục `captcha` (chặn) đỏ khi captcha tắt (Phase 17 mục 36) | IT `SecurityPolicyTests.Sending_an_otp_needs_a_captcha_when_the_policy_asks_for_it`, `CaptchaSettingsTests.The_captcha_typed_on_the_secrets_screen_guards_the_otp_and_turns_the_launch_check_green` | ✅ |
| d | Log giám sát realtime phát hiện bất thường | Mỗi yêu cầu OTP bị từ chối vì vượt hạn mức (số / giờ, số / ngày, IP / giờ, toàn hệ thống) hoặc IP / khu vực bị chặn ghi **nhật ký an ninh** `OTP_ABUSE` (SĐT / email đã che, lý do, IP; một dòng / số / lý do / 10 phút để bot không làm ngập nhật ký); `/giam-sat-sms` **tự cập nhật qua SignalR** (`sms.changed`, gộp 2 giây, chỉ gửi tới phiên có quyền SYS.SMS.STATS / SYS.SMS.VIEW), bảng *Yêu cầu OTP bất thường bị từ chối* 24 giờ qua và **cảnh báo vượt ngưỡng** `SMS.ALERT_OTP_ABUSE_PER_HOUR`, `SMS.ALERT_FAILED_PERCENT`, `SMS.ALERT_PACKAGE_PERCENT` (Phase 17 mục 37); cảnh báo Prometheus `OtpAbuseSuspected`, `OtpSpike`; danh sách SĐT nhận nhiều tin bất thường; log Loki | IT `OtpAbuseMonitorTests.A_refused_otp_burst_is_logged_masked_pushed_to_the_sms_monitor_and_raises_the_alert`, `OtpAbuseMonitorTests.Waiting_out_the_resend_delay_is_not_abuse`; vitest admin `sms-live.test.ts`; `promtool check rules` (PROGRESS Phase 9) | ✅ |
| e | Hỗ trợ Zalo / Email / Hotline, tối ưu API, xử lý sự cố UAT | Cam kết dịch vụ của nhà cung cấp SMS và nhà thầu; quy trình sự cố `docs/VAN_HANH.md` §5 | — | 🟡 Cam kết hợp đồng, không phải mã — nhóm E |

## 3.2.6 Tạo lập dữ liệu ≥ 300.000 tài khoản

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| 3.2.6 | Tạo lập ≥ 300.000 tài khoản trên sàn và app | Admin `/doan-vien/import` `a/MemberImportPage.tsx`: CSV / XLSX ≤ 400.000 dòng, Hangfire, lô 5.000 dòng COPY nhị phân → bảng tạm → merge; tiến độ realtime, tải file lỗi | IT `MemberImportTests.Import_of_300k_members_finishes_within_ten_minutes` (75,6 giây, `SH_PERF_IMPORT=1`); ảnh `Muc8_admin-doan-vien-import_desktop.png` | ✅ |
| 3.2.6 | Đồng bộ tự động, thời gian thực giữa web, app, quản trị | Một CSDL + một API dùng chung cho web, app, admin; cache Redis invalidate khi sửa; giỏ hàng / lịch sử tìm kiếm đồng bộ theo tài khoản; **admin có máy khách SignalR** (Phase 17 mục 40): đơn mới (`admin.orders.placed`, gộp 2 giây kèm số đơn), shop chờ duyệt (`admin.shop.submitted`), OTP bất thường (`sms.changed`) — tự làm mới danh sách và hiện thông báo dẫn tới màn xử lý, chỉ tới người có quyền xem | IT `MobileSupportTests`, `MobileGapsTests` (app dùng cùng API), `AdminLiveFeedTests`, `OtpAbuseMonitorTests`; vitest admin `live-alerts.test.ts` | ✅ |
| 3.2.6 | Không trùng lặp, đủ trường, đúng định dạng và quan hệ | Chuẩn hoá SĐT, kiểm email / CCCD / ngày sinh, trùng trong tệp và với DB (CCCD qua blind index), đơn vị công đoàn phải tồn tại | IT `MemberImportTests.Members_are_imported_in_batches_with_errors_per_row_and_duplicates_rejected`, `A_second_import_waits_for_the_running_one_and_non_csv_content_is_refused`; đo 300.000 tài khoản trên CSDL riêng + kiểm SQL `deploy/db/check-member-import.sql` (trùng, đủ trường, định dạng, quan hệ — 18 mục đều 0): IT `PerfMemberSeedTests` (KB70, 100,4 s) | ✅ |
| 3.2.6 | Bảo mật, mã hoá khi lưu trữ và truyền tải | CCCD, ngày sinh mã hoá AES-GCM; TLS toàn bộ; tài khoản import "Chờ kích hoạt", không mật khẩu, kích hoạt bằng OTP + đồng ý DLCN | IT `PersonalDataTests.A_birth_date_is_stored_encrypted_and_read_back_as_a_date`; Maestro `activate.yaml` (xanh trên Android + iOS, lượt `android-e2e` 48715698548 / `ios-e2e` 48715698672, 11/12/2026) ; như Shopee, đơn đã kết thúc (hoàn thành / huỷ / đã hoàn về) thì shop chỉ thấy SĐT che `0901***567` và địa chỉ tới phường / tỉnh, cả trên màn và tệp Excel (`ShopBuyerPrivacy`); IT `FulfilmentTests.The_shop_sees_the_buyers_phone_and_street_while_the_order_runs_and_masked_once_it_is_over` | 🟡 CCCD / ngày sinh / số tài khoản mã hoá cột; SĐT / email / họ tên / địa chỉ: chốt 14/12/2026 (**Q59**) phương án B — TDE của FEP, bật khi có môi trường FEP (Q9, nhóm E) |

## 3.2.7 Quản trị, vận hành (công cụ cho đội quản trị / CSKH)

| Mục HSMT | Yêu cầu (trích ngắn) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| a | Hướng dẫn sử dụng, kiểm tra dữ liệu, tra cứu số liệu | `docs/HDSD_QuanTri.md`, `HDSD_NguoiBan.md`, `HDSD_NguoiMua.md`; admin Báo cáo (`/bao-cao`, xuất Excel / PDF), Đơn hàng, Đoàn viên | IT `AdminReportTests` | ✅ |
| a | Rà soát, phân tích số liệu bằng truy vấn CSDL | Tài khoản CSDL riêng từng kỹ thuật viên, mọi câu lệnh ghi nhật ký TLĐ xem được (`deploy/db/create-ops-user.sql`, `docs/VAN_HANH.md` §4.1) | UT `DatabaseLogConfigTests` | ✅ Như 3.1 Log (compose đã bật; FEP thật — nhóm E, Q9) |
| a | Hỗ trợ lỗi không vào được ứng dụng (hệ thống, CSDL, đường truyền) | `/health/ready`, Grafana, cảnh báo `ApiDown`, `DbPoolExhausted`; xử lý theo cảnh báo `docs/VAN_HANH.md` §5; `/nhat-ky-he-thong` | `deploy/monitoring/alerts.yml` | ✅ |
| a | Xử lý dữ liệu theo yêu cầu (kiểm tra CSDL từng đối tượng) | Admin tra cứu người dùng / đoàn viên / đơn / phiếu quà tặng; truy cập khẩn cấp có duyệt (`/truy-cap-khan-cap`) | IT `Break_glass_needs_tld_approval…` | ✅ |
| a | Backup database, ứng dụng | Job sao lưu, `deploy/scripts/backup-drill.sh`, `restore.sh`, bucket MinIO; diễn tập hằng tháng | IT `BackupTests` | ✅ |
| a | Xử lý lỗi phần mềm / database; tuning | Việc nền `/viec-nen` (Hangfire), `pg_stat_statements`, dashboard p95; `docs/08-so-loi.md` | — | ✅ |
| a | Giám sát an toàn an ninh hệ thống | Cảnh báo OTP bất thường, IP quản trị bị chặn (`ADMIN_IP_BLOCKED`), nhật ký đăng nhập thất bại, GlitchTip (app) | `docs/ATTT_CAP_DO_2.md` | ✅ |
| b | Hỗ trợ đăng ký, đăng nhập; giải đáp; thao tác đơn hàng | Vai trò `TLD_OPERATOR` / CSKH: hộp thư `/cskh` `a/SupportChatPage.tsx` (chat với người mua, SĐT che), tra cứu đơn `/don-hang`, người dùng, đoàn viên; hotline `SITE.HOTLINE` ở trang trợ giúp | IT `SupportChatTests.Buyer_and_operator_exchange_messages`; ảnh `UC55_admin-cskh_desktop.png` | ✅ |
| b | Làm việc với nhà bán / nhà vận chuyển khi đơn chậm, thất lạc | Đơn hàng cảnh báo (UC27), khiếu nại `/khieu-nai`, tra cứu vận đơn, chat với shop | IT `FulfilmentTests`, `BooksTests` (order-warnings) | ✅ |
| a, b | Nhân sự 06 + 33 cán bộ cao điểm, 01 + 01 các tháng khác | Kế hoạch nhân sự trong HSDT (không thuộc mã) | — | 🟡 Cam kết nhân sự — nhóm E |

## Mục 3 — Tiêu chí 2.2 và 3.2 (ảnh minh hoạ, cam kết demo, kịch bản trình diễn)

> Tệp Mục 3 chưa có trong repo; đối chiếu theo `docs/SPEC.md` mục 13.

| Mục | Yêu cầu (theo SPEC 13) | Đáp ứng ở đâu | Bằng chứng | Trạng thái |
|---|---|---|---|---|
| Ảnh minh hoạ chức năng | Ảnh cho từng UC01–UC64 | `tools/screenshots/capture.cjs` → `screenshots/UCxx_*.png` + `screenshots/INDEX.md` (112 ảnh, 63/63 mã UC; mã UC chỉ ở tên tệp, không hiện trên màn hình); app di động `npm run screenshots:android\| Web: `screenshots/live-20261211/INDEX.md` — 127 ảnh chụp trên `https://bluemarket.bluestar.com.vn` sau triển khai 53d2b52 (11/12/2026), đủ mọi mã UC. App: `screenshots/mobile/INDEX.md` — 38/38 mã, Android + iOS (lượt `android-e2e` 48749374856, `ios-e2e` 48749374844, sau L256) | ✅ (ảnh không commit — `/screenshots/` trong .gitignore; lưu kèm hồ sơ thầu). Shop mẫu "ShopHub Official Store" trên trang demo đã đổi thành "Gian hàng Chợ Tết Công đoàn" (tên, mô tả, tên pháp lý, logo, logo chữ — 11/12/2026) và bộ ảnh web đã chụp lại; seed cục bộ giữ tên cũ (seed tìm shop theo slug, đổi tên trong seed sẽ sinh shop trùng) | ✅ Bộ ảnh web trên trang demo (53d2b52), ảnh app 38/38 mã; các màn Phase 17 chụp lại trên trang demo sau triển khai b4cce27: `node tools/screenshots/phase17.cjs` → `screenshots/phase17-20261214/INDEX.md` (7 ảnh: mục 30, 33, 36, 37, 38, 42, L283 — 14/12/2026). Mục 34 (cảnh báo mật khẩu sắp hết hạn) và 35 (phiên hết vì không hoạt động) không chụp trên trang demo vì phải chờ hạn mật khẩu / 30 phút; có phép thử e2e và vitest |
| Cam kết demo | Hệ thống chạy được để trình diễn | Môi trường demo `https://bluemarket.bluestar.com.vn` (`SITE.MODE = demo`) | Phase 15 F.3 smoke test | ✅ |
| Kịch bản trình diễn | `docs/10-kich-ban-trinh-dien.md` | Kịch bản Chợ Tết 30 phút trên `bluemarket.bluestar.com.vn`: TLĐ phát hành đợt phiếu quà tặng → đoàn viên mua bằng phiếu quà tặng + OTP → cửa hàng xử lý đơn (phiếu xuất tự sinh) → cán bộ công đoàn mua hộ (UC53) → import + kích hoạt tài khoản đoàn viên → ATTT cấp độ 2 → CRM → app di động | Dữ liệu mẫu `UnionDemoSeeder` (cán bộ công đoàn, đoàn viên, đợt phiếu quà tặng) | ✅ |

---

## Chờ chủ đầu tư

Không còn: ba mục dưới đây chốt ngày 14/12/2026 — "làm giống Shopee" (cột cuối là việc đã làm).

| Mục Phase 17 | HSMT | Câu hỏi | Cách đang làm (mặc định) | Việc khi có quyết định |
|---|---|---|---|---|
| 3 | UC04 Thêm shop chi nhánh | **Q56** | Chi nhánh = địa điểm / kho phụ của cùng shop; shop con có trang riêng đi theo UC05 "Shop liên kết" | **Chốt như Shopee:** một shop, nhiều kho / địa điểm lấy hàng — giữ nguyên, không cần code |
| 29 | UC61 Trạng thái khách hàng | **Q57** | Thuộc tính phân loại (lọc, xuất Excel, chọn tập chiến dịch); không tự chặn / cấp quyền | **Chốt như Shopee:** không chặn mua; thêm voucher "Khách hàng mua lại", voucher shop tính khách mới / mua lại theo chính shop |
| 39 | 3.2.6 Mã hoá dữ liệu cá nhân | **Q59** | CCCD, ngày sinh, số tài khoản mã hoá cột AES-256-GCM; SĐT / email / họ tên / địa chỉ dựa vào mã hoá lưu trữ của CSDL (đề xuất B — TDE của FEP, ~1 ngày cấu hình) | **Chốt (B) + che như Shopee:** TDE bật khi có FEP; đơn đã kết thúc thì shop thấy SĐT / địa chỉ đã che |

## Danh sách 🟡 (lý do) và việc chuyển nhóm E

**Phần mềm — đã đóng ở Phase 15 (09/12/2026):**

1. UC44 / UC45 — tách tab "Chờ xác nhận" / "Chờ lấy hàng" (backend `tab=PendingConfirm|AwaitingPickup` + đếm, web, app).
2. UC53 — web nhập tay người nhận hộ (`ProxyReceiverForm.tsx`); đoàn viên thấy nhãn "Đặt hộ bởi …", đơn chỉ xem.
3. UC38 — app di động hiện slider bài viết banner trên trang chủ.
4. UC55 — trang riêng `/trang/chinh-sach-quyen-rieng-tu`.
5. UC08 — ứng dụng seller có `/thong-tin-tai-khoan` (họ tên, ảnh, giới tính, ngày sinh, đổi SĐT / email bằng mã).
6. 3.1 Log / 3.2.7 a — đã có sẵn trong compose (`log_statement=ddl`, `log_connections`…); thêm UT giữ cấu hình.
7. Mục 3 — dữ liệu demo cán bộ công đoàn / đoàn viên / đợt phiếu quà tặng (`UnionDemoSeeder`).

**Phần mềm — đã đóng sau Phase 15:** kịch bản trình diễn `docs/10-kich-ban-trinh-dien.md` viết lại cho Chợ Tết
(phiếu quà tặng + OTP, mua hộ, import, ATTT — 11/12/2026); bộ ảnh web chụp trên trang demo sau triển khai 53d2b52
(`screenshots/live-20261211/INDEX.md`, 127 ảnh, đủ mã UC).

**Phần mềm — còn mở:** không còn. Ảnh các màn Phase 17 chụp trên trang demo ngày 14/12/2026 (`screenshots/phase17-20261214/`); mục 14, 17, 19 chạy lại trên trang demo bằng `e2e/live-p17.spec.cjs` (KB72); lỗi thấy khi chụp đã sửa (L284).

**Nhóm E (phụ thuộc tài khoản / bên ngoài):** SMS brandname thật (3.2.5 a, c gửi số test + độ trễ thật, d whitelist
IP sàn, e hỗ trợ); Fujitsu Enterprise PostgreSQL thật + tham số audit (3.2.2, Q9); tài liệu hạ tầng 2 TTDL / ISO
27001 / tính năng portal K8s và báo giá cấu hình (3.2.4); giấy chứng nhận quyền tác giả (3.1); cam kết nhân sự vận
hành (3.2.7); giải trình React ↔ Angular trong HSDT (3.2.2, Q36).

**Khoảng trống phép thử — đã đóng:** Playwright `d2-coverage.spec.cjs` (sổ sách UC20–UC27, màn CRM UC58–UC64, tin tức
UC36–UC38, trung tâm voucher UC35, tìm theo ảnh UC29), `f2-2-union-proxy.spec.cjs` (mua hộ UC53); IT
`BooksCrmEndpointTests` (sửa / xoá phiếu thu chi, PUT trạng thái / hạng CRM, `GET customers/{id}/vouchers`).
