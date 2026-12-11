// SPEC_MOBILE 9: chụp ảnh minh hoạ app theo mã UC rồi sinh screenshots/mobile/INDEX.md.
//   npm run screenshots:android   (emulator / máy Android đang mở, app đã cài)
//   npm run screenshots:ios       (iOS Simulator đang mở, app đã cài)
// Dữ liệu seed qua biến môi trường: SHOT_PHONE, SHOT_PASSWORD, SHOT_PRODUCT_ID, SHOT_SHOP_SLUG, SHOT_ORDER_CODE, SHOT_POST_SLUG.
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '..', '..');
const platform = process.argv[2];
if (platform !== 'android' && platform !== 'ios' && platform !== 'index') {
  console.error('Usage: node scripts/screenshots.mjs android|ios|index');
  process.exit(2);
}

// Tên chức năng đúng như bảng use-case của HSMT (phân hệ C) + các màn ATTT
const UC_NAMES = {
  UC28: 'Danh mục hàng hoá', UC29: 'Tìm kiếm hàng hoá', UC30: 'Sản phẩm nổi bật', UC31: 'Sản phẩm hàng hoá',
  UC32: 'Sản phẩm liên quan', UC33: 'Sản phẩm khác', UC34: 'Trang shop', UC35: 'Voucher', UC36: 'Tin tức',
  UC37: 'Bài viết nổi bật', UC38: 'Bài viết banner', UC39: 'Truy cập hệ thống', UC40: 'Đăng ký tài khoản',
  UC41: 'Thông tin tài khoản', UC42: 'Quản lý địa chỉ', UC43: 'Kho voucher', UC44: 'Đơn hàng chờ xác nhận',
  UC45: 'Đơn hàng chờ lấy hàng', UC46: 'Đơn hàng đang giao', UC47: 'Đơn hàng đã giao', UC48: 'Đơn hàng đã huỷ',
  UC49: 'Đơn hàng trả hàng', UC50: 'Sản phẩm yêu thích', UC51: 'Giỏ hàng', UC52: 'Mua hàng',
  UC53: 'Mua hàng hộ, nhận hàng hộ', UC54: 'Giới thiệu', UC55: 'Chăm sóc khách hàng', UC56: 'Liên hệ',
  UC59: 'Chương trình Flash Sale', UC64: 'Landing page',
  // ATTT cấp độ 2 screens: one row each (files ATTT_<screen>_<step>.png)
  'ATTT_dang-nhap-otp': 'ATTT – Đăng nhập bằng OTP SMS', 'ATTT_doi-mat-khau-bat-buoc': 'ATTT 1.3a – Bắt đổi mật khẩu mặc định',
  'ATTT_het-thoi-gian-phien': 'ATTT 2.1 – Hết thời gian phiên, đăng nhập lại',
  'ATTT_dong-y-xu-ly-du-lieu-ca-nhan': 'Đồng ý xử lý dữ liệu cá nhân (NĐ 13/2023)', 'ATTT_cai-dat-sinh-trac-hoc': 'Đăng nhập sinh trắc học',
  M02: 'Giới thiệu lần đầu', M65: 'Thông báo',
};

// Why a screen may have no picture (written under the table when its code is missing)
const MISSING_REASON = {
  'ATTT_dong-y-xu-ly-du-lieu-ca-nhan': 'màn chỉ hiện với tài khoản chưa đồng ý phiên bản chính sách hiện hành (chụp trong purchase.yaml / buyer.yaml khi gặp)',
};

const outRoot = join(root, 'screenshots', 'mobile');

