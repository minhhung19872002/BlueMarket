// SPEC_MOBILE 9: chụp ảnh minh hoạ app theo mã UC rồi sinh screenshots/mobile/INDEX.md.
//   npm run screenshots:android   (emulator / máy Android đang mở, app đã cài)
//   npm run screenshots:ios       (iOS Simulator đang mở, app đã cài)
// Dữ liệu seed qua biến môi trường: SHOT_PHONE, SHOT_PASSWORD, SHOT_PRODUCT_ID, SHOT_SHOP_SLUG, SHOT_ORDER_CODE, SHOT_POST_SLUG.
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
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
  UC59: 'Chương trình Flash Sale', UC64: 'Landing page', ATTT: 'An toàn thông tin (đăng nhập, đồng ý DLCN, sinh trắc học)',
  M02: 'Giới thiệu lần đầu', M65: 'Thông báo',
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
  // takeScreenshot writes next to the working directory
  const run = spawnSync('maestro', args, { cwd: out, stdio: 'inherit', shell: process.platform === 'win32' });
  if (run.status !== 0) console.error(`maestro exited with ${run.status}; INDEX is still written from the shots taken`);
}

// INDEX.md: Mã UC | Tên chức năng | Ảnh Android | Ảnh iOS
const shots = (p) => (existsSync(join(outRoot, p)) ? readdirSync(join(outRoot, p)).filter((f) => f.endsWith('.png')).sort() : []);
const byCode = (files) => files.reduce((m, f) => m.set(f.split('_')[0], [...(m.get(f.split('_')[0]) ?? []), f]), new Map());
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
if (missing.length) lines.push('', `Chưa có ảnh: ${missing.join(', ')}`);
mkdirSync(outRoot, { recursive: true });
writeFileSync(join(outRoot, 'INDEX.md'), lines.join('\n') + '\n');
console.log(`INDEX.md: ${codes.length - missing.length}/${codes.length} mã có ảnh`);
