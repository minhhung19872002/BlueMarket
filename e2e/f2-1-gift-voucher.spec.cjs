// Phase 15 F.2 scenario 1 (SPEC 7.1, 7.2, 8, UC40, UC52, UC24, UC47): TLĐ issues a gift voucher batch → the member
// activates the imported account → buys with the gift voucher + OTP → the shop confirms → the sales slip is created by
// itself → delivered → review → the voucher spend shows in the shop reconciliation. Needs the stack and an admin:
//   SH_E2E_BASE_URL=http://localhost:18000 SH_E2E_ADMIN_USER=... SH_E2E_ADMIN_PASSWORD=... npx playwright test f2-1-gift-voucher.spec.cjs
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, apiLogin, addAddressViaApi, loginInBrowser, shopWithProduct } = require('./helpers.cjs');
const {
  HAS_ADMIN, adminLogin, vnToday, newestSms, nextOtp, waitOtpCooldown, unionOrgs, importCsv, runImport, activateViaApi, issueGiftBatch,
  addToCart, shopConfirms, deliverViaSimulator, newPhone,
} = require('./f2-helpers.cjs');

const vnd = (n) => `${String(n).replace(/\B(?=(\d{3})+(?!\d))/g, '.')}₫`;

test.describe('F.2-1 — phiếu quà tặng Công đoàn từ phát hành tới đối soát', () => {
  test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
  test.setTimeout(300_000);

  test('Phát hành → kích hoạt → mua bằng phiếu + OTP → shop xác nhận → phiếu xuất → giao → đánh giá → đối soát', async ({ browser, request }) => {
    const admin = await adminLogin(request);
    const shop = await shopWithProduct(request, admin, { price: 159000 });
    const org = await unionOrgs(request, admin);

    // Member list of the union imported by the platform: the account waits for activation, without a password
    const member = { fullName: 'Đoàn Viên Phiếu Quà', phone: newPhone(), password: 'Ct-Gift-2027a' };
    const job = await runImport(request, admin, importCsv([{ fullName: member.fullName, phone: member.phone, orgCode: org.code }]));
    expect(job.status).toBe('Completed');
    expect(job.succeeded).toBe(1);

    // TLĐ issues the batch to that member (an imported account is eligible before activation)
    const faceValue = 1_000_000;
    const batchName = `Quà Tết E2E ${member.phone.slice(-6)}`;
    const { batchId, issue } = await issueGiftBatch(request, admin, [member.phone], { faceValue, name: batchName });
    expect(issue.issued, JSON.stringify(issue)).toBe(1);
    const batch = await apiAs(request, admin.accessToken, 'GET', `/admin/gift/batches/${batchId}`);
    expect(batch.status).toBe('Issued');
    expect(batch.issuedValue).toBe(faceValue);

    // UC40: the imported phone cannot register again, it activates with an OTP texted to it
    const register = await request.post(`${BASE}/api/auth/otp/send`, { data: { target: member.phone, purpose: 'Register' } });
    expect(register.status()).toBe(409);
    expect(await register.text()).toContain('NEEDS_ACTIVATION');
    await activateViaApi(request, member.phone, member.password);
    const { token } = await addAddressViaApi(request, member);

    const wallet = await apiAs(request, token, 'GET', '/account/gift-vouchers');
    const voucher = wallet.items.find((v) => v.batchName === batchName);
    expect(voucher, 'phiếu đã vào kho của đoàn viên').toBeTruthy();
    expect(voucher.balance).toBe(faceValue);
    expect(voucher.usable).toBe(true);

    // UC43 → UC52 on the web: the wallet shows the voucher, checkout pays with it after the OTP sent to the owner
    const page = await (await browser.newContext()).newPage();
    await loginInBrowser(page, member);
    await page.goto(`${BASE}/tai-khoan/voucher`);
    await expect(page.getByTestId('gift-voucher-item').filter({ hasText: batchName })).toContainText(vnd(faceValue));

    await addToCart(request, token, shop.productId);
    await page.goto(`${BASE}/thanh-toan`);
    await page.getByTestId('method-GiftVoucher').click();
    const giftPanel = page.getByTestId('checkout-gift-pay');
    await expect(giftPanel).toBeVisible();
    await expect(giftPanel.getByTestId('gift-voucher').first()).toBeChecked();
    // Without the OTP the order cannot be placed
    await expect(page.getByTestId('place-order')).toBeDisabled();
    await waitOtpCooldown(request, member.phone);   // the activation code was texted less than a minute ago
    const before = await newestSms(request, member.phone);
    await giftPanel.getByTestId('gift-otp-send').click();
    const otp = await nextOtp(request, member.phone, before);
    await giftPanel.getByTestId('gift-otp').fill(otp);
    await expect(page.getByTestId('place-order')).toBeEnabled();
    await page.getByTestId('place-order').click();
    await page.waitForURL(/\/dat-hang-thanh-cong/, { timeout: 30_000 });
    const code = (await page.getByTestId('result-order').first().locator('strong').first().textContent()).trim();

    let order = await apiAs(request, token, 'GET', `/orders/${code}`);
    expect(order.status).toBe('PendingConfirmation');
    expect(order.paymentMethod).toBe('GiftVoucher');
    expect(order.giftVoucherPaid).toBe(order.grandTotal);
    const afterSpend = (await apiAs(request, token, 'GET', '/account/gift-vouchers')).items.find((v) => v.batchName === batchName);
    expect(afterSpend.balance, 'số dư trừ đúng tổng đơn').toBe(faceValue - order.grandTotal);
    const history = await apiAs(request, token, 'GET', `/account/gift-vouchers/${voucher.id}/history`);
    expect(history.some((t) => t.kind === 'Spend' && t.orderCode === code && t.amount === order.grandTotal)).toBe(true);

    // The shop confirms → the online sales slip PX<order code> exists, approved (UC24)
    await shopConfirms(request, shop, order.id);
    order = await apiAs(request, token, 'GET', `/orders/${code}`);
    expect(order.status).toBe('ReadyToShip');
    const slips = await apiAs(request, shop.token, 'GET',
      `/seller/shops/${shop.shopId}/stock-documents?kind=SalesInvoice&online=true&q=${encodeURIComponent(code)}`);
    const slip = (slips.items ?? slips).find((d) => d.orderCode === code);
    expect(slip, 'phiếu xuất tự sinh khi shop xác nhận').toBeTruthy();
    expect(slip.number).toBe(`PX${code}`);
    expect(slip.isOnline).toBe(true);

    // Delivered by the simulated carrier → the member confirms receipt → review (UC46, UC47)
    await deliverViaSimulator(request, admin, token, code);
    await apiAs(request, token, 'POST', `/orders/${code}/received`);
    expect((await apiAs(request, token, 'GET', `/orders/${code}`)).status).toBe('Completed');
    const reviewable = await apiAs(request, token, 'GET', `/orders/${code}/reviews`);
    expect(reviewable[0].canReview).toBe(true);
    await apiAs(request, token, 'POST', `/orders/${code}/items/${reviewable[0].orderItemId}/review`, {
      rating: 5, content: 'Hàng Tết đóng gói đẹp, giao nhanh, thanh toán bằng phiếu quà tặng Công đoàn rất tiện.', tags: [], anonymous: false, mediaAssetIds: [],
    });
    expect((await apiAs(request, token, 'GET', `/orders/${code}/reviews`))[0].review).toBeTruthy();

    // Reconciliation for the shop: today's spend of the gift vouchers at that shop (SPEC 7.1)
    const today = vnToday();
    const report = await apiAs(request, admin.accessToken, 'GET',
      `/admin/gift/shops?from=${today}&to=${today}&keyword=${encodeURIComponent(shop.shopName)}`);
    const row = report.rows.find((r) => r.shopId === shop.shopId);
    expect(row, 'shop có dòng đối soát').toBeTruthy();
    expect(row.spent).toBe(order.grandTotal);
    expect(row.refunded).toBe(0);
    expect(row.net).toBe(order.grandTotal);
    expect(row.orders).toBe(1);
    // The shop sees the same figure in its finance (gift voucher income)
    const shopSide = await request.get(`${BASE}/api/seller/shops/${shop.shopId}/finance/gift-vouchers?from=${today}&to=${today}`,
      { headers: { Authorization: `Bearer ${shop.token}` } });
    expect(shopSide.status()).toBe(200);
    expect(JSON.stringify((await shopSide.json()).data)).toContain(String(order.grandTotal));
    // A settlement cannot close a period that includes today (it is still moving)
    const early = await request.post(`${BASE}/api/admin/gift/settlements`, {
      headers: { Authorization: `Bearer ${admin.accessToken}` }, data: { from: today, to: today },
    });
    expect(early.ok(), 'không chốt đối soát kỳ chứa hôm nay').toBe(false);

    // The admin screen shows the batch and the reconciliation tab
    const adminPage = await (await browser.newContext({ viewport: { width: 1366, height: 768 } })).newPage();
    await adminPage.goto(`${BASE}/admin/`);
    await adminPage.getByLabel('Tên đăng nhập').fill(process.env.SH_E2E_ADMIN_USER);
    await adminPage.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(process.env.SH_E2E_ADMIN_PASSWORD);
    await adminPage.getByTestId('login-submit').click();
    await expect(adminPage.getByTestId('user-menu')).toBeVisible({ timeout: 20_000 });
    await adminPage.goto(`${BASE}/admin/phieu-qua-tang`);
    await expect(adminPage.getByText(batchName).first()).toBeVisible({ timeout: 20_000 });
    await adminPage.getByRole('tab', { name: 'Đối soát cửa hàng' }).click();
    await expect(adminPage.getByRole('tab', { name: 'Đối soát cửa hàng' })).toHaveAttribute('aria-selected', 'true');
  });
});
