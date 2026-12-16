// Phase 15: the HSMT gaps closed in the app (UC44 / UC45 tabs …) and vi / en key parity of the locale files
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { ORDER_TABS, COUNTED, tabFromParam } from '../src/features/orders/tabs.ts';
import { bannerPostSlides } from '../src/features/discovery/bannerPosts.ts';
import { t } from './i18n-stub.mjs';
import { carriedVoucher } from '../src/features/orders/carriedVoucher.ts';

const locales = new URL('../src/i18n/locales/', import.meta.url);
const keys = (o, p = '') => Object.entries(o).flatMap(([k, v]) => (v && typeof v === 'object' ? keys(v, `${p}${k}.`) : [`${p}${k}`]));
const load = (lng, f) => JSON.parse(readFileSync(new URL(`${lng}/${f}`, locales), 'utf8'));

test('vi and en locale files have the same keys', () => {
  for (const f of readdirSync(new URL('vi/', locales))) {
    assert.deepEqual(keys(load('en', f)).sort(), keys(load('vi', f)).sort(), f);
  }
});

test('UC44 / UC45: "Chờ xác nhận" and "Chờ lấy hàng" are two tabs with their own badges', () => {
  const tabKeys = ORDER_TABS.map((x) => x.key);
  assert.ok(!tabKeys.includes('Processing'));
  assert.equal(tabKeys.indexOf('AwaitingPickup'), tabKeys.indexOf('PendingConfirm') + 1);
  assert.equal(t(ORDER_TABS.find((x) => x.key === 'PendingConfirm').label), 'Chờ xác nhận');
  assert.equal(t(ORDER_TABS.find((x) => x.key === 'AwaitingPickup').label), 'Chờ lấy hàng');
  assert.equal(COUNTED.PendingConfirm, 'pendingConfirm');
  assert.equal(COUNTED.AwaitingPickup, 'awaitingPickup');
});

test('a ?tab= link opens the matching tab; the old shared tab opens "Chờ xác nhận"', () => {
  assert.equal(tabFromParam('AwaitingPickup'), 'AwaitingPickup');
  assert.equal(tabFromParam('Processing'), 'PendingConfirm');
  assert.equal(tabFromParam('Shipping'), 'Shipping');
  assert.equal(tabFromParam('khong-co'), 'All');
  assert.equal(tabFromParam(undefined), 'All');
});

test('UC38: banner posts become home slides that open the article', () => {
  const slides = bannerPostSlides([
    { id: '1', slug: 'khai-mac-cho-tet-cong-doan-2027', title: 'Khai mạc', coverUrl: 'https://cdn.example/a_600.webp' },
    { id: '2', slug: 'khong-anh', title: 'Không ảnh', coverUrl: null },
  ]);
  assert.deepEqual(slides.map((x) => x.link), ['/tin-tuc/khai-mac-cho-tet-cong-doan-2027', '/tin-tuc/khong-anh']);
  assert.equal(slides[0].imageUrl, 'https://cdn.example/a_600.webp');
  assert.equal(slides[1].imageUrl, '');
  assert.equal(slides[1].title, 'Không ảnh');
  assert.equal(t('discovery.home.bannerPosts'), 'Bài viết banner');
});

test('UC55: the help centre opens the separate privacy page; the screenshot of UC55 quyền riêng tư uses it', () => {
  const help = readFileSync(new URL('../src/app/tro-giup.tsx', import.meta.url), 'utf8');
  assert.match(help, /slug: 'chinh-sach-quyen-rieng-tu', label: 'comms\.help\.guides\.privacy'/);
  const shots = readFileSync(new URL('../e2e/screenshots/buyer.yaml', import.meta.url), 'utf8');
  assert.match(shots, /LINK: "trang\/chinh-sach-quyen-rieng-tu", SHOT: "UC55_chinh-sach-quyen-rieng-tu_7"/);
});

test('L234: a fresh install (no marker) drops a session the keychain kept from the previous install, once', async () => {
  const { dropSessionLeftByPreviousInstall } = await import('../src/lib/installGuard.ts');
  let marker = null;
  let cleared = 0;
  const m = { get: async () => marker, set: async () => { marker = '1'; } };
  const clear = async () => { cleared += 1; };
  assert.equal(await dropSessionLeftByPreviousInstall(m, clear), true);
  assert.equal(cleared, 1);
  assert.equal(await dropSessionLeftByPreviousInstall(m, clear), false);
  assert.equal(cleared, 1);
});

