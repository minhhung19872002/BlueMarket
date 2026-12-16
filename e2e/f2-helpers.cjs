// Shared helpers of the Phase 15 F.2 business regression specs (f2-*.spec.cjs): union organisations, members, member
// import, gift voucher batches, gift checkout with OTP, the simulated carrier and system parameters. Everything goes
// through the public / admin APIs of the running stack — no SQL, no manual data.
const { expect } = require('@playwright/test');
const fs = require('fs');
const path = require('path');
const { BASE, newPhone, apiAs, apiLogin, registerViaApi, addAddressViaApi } = require('./helpers.cjs');

const ADMIN_USER = process.env.SH_E2E_ADMIN_USER;
const ADMIN_PASSWORD = process.env.SH_E2E_ADMIN_PASSWORD;
const HAS_ADMIN = !!(ADMIN_USER && ADMIN_PASSWORD);
const SAMPLE_PNG = path.join(__dirname, 'fixtures', 'sample.png');
const OTP_HEADERS = process.env.SH_E2E_OTP_KEY ? { 'X-E2E-Key': process.env.SH_E2E_OTP_KEY } : {};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const runId = () => `${Date.now().toString(36)}${require('node:crypto').randomInt(0, 1296).toString(36)}`.toUpperCase();

const adminLogin = (request) => apiLogin(request, ADMIN_USER, ADMIN_PASSWORD);

/** Today in Vietnam (yyyy-MM-dd): the gift reports and settlements count days in Asia/Ho_Chi_Minh. */
const vnToday = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date());

// ---------- simulated SMS inbox ----------

/** Newest text of the simulated SMS inbox for a phone (null when none). */
async function newestSms(request, phone) {
  const res = await request.get(`${BASE}/api/dev/sms?to=${phone}`, { headers: OTP_HEADERS });
  if (!res.ok()) return null;
  const body = await res.json();
  const first = body.data?.[0];
  return first ? `${first.createdAt}|${first.content}` : null;
}

/** The OTP of the first SMS that arrives after `before` (the inbox may already hold an older code for that phone). */
async function nextOtp(request, phone, before) {
  for (let i = 0; i < 60; i++) {
    const res = await request.get(`${BASE}/api/dev/sms?to=${phone}`, { headers: OTP_HEADERS });
    if (res.ok()) {
      const first = (await res.json()).data?.[0];
      const key = first ? `${first.createdAt}|${first.content}` : null;
      const code = first?.content?.match(/\b\d{6}\b/);
      if (key && key !== before && code) return code[0];
    }
    await sleep(500);
  }
  throw new Error(`Không nhận được OTP mới cho ${phone}`);
}

/**
 * Waits out the OTP resend cooldown of a phone (AUTH.OTP_RESEND_SECONDS, 60 s by default). The cooldown counts every
 * code sent to the number whatever its purpose, so a code asked right after the registration / activation code would
 * be refused with OTP_COOLDOWN (a real member does not pay within a minute of signing up; the scenario does).
 */
async function waitOtpCooldown(request, phone, seconds = 61) {
  const res = await request.get(`${BASE}/api/dev/sms?to=${phone}`, { headers: OTP_HEADERS });
  const last = res.ok() ? (await res.json()).data?.[0] : null;
  if (!last) return;
  // Counted on the server's clock: a runner whose clock runs a few seconds ahead waited too little and got OTP_COOLDOWN
  const serverNow = Date.parse(res.headers()['date'] ?? '') || Date.now();
  const wait = Date.parse(last.createdAt) + seconds * 1000 - serverNow + 1000;
  if (wait > 0) await sleep(wait);
}

// ---------- system parameters ----------

async function getParam(request, admin, key) {
  // Every group: a key's prefix is not always its group (GIFT.* parameters sit in MARKETING)
  const params = await apiAs(request, admin.accessToken, 'GET', '/admin/system-parameters');
  const param = params.find((p) => p.key === key);
  if (!param) throw new Error(`Không có tham số ${key}`);
  return param;
}

