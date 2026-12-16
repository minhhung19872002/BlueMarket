// Test data for the Maestro flows (Phase 15 B2), made through the API of a freshly seeded test stack — no hand-made
// data, no SQL. Prints KEY=VALUE lines (append them to $GITHUB_ENV); progress goes to stderr.
//
//   node mobile/e2e/prepare.mjs                 everything below, once per stack
//   node mobile/e2e/prepare.mjs idle <minutes>  SECURITY.IDLE_TIMEOUT_MINUTES (session.yaml runs with 1)
//   node mobile/e2e/prepare.mjs order <phone> <password>   newest order code of that buyer (ORDER_CODE=…)
//
// In: API_URL (default http://127.0.0.1:18080), E2E_ADMIN_PASSWORD (the seeded `admin`, SH_SEED_ADMIN_PASSWORD),
//     E2E_LOAD_PASSWORD (SH_LOAD_USER_PASSWORD; the stack is seeded with SH_SEED_LOAD_USERS ≥ 5 → 0970000000…04).
// The stack runs in Development with SH_SMS_PROVIDER=simulated: OTPs are read from GET /api/dev/sms, never texted.
//
// Who is who (load users of the seed):
//   0970000000  purchase.yaml (COD)
//   0970000001  GIFT_PHONE    member with an e-gift voucher: gift-voucher.yaml, cancel-refund.yaml, screenshots
//   0970000002  OFFICER_PHONE union officer: proxy.yaml
//   0970000003  MEMBER_PHONE  member of the officer's union with an e-gift voucher (the proxy OTP goes to this number)
//   0970000004  CHAT_PHONE    chat.yaml, session.yaml
// New numbers (099…): REG_PHONE (register.yaml), ACT_PHONE (imported, pending activation: activate.yaml),
// MUST_CHANGE_PHONE (password reset by the admin: forced change in session.yaml).
import { randomInt } from 'node:crypto';

const API = (process.env.API_URL ?? 'http://127.0.0.1:18080').replace(/\/$/, '');
const ADMIN_PASSWORD = process.env.E2E_ADMIN_PASSWORD;
const LOAD_PASSWORD = process.env.E2E_LOAD_PASSWORD;
const log = (...a) => console.error('[prepare]', ...a);
const out = (k, v) => console.log(`${k}=${v}`);

async function call(method, path, { token, body, form, headers } = {}) {
  for (let attempt = 0; ; attempt++) {
    const res = await fetch(`${API}/api${path}`, {
      method,
      headers: {
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
        ...headers,
      },
      body: form ?? (body !== undefined ? JSON.stringify(body) : undefined),
    });
    if (res.status === 429 && attempt < 6) { await sleep(1000 * 2 ** attempt); continue; }
    const text = await res.text();
    const json = text ? JSON.parse(text) : {};
    if (!res.ok) throw new Error(`${method} ${path} → ${res.status}: ${text.slice(0, 400)}`);
    return json.data;
  }
}
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const login = async (identifier, password) => (await call('POST', '/auth/login', { body: { identifier, password } }));
const adminToken = async () => {
  if (!ADMIN_PASSWORD) throw new Error('E2E_ADMIN_PASSWORD is not set');
  return (await login('admin', ADMIN_PASSWORD)).accessToken;
};
const setParameter = (token, key, value) => call('PUT', `/admin/system-parameters/${encodeURIComponent(key)}`, { token, body: { value: String(value), version: null } });
const newPhone = () => `099${String(randomInt(0, 10_000_000)).padStart(7, '0')}`;

async function latestOtp(phone, after) {
  for (let i = 0; i < 60; i++) {
    const items = await call('GET', `/dev/sms?to=${phone}`);
    const sms = items.find((s) => Date.parse(s.createdAt) >= after && /\b\d{6}\b/.test(s.content));
    if (sms) return /\b(\d{6})\b/.exec(sms.content)[1];
    await sleep(500);
  }
  throw new Error(`No OTP for ${phone}`);
}

async function registerViaApi(fullName) {
  const phone = newPhone();
  const password = `Mk${randomInt(100000, 999999)}abc`;
  const after = Date.now() - 2000;
  await call('POST', '/auth/otp/send', { body: { target: phone, purpose: 'Register' } });
  const { ticket } = await call('POST', '/auth/otp/verify', { body: { target: phone, purpose: 'Register', code: await latestOtp(phone, after) } });
  const session = await call('POST', '/auth/register', { body: { target: phone, ticket, password, fullName, acceptTerms: true } });
  return { phone, password, userId: session.user.id };
}

/** An in-stock product that sells (purchasable), with or without variants, cheap enough for the gift voucher. */
async function findProduct(withVariants) {
  for (let page = 1; page <= 10; page++) {
    const result = await call('GET', `/search/products?inStock=true&sort=BestSelling&pageSize=60&page=${page}`);
    for (const card of result.items) {
      const p = await call('GET', `/products/${card.id}`);
      if (!p.purchasable || (p.tiers.length > 0) !== withVariants) continue;
      // Every option buyable, so whichever option the flow picks is in stock; well under the voucher's 5.000.000 ₫
      if (!p.skus.every((s) => s.available > 3 && s.price <= 1_500_000)) continue;
      return p;
    }
    if (page * result.pageSize >= result.totalCount) break;
  }
  throw new Error(`No ${withVariants ? 'variant' : 'single-SKU'} product in stock`);
}

