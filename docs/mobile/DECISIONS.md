# Quyết định kỹ thuật — app di động (SPEC_MOBILE)

Ghi lại chỗ app **khác** bảng thư viện ở SPEC_MOBILE mục 1, và lý do. Mọi mục ngày 09/12/2026 trừ khi ghi khác.

| # | SPEC_MOBILE đề nghị | Đang dùng | Lý do |
|---|---|---|---|
| D1 | Thư mục `/src/mobile` | `mobile/` ở gốc repo | App đã có từ Phase 8 (SPEC chính), CI iOS / script build APK trỏ vào `mobile/`. Cấu trúc bên trong theo mục 2: `src/app` (expo-router), `src/features`, `src/components`, `src/lib`. |
| D2 | Client sinh bằng **orval** từ OpenAPI | Hàm gọi API viết tay theo nhóm (`src/lib/endpoints.ts`, `src/features/*/api.ts`) + kiểu danh mục dùng chung `@web/types` | Web cũng gọi tay (`web/src/api/*.ts`); sinh client chỉ cho mobile sẽ thành hai nguồn sự thật. Kiểu dữ liệu danh mục import thẳng từ web; kiểu giao dịch phản chiếu web. Chuyển sang orval khi web chuyển. |
| D3 | **Zustand** | React Query (dữ liệu server) + context `AuthProvider` + AsyncStorage nhỏ (cài đặt) | Trạng thái phía client rất ít (phiên, cài đặt); giỏ hàng nằm trên server (đồng bộ web). Không cần thêm thư viện. |
| D4 | **react-native-mmkv** | AsyncStorage (cache React Query, cài đặt) + SecureStore (token) | MMKV cần native module ngoài Expo Go; dữ liệu cache nhỏ. Token vẫn chỉ ở SecureStore như mục 6. |
| D5 | **NativeWind**, **lucide-react-native** | `StyleSheet` + bộ component `src/components/ui.tsx`, icon `@expo/vector-icons` (Ionicons) | Giữ nguyên bộ có sẵn, ít phụ thuộc, nhẹ cho máy RAM 2GB. |
| D6 | react-hook-form + zod | State React + kiểm tra phía server (thông báo lỗi tiếng Việt từ FluentValidation); quy tắc mật khẩu lấy từ `GET /api/app/config` | Form trên app ngắn; server là nơi kiểm tra cuối. |
| D7 | **i18next**, chuỗi trong `vi.json` | Chuỗi tiếng Việt viết trực tiếp trong màn hình | Chương trình chỉ phục vụ tiếng Việt; tách i18n toàn bộ là việc lớn không đem lại giá trị cho gói thầu. Ghi Q41 — làm khi có yêu cầu tiếng Anh. |
| D8 | **MSW** / mock server, `EXPO_PUBLIC_USE_MOCK` | Chạy với backend thật (`docker compose up -d`, dữ liệu seed) | Backend đã đủ API; mock dễ lệch với API thật. |
| D9 | **Sentry** | **GlitchTip tự dựng** trên VM 14.225.83.93 (tương thích `@sentry/react-native`), bật qua `EXPO_PUBLIC_SENTRY_DSN` trong `eas.json` (preview / production) | Dữ liệu lỗi ở lại Việt Nam (ATTT, Nghị định 13 — Q42); Sentry tự dựng cần ~8 GB RAM, GlitchTip ~350 MB. Báo cáo không có IP, thông tin người dùng, nội dung yêu cầu; SĐT bị che. |
| D10 | Cloudflare Turnstile trong WebView khi gửi OTP | Chưa nhúng; khi server đòi captcha app hướng dẫn dùng mật khẩu / thử lại / dùng web | Captcha OTP chỉ bật khi một mạng gửi quá ngưỡng (`SECURITY.OTP_CAPTCHA_AFTER`). `react-native-webview` đã cài, `GET /api/app/config` trả `captcha.provider` / `siteKey` để nhúng sau. |
| D11 | SSL pinning, `FLAG_SECURE`, cảnh báo root / jailbreak | Chưa làm | Cần config plugin native riêng (development build). Để Phase M6. |
| D12 | **EAS Update** | Chưa cấu hình kênh | Cần `eas init` (projectId) — làm khi có tài khoản Expo của đơn vị phát hành (Q40). |
| D13 | Định danh `vn.com.bluestar.chotetcongdoan` | Đổi từ `vn.congdoan.chotet` sang đúng SPEC_MOBILE, đọc từ `brand.config.ts` (`BRAND`) | App chưa phát hành nên đổi được; Maestro `appId` đổi theo. |

## Thư viện native đã thêm (cần development build / build mới, không chạy trên Expo Go cũ)

`react-native-webview` (HTML chính sách, tin tức, mô tả sản phẩm), `expo-image-manipulator` (crop / nén ảnh trước khi tải lên),
`@shopify/flash-list` (danh sách dài), `@microsoft/signalr` (JS thuần — chat realtime).