async function setParam(request, admin, key, value) {
  const current = await getParam(request, admin, key);
  return apiAs(request, admin.accessToken, 'PUT', `/admin/system-parameters/${key}`, { value: String(value), version: current.version });
}

/** Runs fn with a system parameter set to value, then puts the old value back whatever happens. */
async function withParam(request, admin, key, value, fn) {
  const before = await getParam(request, admin, key);
  await setParam(request, admin, key, value);
  try {
    return await fn();
  } finally {
    await setParam(request, admin, key, before.value);
  }
}

// ---------- union organisations and members ----------

let hanoiCode;
async function hanoi(request) {
  if (!hanoiCode) {
    const list = (await (await request.get(`${BASE}/api/admin-divisions`)).json()).data;
    hanoiCode = list.find((d) => d.name === 'Thành phố Hà Nội').code;
  }
  return hanoiCode;
}

/** A fresh confederation → grassroots pair, so the scenario's members (and an officer's scope) are its own. */
async function unionOrgs(request, admin) {
  const id = runId();
  const provinceCode = await hanoi(request);
  const rootId = await apiAs(request, admin.accessToken, 'POST', '/admin/union-organizations', {
    code: `E2E-TLD-${id}`, name: `Công đoàn thử E2E ${id}`, level: 'Confederation', parentId: null, provinceCode, isActive: true, sortOrder: 0,
  });
  const code = `E2E-CS-${id}`;
  const orgId = await apiAs(request, admin.accessToken, 'POST', '/admin/union-organizations', {
    code, name: `Công đoàn cơ sở thử E2E ${id}`, level: 'Grassroots', parentId: rootId, provinceCode, isActive: true, sortOrder: 0,
  });
  return { rootId, orgId, code: code.toUpperCase(), provinceCode };
}

/** A self-registered account joined to the union organisation and verified by the platform (eligible for gift vouchers). */
async function memberOf(request, admin, org, fullName, { address = true } = {}) {
  const account = await registerViaApi(request, fullName);
  const login = await apiLogin(request, account.phone, account.password);
  await apiAs(request, login.accessToken, 'PUT', '/account/union-membership',
    { unionOrganizationId: org.orgId, provinceCode: null, wardCode: null, memberCode: null });
  await apiAs(request, admin.accessToken, 'POST', '/admin/members/verify', { userIds: [login.user.id], approve: true, reason: null });
  if (address) await addAddressViaApi(request, account);
  return { ...account, userId: login.user.id, token: login.accessToken };
}

const IMPORT_HEADER = ['Họ tên*', 'Số điện thoại*', 'Email', 'CCCD', 'Ngày sinh', 'Giới tính', 'Mã đơn vị công đoàn*', 'Mã tỉnh', 'Mã xã', 'Mã đoàn viên', 'Dân tộc'];
const csvLine = (cells) => cells.map((c) => `"${String(c ?? '').replace(/"/g, '""')}"`).join(',');

/** CSV of the member import template from rows of { fullName, phone, email?, idCard?, birthDate?, orgCode } */
const importCsv = (rows) => '﻿' + [csvLine(IMPORT_HEADER), ...rows.map((r) => csvLine(
  [r.fullName, r.phone, r.email ?? '', r.idCard ?? '', r.birthDate ?? '', '', r.orgCode, '', '', '', '']))].join('\r\n') + '\r\n';

/** Uploads a member import file and waits for the background job to finish; returns the final job. */
async function runImport(request, admin, csv, fileName = 'doan-vien-e2e.csv', timeoutMs = 180_000) {
  let jobId;
  // One import at a time (409 IMPORT_RUNNING): wait for another spec's job to finish
  for (let i = 0; i < 60 && !jobId; i++) {
    const res = await request.post(`${BASE}/api/admin/members/import`, {
      headers: { Authorization: `Bearer ${admin.accessToken}` },
      multipart: { file: { name: fileName, mimeType: 'text/csv', buffer: Buffer.from(csv, 'utf8') }, sendInvites: 'false' },
    });
    if (res.ok()) jobId = (await res.json()).data;
    else if (res.status() === 409 && (await res.text()).includes('IMPORT_RUNNING')) await sleep(2000);
    else throw new Error(`Import thất bại (${res.status()}): ${await res.text()}`);
  }
  if (!jobId) throw new Error('Không bắt đầu được import (một job khác chạy quá lâu)');
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    const job = await apiAs(request, admin.accessToken, 'GET', `/admin/members/import/${jobId}`);
    if (job.status === 'Completed' || job.status === 'Failed') return job;
    if (Date.now() > deadline) throw new Error(`Import chưa xong sau ${timeoutMs / 1000}s: ${JSON.stringify(job)}`);
    await sleep(1000);
  }
}

