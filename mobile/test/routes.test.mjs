// SPEC_MOBILE 7: every link form (web URL, app link, bare path) → the app screen, through routeFor alone
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { afterSignIn, routeFor } from '../src/lib/format.ts';

const id = '3f2b8c1e-9a4d-4e6f-8b7a-1c2d3e4f5a6b';
const web = 'https://bluemarket.bluestar.com.vn';
const app = 'chotetcongdoan:/';

const cases = {
  '/product/{id}': [
    [`/product/${id}`, `/product/${id}`],
    [`${app}/product/${id}`, `/product/${id}`],
    [`${web}/san-pham/${id}?utm_source=qr`, `/product/${id}`],
    [`/san-pham/${id.toUpperCase()}`, `/product/${id}`],
  ],
  '/shop/{id}': [
    ['/shop/nong-san-viet', '/shop/nong-san-viet'],
    [`${app}/shop/${id}`, `/shop/${id}`],
    [`${web}/shop/nong-san-viet/`, '/shop/nong-san-viet'],
  ],
  '/order/{id}': [
    ['/order/CT27ABC', '/don-hang/CT27ABC'],
    [`${app}/order/CT27ABC`, '/don-hang/CT27ABC'],
    ['/don-hang/CT27ABC', '/don-hang/CT27ABC'],
    [`${web}/tai-khoan/don-mua/CT27ABC?x=1`, '/don-hang/CT27ABC'],
    ['/tai-khoan/don-mua', '/don-hang'],
    ['/order', '/don-hang'],
  ],
  '/voucher/{id}': [
    [`/voucher/${id}`, `/phieu-qua-tang/${id}`],
    [`${app}/voucher/${id}`, `/phieu-qua-tang/${id}`],
    ['/voucher', '/kho-voucher'],
    [`${web}/tai-khoan/voucher?tab=qua-tang`, '/kho-voucher'],
    ['/kho-voucher', '/kho-voucher'],
    ['/ma-giam-gia', '/trung-tam-voucher'],
  ],
  '/news/{slug}': [
    ['/news/khai-mac-cho-tet', '/tin-tuc/khai-mac-cho-tet'],
    [`${app}/news/khai-mac-cho-tet`, '/tin-tuc/khai-mac-cho-tet'],
    [`${web}/tin-tuc/khai-mac-cho-tet#binh-luan`, '/tin-tuc/khai-mac-cho-tet'],
    ['/news', '/tin-tuc'],
    ['/tin-tuc/', '/tin-tuc'],
  ],
  '/lp/{slug}': [
    ['/lp/cho-tet-cong-doan-2027', '/lp/cho-tet-cong-doan-2027'],
    [`${app}/lp/cho-tet-cong-doan-2027`, '/lp/cho-tet-cong-doan-2027'],
    [`${web}/su-kien/cho-tet-cong-doan-2027`, '/lp/cho-tet-cong-doan-2027'],
  ],
  '/flash-sale': [
    ['/flash-sale', '/flash-sale'],
    ['/flash-sale/', '/flash-sale'],
    [`${app}/flash-sale`, '/flash-sale'],
    [`${web}/flash-sale?khung=20h`, '/flash-sale'],
  ],
  '/chat/{conversationId}': [
    [`/chat/${id}`, `/chat/${id}`],
    [`${app}/chat/${id}`, `/chat/${id}`],
    // chat notifications of the server link to the web's /chat?c={conversationId}
    [`/chat?c=${id}`, `/chat/${id}`],
    [`${web}/chat?x=1&c=${id}`, `/chat/${id}`],
    ['/chat', '/chat'],
  ],
  '/trang/{slug}': [
    ['/trang/chinh-sach-bao-mat', '/trang/chinh-sach-bao-mat'],
    [`${app}/trang/chinh-sach-thanh-toan`, '/trang/chinh-sach-thanh-toan'],
    [`${web}/trang/huong-dan-ban-hang`, '/trang/huong-dan-ban-hang'],
    ['/tro-giup/huong-dan-mua-hang', '/trang/huong-dan-mua-hang'],
    ['/tro-giup', '/tro-giup'],
  ],
  'other app screens': [
    ['/yeu-thich', '/yeu-thich'],
    ['/tai-khoan/mua-ho', '/mua-ho'],
  ],
};

for (const [form, rows] of Object.entries(cases)) {
  test(`${form} opens the matching screen`, () => {
    for (const [link, screen] of rows) assert.equal(routeFor(link), screen, link);
  });
}

test('links without an app screen stay null (opened in the browser)', () => {
  for (const link of [null, undefined, '', '/', '/khong-co', `${web}/tai-khoan/vi?topup=1`, 'https://zalo.me/123', 'tel:19001234', `${app}/`]) {
    assert.equal(routeFor(link), null, String(link));
  }
});

// L256: signing in goes back to where the member was, never to another sign-in form (register / activate / forgot)
test('signing in returns to the screen that asked for it', () => {
  assert.equal(afterSignIn('product/[id]'), 'back');
  assert.equal(afterSignIn('thanh-toan'), 'back');
  assert.equal(afterSignIn('(tabs)'), 'back');
});

test('signing in never lands on another account entry form, nor nowhere', () => {
  for (const prev of ['tai-khoan/quen-mat-khau', 'tai-khoan/dang-ky', 'tai-khoan/kich-hoat', 'dang-nhap', undefined]) {
    assert.equal(afterSignIn(prev), 'home', String(prev));
  }
});
