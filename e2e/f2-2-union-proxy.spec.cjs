// Phase 15 F.2 scenario 2 (UC53): a union officer buys for 3 members at once ("đặt hộ gộp") → one order per member →
// each member sees the order "Đặt hộ bởi <officer>", read-only (no cancel / receive / return for them, Q44).
//   SH_E2E_BASE_URL=http://localhost:18000 SH_E2E_ADMIN_USER=... SH_E2E_ADMIN_PASSWORD=... npx playwright test f2-2-union-proxy.spec.cjs
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, loginInBrowser, shopWithProduct } = require('./helpers.cjs');
const { HAS_ADMIN, adminLogin, unionOrgs, memberOf, addToCart } = require('./f2-helpers.cjs');

test.describe('F.2-2 — cán bộ công đoàn mua hộ gộp 3 đoàn viên', () => {
  test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
  test.setTimeout(240_000);

  test('Mỗi đoàn viên một đơn, đoàn viên thấy "Đặt hộ bởi…" và chỉ xem', async ({ browser, request }) => {
    const admin = await adminLogin(request);
    const shop = await shopWithProduct(request, admin, { price: 99000 });
    const org = await unionOrgs(request, admin);

    // The officer: a member of the grassroots union, appointed by the platform
    const officer = await memberOf(request, admin, org, 'Cán Bộ Công Đoàn E2E');
    await apiAs(request, admin.accessToken, 'POST', `/admin/gift/union-officers/${officer.userId}?value=true`);
    const me = await apiAs(request, officer.token, 'GET', '/union/me');
    expect(me.isOfficer).toBe(true);

    // Three members of the same union: one with an address of their own, two received by the officer ("nhận hộ")
    const members = [
      await memberOf(request, admin, org, 'Đoàn Viên Mua Hộ Một'),
      await memberOf(request, admin, org, 'Đoàn Viên Mua Hộ Hai', { address: false }),
      await memberOf(request, admin, org, 'Đoàn Viên Mua Hộ Ba', { address: false }),
    ];
    const found = await apiAs(request, officer.token, 'GET', '/union/members?pageSize=50');
    for (const m of members) expect(found.items.some((i) => i.userId === m.userId), m.fullName).toBe(true);
    expect(found.items.some((i) => i.userId === officer.userId), 'cán bộ không tự mua hộ cho mình').toBe(false);

    // The officer's cart holds what each member gets
    await addToCart(request, officer.token, shop.productId);

    const page = await (await browser.newContext()).newPage();
    await loginInBrowser(page, officer);
    await page.goto(`${BASE}/tai-khoan/mua-ho`);
    await expect(page.getByTestId('union-buy-page')).toBeVisible();
    for (const m of members) {
      await page.getByTestId('union-member').filter({ hasText: m.fullName }).getByTestId('union-pick').check();
    }
    const batch = page.getByTestId('union-batch');
    await expect(batch).toContainText('Đã chọn 3');
    page.once('dialog', (d) => d.accept());
    await batch.getByTestId('union-batch-place').click();
    const results = batch.getByTestId('union-batch-results').locator('li');
    await expect(results).toHaveCount(3, { timeout: 60_000 });
    for (const m of members) await expect(results.filter({ hasText: m.fullName })).toContainText('đã đặt');

    // One order per member, all listed in the officer's proxy orders
    const proxied = await apiAs(request, officer.token, 'GET', '/union/orders?pageSize=50');
    for (const m of members) {
      expect(proxied.items.filter((o) => o.memberName === m.fullName), `một đơn cho ${m.fullName}`).toHaveLength(1);
    }

    // Each member: the order is theirs to see, placed by the officer, with no action of their own
    for (const m of members) {
      const list = await apiAs(request, m.token, 'GET', '/orders?tab=All');
      expect(list.items).toHaveLength(1);
      const order = await apiAs(request, m.token, 'GET', `/orders/${list.items[0].code}`);
      expect(order.status).toBe('PendingConfirmation');
      expect(order.proxy).toEqual({ placedByName: officer.fullName, forName: m.fullName, placedForMe: true });
      expect(Object.values(order.actions).every((a) => a === false), JSON.stringify(order.actions)).toBe(true);
      // Not even through the API: the member cannot cancel the officer's order
      const cancel = await request.post(`${BASE}/api/orders/${order.code}/cancel`,
        { headers: { Authorization: `Bearer ${m.token}` }, data: { reason: 'Thử huỷ đơn đặt hộ' } });
      expect(cancel.ok()).toBe(false);
      m.code = order.code;
    }

    // In the browser: the first member opens the order — "Đặt hộ bởi <cán bộ>", no buttons
    const memberPage = await (await browser.newContext()).newPage();
    await loginInBrowser(memberPage, members[0]);
    await memberPage.goto(`${BASE}/tai-khoan/don-mua`);
    await expect(memberPage.getByTestId('order-card').filter({ hasText: members[0].code })).toBeVisible();
    await memberPage.goto(`${BASE}/tai-khoan/don-mua/${members[0].code}`);
    await expect(memberPage.getByTestId('order-detail')).toBeVisible();
    await expect(memberPage.getByText(`Đặt hộ bởi ${officer.fullName}`).first()).toBeVisible();
    for (const id of ['cancel-order', 'request-cancel', 'confirm-received', 'return-order', 'review-order']) {
      await expect(memberPage.getByTestId(id), id).toHaveCount(0);
    }
  });
});