/** UC40: an imported account (pending activation) sets its password with an OTP texted to its phone. */
async function activateViaApi(request, phone, password) {
  const before = await newestSms(request, phone);
  const sent = await request.post(`${BASE}/api/auth/otp/send`, { data: { target: phone, purpose: 'Activate', captchaToken: null } });
  expect(sent.ok(), `gửi OTP kích hoạt: ${sent.ok() ? '' : await sent.text()}`).toBe(true);
  const code = await nextOtp(request, phone, before);
  const verify = await request.post(`${BASE}/api/auth/otp/verify`, { data: { target: phone, purpose: 'Activate', code } });
  expect(verify.ok(), 'xác thực OTP kích hoạt').toBe(true);
  const ticket = (await verify.json()).data.ticket;
  const res = await request.post(`${BASE}/api/auth/activate`, {
    data: { phone, ticket, password, fullName: null, acceptTerms: true, device: null },
  });
  expect(res.ok(), `kích hoạt: ${res.ok() ? '' : await res.text()}`).toBe(true);
  return (await res.json()).data;
}

// ---------- gift vouchers ----------

/** Creates a gift voucher batch and issues it to the given phones / member codes. Returns { batchId, issue }. */
async function issueGiftBatch(request, admin, identifiers, { faceValue = 1_000_000, validFrom, validTo, name } = {}) {
  const now = Date.now();
  const batchId = await apiAs(request, admin.accessToken, 'POST', '/admin/gift/batches', {
    name: name ?? `Quà Tết E2E ${runId()}`, description: 'Đợt phiếu quà tặng kiểm thử tự động',
    faceValue, validFrom: validFrom ?? new Date(now - 3_600_000).toISOString(), validTo: validTo ?? new Date(now + 30 * 86_400_000).toISOString(),
    multiUse: true, shopIds: null, notifySms: false,
  });
  const issue = await apiAs(request, admin.accessToken, 'POST', `/admin/gift/batches/${batchId}/issue`,
    { target: 'List', identifiers, organizationIds: null, provinceCode: null });
  return { batchId, issue };
}

/** The member's voucher of one batch, from the wallet. */
async function walletVoucher(request, token, batchName) {
  const wallet = await apiAs(request, token, 'GET', '/account/gift-vouchers');
  return wallet.items.find((v) => v.batchName === batchName);
}

/** Puts one unit of the product in the buyer's cart (server-side cart, shared with the web). */
async function addToCart(request, token, productId, quantity = 1) {
  const product = await apiAs(request, token, 'GET', `/products/${productId}`);
  await apiAs(request, token, 'POST', '/cart/items', { skuId: product.skus[0].id, quantity });
  return product;
}

/**
 * Pays the cart's lines of one shop with the gift vouchers through the API: quote → OTP to the voucher owner →
 * verify → checkout with the ticket. ownerPhone receives the OTP (the buyer, or the member when an officer buys).
 */
