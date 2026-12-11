// Phase 16 "Hết đợt" 2: groups A (gift voucher money) and B (proxy purchases, limits) checked again on the live demo site
// after a deploy. Everything it makes is its own — a test union, 099… members (their OTPs read through the demo's e2e key),
// hidden vouchers — and is cancelled / revoked / stopped at the end; orders go to a demo product and are cancelled.
//
//   cd e2e
//   SH_E2E_BASE_URL=https://bluemarket.bluestar.com.vn SH_E2E_OTP_KEY=… \
//   SH_E2E_ADMIN_USER=… SH_E2E_ADMIN_PASSWORD=… npx playwright test live-ab.spec.cjs
//
// playwright.config.cjs runs it only against the live site (or SH_E2E_LIVE=1), like smoke-live.spec.ts.
// Covered elsewhere (integration tests, CI): A2 parallel returns, B2 refunded returns, B3 the daily OTP limit.
const { test, expect } = require('@playwright/test');
const { BASE, apiAs } = require('./helpers.cjs');
const { HAS_ADMIN, OTP_HEADERS, adminLogin, unionOrgs, memberOf, giftCheckout, walletVoucher, addToCart, runId } = require('./f2-helpers.cjs');

test.describe.configure({ mode: 'serial', retries: 0 });
test.setTimeout(240_000);

