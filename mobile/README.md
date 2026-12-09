# Ứng dụng di động Chợ Tết Công đoàn 2027 (spec 9)

Expo SDK 58 (React Native, TypeScript, Expo Router) cho người mua: toàn bộ phân hệ C qua cùng API với web.

| Màn hình | UC |
|---|---|
| Tab **Trang chủ**: tìm kiếm (từ khoá hot), tìm bằng **ảnh** (camera / thư viện), **quét QR** sản phẩm, danh mục nổi bật, sản phẩm nổi bật, gợi ý | UC28–UC30, UC29 |
| Tab **Danh mục** → sản phẩm theo danh mục | UC28 |
| Tab **Thông báo** (bấm mở đúng màn hình) + **push** (FCM, token thiết bị gửi về `POST /api/notifications/devices`) | 7.5 |
| Tab **Giỏ hàng** (đồng bộ với web — giỏ lưu trên máy chủ) | UC51 |
| Tab **Tôi**: đơn mua, kho voucher, bật/tắt đăng nhập sinh trắc học, đăng xuất | UC41, UC43 |
| Chi tiết sản phẩm: ảnh, giá, chọn phân loại, thêm giỏ, mua ngay, sản phẩm liên quan | UC31, UC32 |
| Thanh toán: địa chỉ, COD / **e-voucher Công đoàn có OTP SMS**, thời gian giao dự kiến, chống đặt trùng (Idempotency-Key) | UC52, 7.1 |
| Đơn mua theo tab, chi tiết + hành trình, huỷ đơn, đã nhận hàng, mua lại | UC44–UC49 |
| Đăng nhập mật khẩu / **OTP SMS**, sau đó **vân tay / Face ID** | UC39 |

- **Deep link**: `chotetcongdoan://product/{id}` (route `src/app/product/[id].tsx`); mã QR in từ UC09 (link web `/san-pham/{id}`) cũng mở được.
- **Mạng yếu**: React Query persist (AsyncStorage) giữ trang chủ / danh mục 24 giờ để mở khi mất mạng; ảnh `expo-image` cache đĩa; ảnh tìm kiếm nén còn ~60% trước khi gửi.
- **Phiên đăng nhập**: refresh token trong SecureStore (Keychain / Keystore), access token chỉ trong bộ nhớ; 401 → tự làm mới một lần.
- **Kiểu dữ liệu dùng chung**: kiểu danh mục / sản phẩm import thẳng từ `web/src/types.ts` (`@web/types`); kiểu giao dịch phản chiếu `web/src/api/*.ts` trong `src/lib/types.ts`.

## Chạy khi phát triển

```bash
cd mobile
npm ci                       # .npmrc: legacy-peer-deps
EXPO_PUBLIC_API_URL=http://10.0.2.2:18000 npx expo start   # 10.0.2.2 = máy chủ dev từ Android emulator
npm run typecheck && npm test
```

## Build APK không cần EAS (Docker)

```bash
docker run --rm -v "$PWD:/src:ro" -v "$PWD/artifacts:/out" -v chotet-apk-gradle:/root/.gradle   -e EXPO_PUBLIC_API_URL=https://<miền API> reactnativecommunity/react-native-android:latest bash /src/mobile/scripts/build-apk-docker.sh
```

Chạy từ gốc repo; ra `artifacts/chotet-congdoan-release.apk` (ký khoá debug — để cài thử). Build trong Linux vì phần native
(CMake / ninja) build trên Windows vượt giới hạn đường dẫn 260 ký tự. Cần ~6 GB RAM trống cho Docker.

Biến tuỳ chọn: `ARCHS=x86_64` (chỉ build cho emulator, nhanh hơn), `GRADLE_XMX=1536m GRADLE_WORKERS=2` (máy ít RAM — kèm
`--memory=3500m`), `ALLOW_CLEARTEXT=1` + `APK_NAME=…-localtest.apk` (bản **chỉ để thử** với stack cục bộ qua http; bản phát hành
giữ https). Chạy thử trên emulator: stack `docker compose up -d` (gateway `127.0.0.1:18000`), API mặc định của bản build là
`http://10.0.2.2:18000` (địa chỉ máy host nhìn từ emulator), `adb install -r <apk>`. Kết quả lần chạy 09/12/2026: `docs/PROGRESS.md` (Phase 8).

## iOS trên Simulator (CI, không cần tài khoản Apple)

Workflow `.github/workflows/ios-e2e.yml` (chạy tay hoặc khi `mobile/**` đổi) build bản Release cho iOS Simulator trên runner macOS
và chạy luồng mua hàng `e2e/maestro/purchase.yaml` (Maestro) với stack dựng ngay trên runner. Chạy flow trên máy có Maestro:
`maestro test -e PHONE=… -e PASSWORD=… -e PRODUCT_ID=… e2e/maestro/purchase.yaml` (Android hoặc iOS).

## Build (EAS)

`eas.json` có 3 profile; mỗi profile đặt `EXPO_PUBLIC_API_URL` (thay tên miền chính thức khi có — TODO-CONFIRM):

```bash
npm i -g eas-cli && eas login
eas init                                  # ghi extra.eas.projectId vào app.json
eas build -p android --profile preview    # APK cài thử nội bộ
eas build -p android --profile production # AAB cho Google Play
eas build -p ios --profile production     # IPA cho App Store (cần Apple Developer Program)
```

Push: tải `google-services.json` (Firebase, package `vn.congdoan.chotet`) và khai báo `android.googleServicesFile` trong `app.json`; iOS: tải khoá APNs lên Firebase. Máy chủ gửi qua FCM (`SH_FCM_SERVICE_ACCOUNT`).

## Phát hành

**Google Play**: tạo ứng dụng trên Play Console (tài khoản tổ chức của TLĐ hoặc đơn vị vận hành) → điền trang thông tin (tên, mô tả, ảnh chụp từ `tools/screenshots`), chính sách quyền riêng tư (URL bài viết chân trang), mục An toàn dữ liệu (số điện thoại, tên, địa chỉ, ảnh camera không lưu) → `eas submit -p android --profile production` lên kênh Kiểm thử nội bộ → Đóng → Sản xuất.

**App Store**: tạo App ID `vn.congdoan.chotet` và ứng dụng trong App Store Connect → `eas submit -p ios --profile production` → TestFlight → điền thông tin, quyền riêng tư, tài khoản demo cho người duyệt (một đoàn viên dữ liệu mẫu) → gửi duyệt.

Mỗi lần phát hành: tăng `version` trong `app.json` (số build tự tăng ở profile production).
