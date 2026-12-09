// node --test test/  (Node ≥ 22.18 strips the TypeScript types itself)
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { formatDateTime, formatPrice, productIdFromQr, routeFor, timeLeft } from '../src/lib/format.ts';

const id = '3f2b8c1e-9a4d-4e6f-8b7a-1c2d3e4f5a6b';

test('prices are VND with dots', () => {
  assert.equal(formatPrice(1250000), '1.250.000₫');
});

test('dates are dd/MM/yyyy HH:mm in Vietnam time', () => {
  assert.equal(formatDateTime('2027-01-20T17:30:00Z'), '21/01/2027 00:30');
});

test('a product QR is the app link or the web link', () => {
  assert.equal(productIdFromQr(`chotetcongdoan://product/${id}`), id);
  assert.equal(productIdFromQr(`https://chotet.example/san-pham/${id.toUpperCase()}?utm=qr`), id);
  assert.equal(productIdFromQr('https://example.com/khong-phai'), null);
});

test('notification links open the matching screen', () => {
  assert.equal(routeFor(`/san-pham/${id}`), `/product/${id}`);
  assert.equal(routeFor('/don-hang/CT27ABC'), '/don-hang/CT27ABC');
  assert.equal(routeFor('https://chotet.example/tai-khoan/don-mua/CT27ABC?x=1'), '/don-hang/CT27ABC');
  assert.equal(routeFor('/lp/tet'), '/lp/tet');
  assert.equal(routeFor('/su-kien/tet'), '/lp/tet');
  assert.equal(routeFor('/tin-tuc/bai-viet-1'), '/tin-tuc/bai-viet-1');
  assert.equal(routeFor('/ma-giam-gia'), '/trung-tam-voucher');
  assert.equal(routeFor('/flash-sale/'), '/flash-sale');
  assert.equal(routeFor('/khong-co'), null);
});

test('time left counts down', () => {
  const now = Date.parse('2027-01-01T00:00:00Z');
  assert.equal(timeLeft('2027-01-03T03:00:00Z', now), 'còn 2 ngày 3 giờ');
  assert.equal(timeLeft('2026-12-31T00:00:00Z', now), null);
});