if (platform !== 'index') {
  const out = join(outRoot, platform);
  mkdirSync(out, { recursive: true });
  const env = (name, key) => ['-e', `${name}=${process.env[key] ?? ''}`];
  const args = [
    '--platform', platform, 'test',
    ...env('PHONE', 'SHOT_PHONE'), ...env('PASSWORD', 'SHOT_PASSWORD'), ...env('PRODUCT_ID', 'SHOT_PRODUCT_ID'),
    ...env('SHOP_SLUG', 'SHOT_SHOP_SLUG'), ...env('ORDER_CODE', 'SHOT_ORDER_CODE'), ...env('POST_SLUG', 'SHOT_POST_SLUG'),
    join(here, '..', 'e2e', 'screenshots', 'buyer.yaml'),
  ];
  const started = Date.now();
  const run = spawnSync('maestro', args, { cwd: out, stdio: 'inherit', shell: process.platform === 'win32' });
  // L256: Maestro now saves takeScreenshot under ~/.maestro/tests/<run>/<flow>/takeScreenshot, not in the working
  // directory: bring this run's shots into the set
  for (const shot of maestroShots(started)) copyFileSync(shot, join(out, basename(shot)));
  if (run.status !== 0) {
    console.error(`maestro exited with ${run.status}; INDEX is still written from the shots taken`);
    process.exitCode = 1;
  }
}

// The takeScreenshot files of the Maestro runs that started after `since`
function maestroShots(since, base = join(homedir(), '.maestro', 'tests')) {
  if (!existsSync(base)) return [];
  return readdirSync(base).map((d) => join(base, d)).filter((d) => statSync(d).mtimeMs >= since - 1000)
    .flatMap((run) => readdirSync(run).map((flow) => join(run, flow, 'takeScreenshot')))
    .filter((d) => existsSync(d))
    .flatMap((d) => readdirSync(d).filter((f) => f.endsWith('.png')).map((f) => join(d, f)));
}

// INDEX.md: Mã UC | Tên chức năng | Ảnh Android | Ảnh iOS
const shots = (p) => (existsSync(join(outRoot, p)) ? readdirSync(join(outRoot, p)).filter((f) => f.endsWith('.png')).sort() : []);
const codeOf = (f) => (f.startsWith('ATTT_') ? f.split('_').slice(0, 2).join('_') : f.split('_')[0]);
const byCode = (files) => files.reduce((m, f) => m.set(codeOf(f), [...(m.get(codeOf(f)) ?? []), f]), new Map());
const android = byCode(shots('android'));
const ios = byCode(shots('ios'));
const links = (p, files) => (files ?? []).map((f) => `[${f.replace(/\.png$/, '')}](${p}/${f})`).join('<br>') || '—';
const codes = Object.keys(UC_NAMES);
const lines = [
  '# Ảnh minh hoạ app di động theo mã UC',
  '',
  `Sinh bởi \`mobile/scripts/screenshots.mjs\` lúc ${new Date().toISOString()}.`,
  '',
  '| Mã UC | Tên chức năng (theo HSMT) | Ảnh Android | Ảnh iOS |',
  '|---|---|---|---|',
  ...codes.map((c) => `| ${c} | ${UC_NAMES[c]} | ${links('android', android.get(c))} | ${links('ios', ios.get(c))} |`),
];
const missing = codes.filter((c) => !android.has(c) && !ios.has(c));
if (missing.length) {
  lines.push('', '## Chưa có ảnh', '', ...missing.map((c) => `- ${c} (${UC_NAMES[c]}): ${MISSING_REASON[c] ?? 'luồng chụp chưa tới được màn này ở lần chạy này — xem log Maestro'}`));
}
lines.push('', 'Ghi chú: trên Android, màn có mã OTP hoặc mã phiếu quà tặng bật FLAG_SECURE (chống chụp màn hình, D11) nên ảnh các màn đó có thể đen; ảnh iOS của cùng màn vẫn đọc được.');
mkdirSync(outRoot, { recursive: true });
writeFileSync(join(outRoot, 'INDEX.md'), lines.join('\n') + '\n');
console.log(`INDEX.md: ${codes.length - missing.length}/${codes.length} mã có ảnh`);