async function giftCheckout(request, token, shopId, ownerPhone, { forMemberId = null } = {}) {
  const checkout = {
    addressId: null, shops: [{ shopId, carrierCode: null, voucherCode: null, note: null }],
    platformVoucherCode: null, freeshipVoucherCode: null, useCoins: false,
    paymentMethod: 'GiftVoucher', paymentOption: 'Default', giftVoucherIds: null, proxyForUserId: forMemberId, receiver: null,
  };
  const quote = await apiAs(request, token, 'POST', '/checkout/quote', checkout);
  expect(quote.gift, 'báo giá có khối phiếu quà tặng').toBeTruthy();
  expect(quote.gift.missing, 'phiếu đủ trả').toBe(0);
  await waitOtpCooldown(request, ownerPhone);
  const before = await newestSms(request, ownerPhone);
  await apiAs(request, token, 'POST', '/account/gift-vouchers/otp', { forMemberId });
  const code = await nextOtp(request, ownerPhone, before);
  const { ticket } = await apiAs(request, token, 'POST', '/account/gift-vouchers/otp/verify', { forMemberId, code });
  const res = await request.post(`${BASE}/api/checkout`, {
    headers: { Authorization: `Bearer ${token}`, 'Idempotency-Key': `e2e-gift-${runId()}` },
    data: { checkout, expectedGrandTotal: quote.grandTotal, walletPin: null, giftTicket: ticket },
  });
  expect(res.ok(), `đặt hàng bằng phiếu: ${res.ok() ? '' : await res.text()}`).toBe(true);
  const placed = (await res.json()).data;
  return { quote, placed, code: placed.orders[0].code };
}

// ---------- shop side and the simulated carrier ----------

/** The shop confirms (prepares) the order: drop-off at the carrier, no pickup slot. */
async function shopConfirms(request, shop, orderId) {
  const result = await apiAs(request, shop.token, 'POST', `/seller/shops/${shop.shopId}/orders/prepare`,
    { orderIds: [orderId], pickupMethod: 'DropOff', pickupSlot: null });
  expect(result[0]?.ok, `shop xác nhận đơn: ${JSON.stringify(result)}`).toBe(true);
  return result[0];
}

/** The simulated carrier pushes picked → in transit → out for delivery → delivered (steps sped up, then restored). */
async function deliverViaSimulator(request, admin, buyerToken, code) {
  await withParam(request, admin, 'LOGISTICS.SIM_STEP_SECONDS', '0', async () => {
    for (let step = 0; step < 4; step++) {
      await apiAs(request, admin.accessToken, 'POST', '/admin/job-runs/logistics.carrier-simulator');
      const order = await apiAs(request, buyerToken, 'GET', `/orders/${code}`);
      if (order.status === 'Delivered') break;
      await expect(async () => {
        const now = await apiAs(request, buyerToken, 'GET', `/orders/${code}`);
        expect(now.shipment.events.length).toBeGreaterThan(step + 1);
      }).toPass({ timeout: 20_000 });
    }
    await expect(async () => {
      expect((await apiAs(request, buyerToken, 'GET', `/orders/${code}`)).status).toBe('Delivered');
    }).toPass({ timeout: 30_000 });
  });
}

/** Evidence photo for a return request. */
async function uploadEvidence(request, token) {
  const res = await request.post(`${BASE}/api/media/Evidence`, {
    headers: { Authorization: `Bearer ${token}` },
    multipart: { file: { name: 'sample.png', mimeType: 'image/png', buffer: fs.readFileSync(SAMPLE_PNG) } },
  });
  if (!res.ok()) throw new Error(`upload evidence: ${await res.text()}`);
  return (await res.json()).data.id;
}

async function adminSignIn(page) {
  await page.setViewportSize({ width: 1366, height: 768 });
  await page.goto(`${BASE}/admin/`);
  await page.getByLabel('Tên đăng nhập').fill(ADMIN_USER);
  await page.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(ADMIN_PASSWORD);
  await page.getByTestId('login-submit').click();
  await expect(page.getByTestId('user-menu')).toBeVisible({ timeout: 20_000 });
}

module.exports = {
  ADMIN_USER, ADMIN_PASSWORD, HAS_ADMIN, OTP_HEADERS, sleep, runId, adminLogin, vnToday, newestSms, nextOtp, waitOtpCooldown, getParam, setParam,
  withParam, unionOrgs, memberOf, importCsv, runImport, activateViaApi, issueGiftBatch, walletVoucher, addToCart, giftCheckout,
  shopConfirms, deliverViaSimulator, uploadEvidence, adminSignIn, newPhone,
};
