// k6 — peak-month load model of spec 2.5: 300.000 buyers in the month, ~5.000 concurrent users,
// 500 read requests/s on the API and 50–200 OTP/s. Six journeys run side by side as open-model scenarios
// (arrival rates, not looping users, so a slow server cannot hide behind fewer requests):
//   • browse   — home (banners, featured, top categories), search, product detail      → READ_RPS  (default 500/s)
//   • cart     — signed-in buyer adds a SKU to the cart                                  → CART_RPS  (default 20/s)
//   • checkout — quote + COD order with an Idempotency-Key                               → ORDER_RPS (default 5/s)
//   • otp      — POST /api/auth/otp/send for fresh numbers (FakeSmsProvider / simulated) → OTP_RPS   (default 50/s, try 200)
// Pass: http_req_failed < 1 %, read p95 < 500 ms, cart p95 < 800 ms, order p95 < 3 s, OTP p95 < 1 s
// (OTP 409/429 = a limit doing its job, counted as expected).
//
// Run from inside the stack network (one k6 IP must not trip the per-IP limits meant for production):
//   docker run --rm --network shophub_default -v "$PWD/e2e/load:/scripts" -e BASE_URL=http://api:8080 \
//     -e LOAD_PASSWORD=... -e USERS=200 -e DURATION=10m grafana/k6 run /scripts/peak.js
// API started with SH_SEED_LOAD_USERS>=USERS, SH_LOAD_USER_PASSWORD, SH_RATE_LIMIT_AUTH=100000,
// SH_RATE_LIMIT_GLOBAL=1000000, SH_SMS_PROVIDER=simulated and the captcha switched off in Chính sách bảo mật.
// Measure with the production cache (SH_OUTPUT_CACHE_SECONDS=30; the dev compose default 0 makes Postgres the bottleneck)
// and through the gateway (BASE_URL=http://nginx:80) when the API is scaled, keeping replicas × SH_DB_MAX_POOL < max_connections.
// Result 09/12/2026, 2 API replicas: 547 req/s at the default rates, every threshold met (docs/PROGRESS.md).
// Scale the API (docker compose --scale api=N or the "cao điểm" Helm profile) and watch the Grafana board.
import http from 'k6/http';
import { check, fail } from 'k6';
import { Trend } from 'k6/metrics';

const BASE = __ENV.BASE_URL || 'http://localhost:18000';
const PASSWORD = __ENV.LOAD_PASSWORD;
const USERS = Number(__ENV.USERS || 200);
const DURATION = __ENV.DURATION || '5m';
const rate = (name, dflt) => Number(__ENV[name] || dflt);

const tRead = new Trend('t_read', true);
const tCart = new Trend('t_cart', true);
const tOrder = new Trend('t_order', true);
const tOtp = new Trend('t_otp', true);

const open = (exec, perSecond, maxVUs) => ({
  executor: 'constant-arrival-rate', exec, rate: perSecond, timeUnit: '1s', duration: DURATION,
  preAllocatedVUs: Math.max(10, Math.ceil(perSecond / 2)), maxVUs,
});

export const options = {
  setupTimeout: '15m',
  scenarios: {
    browse: open('browse', rate('READ_RPS', 500) / 5, 2000), // one iteration = 5 read requests
    cart: open('cart', rate('CART_RPS', 20), 500),
    checkout: open('checkout', rate('ORDER_RPS', 5), 500),
    otp: open('otp', rate('OTP_RPS', 50), 1000),
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    t_read: ['p(95)<500'],
    t_cart: ['p(95)<800'],
    t_order: ['p(95)<3000'],
    t_otp: ['p(95)<1000'],
    checks: ['rate>0.99'],
  },
};

const json = { 'Content-Type': 'application/json' };
const authed = (token, extra = {}) => ({ headers: { ...json, Authorization: `Bearer ${token}`, ...extra } });
const pick = (a) => a[Math.floor(Math.random() * a.length)];
const WORDS = ['banh chung', 'gio lua', 'mut tet', 'tra', 'ruou vang', 'hat dieu', 'keo', 'ao dai', 'gao', 'nuoc mam', 'cafe', 'banh quy'];