test.describe('A–B trên trang thật', () => {
  test.skip(!HAS_ADMIN || !OTP_HEADERS['X-E2E-Key'], 'needs SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD and SH_E2E_OTP_KEY');

  let admin, org, members, officer, product;
  const batches = [];
  const vouchers = [];
  const orders = []; // { token, code }

  test.beforeAll(async ({ request }) => {
    admin = await adminLogin(request);
    org = await unionOrgs(request, admin);
    members = [];
    for (let i = 1; i <= 3; i++) members.push(await memberOf(request, admin, org, `Đoàn Viên Thử Trực Tuyến ${i}`));
    officer = await memberOf(request, admin, org, 'Cán Bộ Thử Trực Tuyến');
    await apiAs(request, admin.accessToken, 'POST', `/admin/gift/union-officers/${officer.userId}?value=true`);
    // The cheapest in-stock demo product without variants, of a shop that takes gift vouchers
    const found = await apiAs(request, members[0].token, 'GET', '/search/products?inStock=true&sort=PriceAsc&pageSize=30&page=1');
    for (const card of found.items) {
      const p = await apiAs(request, members[0].token, 'GET', `/products/${card.id}`);
      if (p.purchasable && p.tiers.length === 0 && p.skus[0]?.available >= 5) { product = p; break; }
    }
    expect(product, 'có sản phẩm demo mua được').toBeTruthy();
  });

  test.afterAll(async ({ request }) => {
    if (!admin) return;
    const fresh = await adminLogin(request);
    for (const { token, code } of orders) {
      const o = await apiAs(request, token, 'GET', `/orders/${code}`).catch(() => null);
      if (o && o.status !== 'Cancelled') {
        const reasons = await apiAs(request, token, 'GET', '/orders/cancel-reasons');
        await apiAs(request, token, 'POST', `/orders/${code}/cancel`, { reason: reasons[0] });
      }
    }
    for (const id of batches) {
      await apiAs(request, fresh.accessToken, 'POST', `/admin/gift/batches/${id}/revoke`, { reason: 'Đợt kiểm thử trên trang demo' }).catch(() => {});
    }
    for (const id of vouchers) await apiAs(request, fresh.accessToken, 'POST', `/admin/vouchers/${id}/stop`).catch(() => {});
    if (officer) await apiAs(request, fresh.accessToken, 'POST', `/admin/gift/union-officers/${officer.userId}?value=false`).catch(() => {});
  });

  test('A1 + A5: ba lệnh phát hành song song không vượt trần của đợt', async ({ request }) => {
    const now = Date.now();
    const id = await apiAs(request, admin.accessToken, 'POST', '/admin/gift/batches', {
      name: `Trần E2E trực tuyến ${runId()}`, description: 'Kiểm thử trần đợt phát hành trên trang demo', faceValue: 100_000,
      validFrom: new Date(now - 3_600_000).toISOString(), validTo: new Date(now + 7 * 86_400_000).toISOString(),
      multiUse: true, shopIds: null, notifySms: false, maxVouchers: 2,
    });
    batches.push(id);
    const results = await Promise.all(members.map((m) => request.post(`${BASE}/api/admin/gift/batches/${id}/issue`, {
      headers: { Authorization: `Bearer ${admin.accessToken}` },
      data: { target: 'List', identifiers: [m.phone], organizationIds: null, provinceCode: null },
    })));
    const statuses = results.map((r) => r.status()).sort();
    expect(statuses, 'hai lệnh phát được, một lệnh bị chặn vì hết trần').toEqual([200, 200, 409]);
    const refused = await results.find((r) => r.status() === 409).text();
    expect(refused).toContain('GIFT_BATCH_CAP');
    const batch = await apiAs(request, admin.accessToken, 'GET', `/admin/gift/batches/${id}`);
    expect(batch.issuedCount).toBe(2);
    expect(batch.maxVouchers).toBe(2);
  });

  test('A3 + A4: huỷ đơn trả bằng phiếu dùng một lần → phiếu về đủ mệnh giá; chạy đối chiếu số dư', async ({ request }) => {
    // An account with no other voucher (two members got one in A1, which a cheap order would use first)
    const m = officer;
    const now = Date.now();
    const name = `Một lần E2E trực tuyến ${runId()}`;
    const id = await apiAs(request, admin.accessToken, 'POST', '/admin/gift/batches', {
      name, description: 'Kiểm thử hoàn phiếu dùng một lần trên trang demo', faceValue: 1_000_000,
      validFrom: new Date(now - 3_600_000).toISOString(), validTo: new Date(now + 7 * 86_400_000).toISOString(),
      multiUse: false, shopIds: null, notifySms: false, maxVouchers: 1,
    });
    batches.push(id);
    await apiAs(request, admin.accessToken, 'POST', `/admin/gift/batches/${id}/issue`,
      { target: 'List', identifiers: [m.phone], organizationIds: null, provinceCode: null });

    await addToCart(request, m.token, product.id);
    const { code } = await giftCheckout(request, m.token, product.shop.id, m.phone);
    orders.push({ token: m.token, code });
    const spent = await walletVoucher(request, m.token, name);
    expect(spent.balance, 'phiếu dùng một lần: phần còn lại bị bỏ khi tiêu').toBe(0);

    const reasons = await apiAs(request, m.token, 'GET', '/orders/cancel-reasons');
    await apiAs(request, m.token, 'POST', `/orders/${code}/cancel`, { reason: reasons[0] });
    const back = await walletVoucher(request, m.token, name);
    expect(back.balance, 'huỷ đơn hoàn cả phần đã bỏ').toBe(1_000_000);

    // A4: the nightly balance check runs on demand (it repairs and alerts on a mismatch; the SQL check after this run
    // compares every voucher's balance with its transactions)
    await apiAs(request, admin.accessToken, 'POST', '/admin/job-runs/finance.ledger-check');
  });

  test('B1: lượt dùng voucher của đơn mua hộ tính cho đoàn viên được mua hộ, không cho cán bộ', async ({ request }) => {
    const now = Date.now();
    const code = `LIVEAB${String(Date.now()).slice(-7)}`;
    const voucher = await apiAs(request, admin.accessToken, 'POST', '/admin/vouchers', {
      code, name: 'Kiểm thử mua hộ (ẩn)', type: 'Amount', discountValue: 1_000, discountPercentBp: 0, maxDiscount: null, minOrder: 0,
      audience: 'Everyone', categoryIds: [], productIds: [], startAt: new Date(now - 60_000).toISOString(),
      endAt: new Date(now + 86_400_000).toISOString(), totalQuota: 10, perUserLimit: 1, isPublic: false, channel: 'All',
    });
    vouchers.push(voucher.id);

    const proxyCheckout = (forMember) => ({
      addressId: null, shops: [{ shopId: product.shop.id, voucherCode: null, carrierCode: null, note: 'LIVE-AB' }],
      platformVoucherCode: code, freeshipVoucherCode: null, useCoins: false, paymentMethod: 'Cod', paymentOption: 'Default',
      giftVoucherIds: null, proxyForUserId: forMember.userId, receiver: null,
    });
    // The officer buys for two members with the same once-per-person code: each member uses it once
    for (const m of members.slice(0, 2)) {
      await addToCart(request, officer.token, product.id);
      const checkout = proxyCheckout(m);
      const quote = await apiAs(request, officer.token, 'POST', '/checkout/quote', checkout);
      expect(quote.platformDiscount, `giảm giá cho ${m.fullName}`).toBeGreaterThan(0);
      const res = await request.post(`${BASE}/api/checkout`, {
        headers: { Authorization: `Bearer ${officer.token}`, 'Idempotency-Key': `live-ab-${runId()}` },
        data: { checkout, expectedGrandTotal: quote.grandTotal, walletPin: null, giftTicket: null },
      });
      expect(res.ok(), `đặt hộ ${m.fullName}: ${res.ok() ? '' : await res.text()}`).toBe(true);
      for (const o of (await res.json()).data.orders) orders.push({ token: officer.token, code: o.code });
    }
    // The member the officer bought for has used it: their own order with the code is refused
    const m = members[0];
    await addToCart(request, m.token, product.id);
    const own = await request.post(`${BASE}/api/checkout/quote`, {
      headers: { Authorization: `Bearer ${m.token}` },
      data: { ...proxyCheckout(m), proxyForUserId: null, note: null },
    });
    const body = await own.json();
    const usable = own.ok() && (body.data.platformDiscount ?? 0) > 0;
    expect(usable, `mã đã dùng qua đơn mua hộ phải hết lượt với chính đoàn viên: ${JSON.stringify(body).slice(0, 300)}`).toBe(false);
  });
});