async function prepare() {
  if (!LOAD_PASSWORD) throw new Error('E2E_LOAD_PASSWORD is not set');
  const admin = await adminToken();

  // OTP limits of a production site would refuse a run where every flow asks codes from one IP and a few numbers
  for (const [k, v] of [['AUTH.OTP_MAX_PER_IP_HOUR', 0], ['AUTH.OTP_MAX_PER_HOUR', 200], ['AUTH.OTP_MAX_PER_DAY', 500], ['AUTH.OTP_RESEND_SECONDS', 5]]) {
    await setParameter(admin, k, v);
  }
  log('OTP limits lifted for the test stack');

  // A union organisation (none in the sample seed) with an officer and members
  const orgCode = `E2E${Date.now().toString(36).toUpperCase()}`;
  const orgId = await call('POST', '/admin/union-organizations', {
    token: admin, body: { code: orgCode, name: 'Công đoàn cơ sở Kiểm thử E2E', level: 'Confederation', parentId: null, provinceCode: '01', isActive: true, sortOrder: 0 },
  });
  const wards = await call('GET', '/admin-divisions?parent=01');
  const wardCode = wards[0]?.code ?? null;
  const users = {};
  for (const [role, phone] of [['GIFT', '0970000001'], ['OFFICER', '0970000002'], ['MEMBER', '0970000003'], ['CHAT', '0970000004']]) {
    const s = await login(phone, LOAD_PASSWORD);
    await call('PUT', '/account/union-membership', { token: s.accessToken, body: { unionOrganizationId: orgId, provinceCode: '01', wardCode, memberCode: `E2E-${phone.slice(-3)}` } });
    users[role] = { phone, userId: s.user.id, name: s.user.fullName, token: s.accessToken };
  }
  await call('POST', '/admin/members/verify', { token: admin, body: { userIds: Object.values(users).map((u) => u.userId), approve: true } });
  await call('POST', `/admin/gift/union-officers/${users.OFFICER.userId}?value=true`, { token: admin });
  log(`union ${orgCode}: officer ${users.OFFICER.phone}, members verified`);

  // E-gift vouchers Công đoàn: 5.000.000 ₫, several uses until the balance runs out, every shop
  const now = Date.now();
  const batchId = await call('POST', '/admin/gift/batches', {
    token: admin,
    body: {
      id: null, name: 'Phiếu quà tặng Tết E2E', description: 'Đợt phát hành cho kiểm thử tự động', faceValue: 5_000_000,
      validFrom: new Date(now - 3600_000).toISOString(), validTo: new Date(now + 30 * 86_400_000).toISOString(), multiUse: true, shopIds: [], notifySms: false,
    },
  });
  const issued = await call('POST', `/admin/gift/batches/${batchId}/issue`, {
    token: admin, body: { batchId, target: 'List', identifiers: [users.GIFT.phone, users.MEMBER.phone], organizationIds: null, provinceCode: null },
  });
  if (issued.issued + issued.alreadyHad < 2) throw new Error(`Gift vouchers not issued: ${JSON.stringify(issued)}`);
  const wallet = await call('GET', '/account/gift-vouchers', { token: users.GIFT.token });
  const gift = wallet.items.find((g) => g.usable);
  log(`gift voucher ${gift.id} (${gift.balance})`);

  // A member the union imported, waiting for activation (UC40 / spec 8)
  const actPhone = newPhone();
  const csv = `Họ tên*,Số điện thoại*,Mã đơn vị công đoàn*\nNguyễn Thị Kích Hoạt,${actPhone},${orgCode}\n`;
  const form = new FormData();
  form.append('file', new Blob([csv], { type: 'text/csv' }), 'doan-vien-e2e.csv');
  form.append('sendInvites', 'false');
  const jobId = await call('POST', '/admin/members/import', { token: admin, form });
  for (let i = 0; ; i++) {
    const job = await call('GET', `/admin/members/import/${jobId}`, { token: admin });
    if (job.status === 'Completed' && job.succeeded === 1) break;
    if (job.status === 'Failed' || (job.status === 'Completed' && job.succeeded !== 1) || i > 120) throw new Error(`Import: ${JSON.stringify(job)}`);
    await sleep(1000);
  }
  log(`imported ${actPhone} (pending activation)`);

  // ATTT 1.3a: an account whose password the admin reset → must change it at the next sign-in
  const mustChange = await registerViaApi('Trần Văn Đổi Mật Khẩu');
  const reset = await call('POST', `/admin/users/${mustChange.userId}/reset-password`, { token: admin });

  const single = await findProduct(false);
  const variant = await findProduct(true);
  const posts = await call('GET', '/posts?page=1&pageSize=1');
  log(`products: ${single.id} (single), ${variant.id} (variants)`);

  // UC43 "Mua ngay với voucher" (Phase 17 item 25): a platform voucher of the single product, saved in the buyer's wallet
  const voucherCode = `KHO${Date.now().toString(36).toUpperCase().slice(-6)}`;
  const voucher = await call('POST', '/admin/vouchers', {
    token: admin,
    body: {
      code: voucherCode, name: 'Voucher kho E2E', type: 'Amount', discountValue: 1_000, discountPercentBp: 0, maxDiscount: null, minOrder: 0,
      audience: 'Everyone', categoryIds: [], productIds: [single.id], startAt: new Date(now - 60_000).toISOString(),
      // "Lấy mã" saves only a public voucher (a hidden one is typed at checkout): since d2d4bbf this one was hidden, the claim
      // was a 404 and every Android run stopped here
      endAt: new Date(now + 7 * 86_400_000).toISOString(), totalQuota: 50, perUserLimit: 1, isPublic: true, channel: 'All',
    },
  });
  const buyer = await login('0970000000', LOAD_PASSWORD);
  await call('POST', `/account/vouchers/${voucher.id}/claim`, { token: buyer.accessToken });
  log(`voucher ${voucherCode} in the buyer's wallet`);

  // Phase 17 item 27: a public platform voucher to "Lấy mã" in the voucher hub, and a landing page with a text and a CTA block
  const claimCode = `LAY${Date.now().toString(36).toUpperCase().slice(-6)}`;
  await call('POST', '/admin/vouchers', {
    token: admin,
    body: {
      code: claimCode, name: 'Voucher lấy mã E2E', type: 'Amount', discountValue: 2_000, discountPercentBp: 0, maxDiscount: null, minOrder: 0,
      audience: 'Everyone', categoryIds: [], productIds: [], startAt: new Date(now - 60_000).toISOString(),
      endAt: new Date(now + 7 * 86_400_000).toISOString(), totalQuota: 100, perUserLimit: 1, isPublic: true, channel: 'All',
    },
  });
  const lpSlug = `lp-app-e2e-${Date.now().toString(36)}`;
  const block = (type, extra) => ({ type, title: null, body: null, imageUrl: null, link: null, voucherCodes: null, keyword: null, categoryId: null,
    maxPrice: null, limit: null, ...extra });
  await call('POST', '/admin/marketing/campaigns', {
    token: admin,
    body: {
      id: null, name: 'Trang sự kiện app E2E', slug: lpSlug, frameImageUrl: null, isActive: true,
      startAt: new Date(now - 60_000).toISOString(), endAt: new Date(now + 7 * 86_400_000).toISOString(),
      blocks: [block('Text', { title: 'Gioi thieu', body: 'Cho Tet Cong doan E2E' }), block('Cta', { title: 'Xem voucher Tet', link: '/ma-giam-gia' })],
    },
  });
  log(`voucher ${claimCode} to claim, landing page ${lpSlug}`);

  out('PHONE', '0970000000');
  out('PASSWORD', LOAD_PASSWORD);
  out('GIFT_PHONE', users.GIFT.phone);
  out('GIFT_ID', gift.id);
  out('GIFT_FACE', String(gift.faceValue).replace(/\B(?=(\d{3})+(?!\d))/g, '.'));
  out('OFFICER_PHONE', users.OFFICER.phone);
  out('MEMBER_PHONE', users.MEMBER.phone);
  out('MEMBER_NAME', users.MEMBER.name);
  out('CHAT_PHONE', users.CHAT.phone);
  out('REG_PHONE', newPhone());
  out('ACT_PHONE', actPhone);
  out('MUST_CHANGE_PHONE', mustChange.phone);
  out('MUST_CHANGE_PASSWORD', reset.temporaryPassword);
  out('NEW_PASSWORD', `Doi${randomInt(100000, 999999)}mk`);
  out('PRODUCT_ID', single.id);
  out('VOUCHER_CODE', voucherCode);
  out('CLAIM_CODE', claimCode);
  out('LP_SLUG', lpSlug);
  out('VARIANT_PRODUCT_ID', variant.id);
  // Typed in the search box: Maestro types ASCII only on Android, and the search ignores tones (unaccent)
  const ascii = variant.name.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D');
  out('VARIANT_SEARCH', ascii.replace(/[^A-Za-z0-9 ]+/g, ' ').trim().split(/\s+/).slice(0, 4).join(' '));
  out('SHOP_SLUG', single.shop.slug);
  out('POST_SLUG', posts.items[0]?.slug ?? 'khong-co');
}

const [cmd, ...args] = process.argv.slice(2);
try {
  if (cmd === 'idle') {
    await setParameter(await adminToken(), 'SECURITY.IDLE_TIMEOUT_MINUTES', args[0]);
    log(`SECURITY.IDLE_TIMEOUT_MINUTES = ${args[0]}`);
  } else if (cmd === 'order') {
    const s = await login(args[0], args[1]);
    const orders = await call('GET', '/orders?tab=All&page=1&pageSize=1', { token: s.accessToken });
    out('ORDER_CODE', orders.items[0]?.code ?? '');
  } else {
    await prepare();
  }
} catch (e) {
  log(e.message);
  process.exit(1);
}