export function setup() {
  if (!PASSWORD) fail('LOAD_PASSWORD is required');
  const items = http.get(`${BASE}/api/search/products?pageSize=100&sort=BestSelling`).json('data.items') || [];
  if (items.length === 0) fail('Empty catalogue: seed products first');
  const skus = [];
  for (const it of items.slice(0, 40)) {
    const p = http.get(`${BASE}/api/products/${it.id}`).json('data');
    for (const s of (p && p.skus) || []) if (s.available > 1000) skus.push(s.id);
  }
  if (skus.length === 0) fail('No SKU with stock > 1000 (the perf seed gives large stock)');
  const tokens = [];
  for (let i = 0; i < USERS; i += 20) {
    const batch = http.batch(Array.from({ length: Math.min(20, USERS - i) }, (_, k) => ['POST', `${BASE}/api/auth/login`,
      JSON.stringify({ identifier: `0970${String(i + k).padStart(6, '0')}`, password: PASSWORD }), { headers: json, tags: { name: 'login' } }]));
    for (const r of batch) if (r.status === 200) tokens.push(r.json('data.accessToken'));
  }
  if (tokens.length < USERS) fail(`Only ${tokens.length}/${USERS} load buyers could sign in`);
  return { ids: items.map((i) => i.id), skus, tokens };
}

const timed = (trend, res) => { trend.add(res.timings.duration); return res; };

export function browse(data) {
  const reads = http.batch([
    ['GET', `${BASE}/api/home/banners`, null, { tags: { name: 'home' } }],
    ['GET', `${BASE}/api/home/featured`, null, { tags: { name: 'home' } }],
    ['GET', `${BASE}/api/home/top-categories`, null, { tags: { name: 'home' } }],
    ['GET', `${BASE}/api/search/products?q=${encodeURIComponent(pick(WORDS))}`, null, { tags: { name: 'search' } }],
    ['GET', `${BASE}/api/products/${pick(data.ids)}`, null, { tags: { name: 'product' } }],
  ]);
  for (const r of reads) {
    timed(tRead, r);
    check(r, { 'read 200': (x) => x.status === 200 });
  }
}

export function cart(data) {
  const token = pick(data.tokens);
  const r = timed(tCart, http.post(`${BASE}/api/cart/items`, JSON.stringify({ skuId: pick(data.skus), quantity: 1 }), { ...authed(token), tags: { name: 'cart' } }));
  check(r, { 'cart 200': (x) => x.status === 200 });
}

export function checkout(data) {
  const token = pick(data.tokens);
  http.post(`${BASE}/api/cart/items`, JSON.stringify({ skuId: pick(data.skus), quantity: 1 }), { ...authed(token), tags: { name: 'cart' } });
  const request = { addressId: null, shops: [], platformVoucherCode: null, freeshipVoucherCode: null, useCoins: false, paymentMethod: 'Cod' };
  const quote = http.post(`${BASE}/api/checkout/quote`, JSON.stringify(request), { ...authed(token), tags: { name: 'quote' } });
  // Two iterations can share a buyer: the other one may just have emptied the cart (409) — not a server fault
  if (!check(quote, { 'quote ok': (x) => x.status === 200 || x.status === 409 }) || quote.status !== 200) return;
  const q = quote.json('data');
  const body = {
    checkout: { ...request, shops: q.shops.map((s) => ({ shopId: s.shopId, carrierCode: s.carrierCode, voucherCode: null, note: null })) },
    expectedGrandTotal: q.grandTotal,
  };
  const r = timed(tOrder, http.post(`${BASE}/api/checkout`, JSON.stringify(body),
    { ...authed(token, { 'Idempotency-Key': `k6-peak-${__VU}-${__ITER}-${Date.now()}` }), tags: { name: 'place' } }));
  check(r, { 'order placed or refused': (x) => x.status === 200 || x.status === 409 });
}

export function otp() {
  // Fresh numbers outside the load-buyer range: 0981xxxxxx
  const phone = `0981${String(Math.floor(Math.random() * 1e6)).padStart(6, '0')}`;
  const r = timed(tOtp, http.post(`${BASE}/api/auth/otp/send`, JSON.stringify({ target: phone, purpose: 'Register' }),
    { headers: json, tags: { name: 'otp' }, responseCallback: http.expectedStatuses(200, 409, 429) }));
  check(r, { 'otp sent or limited': (x) => x.status === 200 || x.status === 409 || x.status === 429 });
}