test('L235: iOS blanks secret screens in the app switcher, not with the secure layer that hides them from VoiceOver / XCTest', async () => {
  const { captureProtection } = await import('../src/lib/captureProtection.ts');
  assert.equal(captureProtection('android'), 'block');
  assert.equal(captureProtection('ios'), 'switcher');
});

// Phase 17 item 25 (UC43 "Mua ngay với voucher"): the wallet's code waits for the checkout, which takes it once
test('UC43: a voucher carried from the wallet is handed to the checkout once', () => {
  carriedVoucher.carry({ owner: 'Shop', shopId: 's1', type: 'Amount', code: 'SHOP25' });
  carriedVoucher.carry({ owner: 'Platform', shopId: null, type: 'FreeShipping', code: 'FREESHIP' });
  carriedVoucher.carry({ owner: 'Platform', shopId: null, type: 'Percent', code: 'TET10' });
  assert.equal(carriedVoucher.takeShop('s2'), null);
  assert.equal(carriedVoucher.takeShop('s1'), 'SHOP25');
  assert.equal(carriedVoucher.takeShop('s1'), null);
  assert.deepEqual(carriedVoucher.takeMarket(), { platform: 'TET10', freeship: 'FREESHIP' });
  assert.deepEqual(carriedVoucher.takeMarket(), { platform: null, freeship: null });
});

test('ATTT 1.3c (Phase 17 item 34): the app asks for a new password while it is about to expire', async () => {
  const { passwordExpiryNotice } = await import('../src/features/account/passwordExpiry.ts');
  assert.equal(passwordExpiryNotice(null, t), null);
  assert.equal(passwordExpiryNotice({ daysLeft: 30, shouldWarn: false }, t), null);
  assert.equal(passwordExpiryNotice({ daysLeft: 5, shouldWarn: true }, t), 'Mật khẩu của bạn sẽ hết hạn sau 5 ngày. Vui lòng đổi mật khẩu.');
  assert.equal(passwordExpiryNotice({ daysLeft: 0, shouldWarn: true }, t), 'Mật khẩu của bạn hết hạn hôm nay. Vui lòng đổi mật khẩu.');
  // On the home tab and on the "Tôi" tab
  for (const screen of ['index.tsx', 'toi.tsx']) {
    assert.match(readFileSync(new URL(`../src/app/(tabs)/${screen}`, import.meta.url), 'utf8'), /<PasswordExpiryBanner \/>/, screen);
  }
});

test('ATTT 2.1 (Phase 17 item 35): a biometric unlock tells the server the user re-authenticated', () => {
  const auth = readFileSync(new URL('../src/lib/auth.tsx', import.meta.url), 'utf8');
  const unlock = auth.slice(auth.indexOf('const unlock'), auth.indexOf('const expire'));
  assert.match(unlock, /authenticateAsync[\s\S]*refreshSession\(true\)/);
  assert.match(readFileSync(new URL('../src/lib/api.ts', import.meta.url), 'utf8'), /refreshToken: token, device: DEVICE, reauthenticated/);
});

test('ATTT 2.1b (Phase 17 item 35): a session the server closed for idling shows the "session ended" notice at sign-in', () => {
  const api = readFileSync(new URL('../src/lib/api.ts', import.meta.url), 'utf8');
  assert.match(api, /onSignedOut\?\.\(\(e\.data as \{ reason\?: string \} \| null\)\?\.reason === 'SESSION_IDLE_TIMEOUT'\)/);
  assert.match(readFileSync(new URL('../src/lib/auth.tsx', import.meta.url), 'utf8'), /setSignedOutHandler\(\(idle\) => \{\s*if \(idle\) setExpired\(true\)/);
});

test('L303: an order card offers only what the server allows for its status', async () => {
  const { listActions } = await import('../src/features/orders/listActions.ts');
  // Shipping cannot become Completed directly (OrderStateMachine): no "Đã nhận hàng" until delivered
  assert.deepEqual(listActions('Shipping'), []);
  assert.ok(listActions('Delivered').includes('received'));
  // A review is accepted only once the order is completed
  assert.ok(!listActions('Delivered').includes('review'));
  assert.equal(listActions('Completed')[0], 'review');
  assert.ok(!listActions('Completed').includes('received'));
  assert.deepEqual(listActions('Cancelled'), ['again']);
  assert.deepEqual(listActions('Delivered', true), []);
  for (const s of ['PendingPayment', 'PendingConfirmation', 'ReadyToShip']) assert.deepEqual(listActions(s), ['cancel', 'chat']);
});
