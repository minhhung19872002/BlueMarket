// Phase 15 F.2 scenario 3 (SPEC 7.1, Q3): a cancelled order or a refunded return gives the gift voucher its balance
// back; a voucher that expired meanwhile is extended by GIFT.REFUND_GRACE_DAYS (default 7) counted from the refund.
//   SH_E2E_BASE_URL=http://localhost:18000 SH_E2E_ADMIN_USER=... SH_E2E_ADMIN_PASSWORD=... npx playwright test f2-3-gift-refund.spec.cjs
const { test, expect } = require('@playwright/test');
const { apiAs, shopWithProduct } = require('./helpers.cjs');
const {
  HAS_ADMIN, adminLogin, sleep, unionOrgs, memberOf, issueGiftBatch, walletVoucher, addToCart, giftCheckout, getParam, waitOtpCooldown,
  shopConfirms, deliverViaSimulator, uploadEvidence,
} = require('./f2-helpers.cjs');

const DAY = 86_400_000;

test.describe('F.2-3 — huỷ / trả hàng hoàn phiếu quà tặng', () => {
  test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
  test.setTimeout(300_000);

  let admin;
  let shop;
  let org;
  test.beforeAll(async ({ playwright }) => {
    const request = await playwright.request.newContext();
    admin = await adminLogin(request);
    shop = await shopWithProduct(request, admin, { price: 120000 });
    org = await unionOrgs(request, admin);
    await request.dispose();
  });

  test('Huỷ đơn sau khi phiếu hết hạn → hoàn đủ số dư và phiếu được gia hạn', async ({ request }) => {
    const member = await memberOf(request, admin, org, 'Đoàn Viên Huỷ Đơn');
    const graceDays = Number((await getParam(request, admin, 'GIFT.REFUND_GRACE_DAYS')).value);
    expect(graceDays, 'GIFT.REFUND_GRACE_DAYS > 0 (Q3: gia hạn khi hoàn)').toBeGreaterThan(0);
    // The registration code was just texted: wait out the resend cooldown before the voucher's short life starts
    await waitOtpCooldown(request, member.phone);

    // A batch that ends in ~75 seconds: long enough to issue and pay, short enough to expire before the cancel
    const faceValue = 500_000;
    const validTo = new Date(Date.now() + 75_000);
    const batchName = `Phiếu sắp hết hạn E2E ${member.phone.slice(-6)}`;
    const { issue } = await issueGiftBatch(request, admin, [member.phone], {
      faceValue, name: batchName, validFrom: new Date(Date.now() - DAY).toISOString(), validTo: validTo.toISOString(),
    });
    expect(issue.issued, JSON.stringify(issue)).toBe(1);

    await addToCart(request, member.token, shop.productId);
    const { code } = await giftCheckout(request, member.token, shop.shopId, member.phone);
    const order = await apiAs(request, member.token, 'GET', `/orders/${code}`);
    expect(order.status).toBe('PendingConfirmation');
    expect(order.giftVoucherPaid).toBe(order.grandTotal);
    expect((await walletVoucher(request, member.token, batchName)).balance).toBe(faceValue - order.grandTotal);

    // Let the voucher expire, still unconfirmed by the shop
    const wait = validTo.getTime() - Date.now() + 3_000;
    if (wait > 0) await sleep(wait);
    const expired = await walletVoucher(request, member.token, batchName);
    expect(expired.usable, 'phiếu đã hết hạn').toBe(false);

    const reasons = await apiAs(request, member.token, 'GET', '/orders/cancel-reasons');
    const cancelledAt = Date.now();
    await apiAs(request, member.token, 'POST', `/orders/${code}/cancel`, { reason: reasons[0] });

    const after = await apiAs(request, member.token, 'GET', `/orders/${code}`);
    expect(after.status).toBe('Cancelled');
    expect(after.giftVoucherRefunded).toBe(after.giftVoucherPaid);
    const refunded = await walletVoucher(request, member.token, batchName);
    expect(refunded.balance, 'hoàn đủ số dư').toBe(faceValue);
    expect(refunded.usable, 'dùng lại được sau gia hạn').toBe(true);
    // Extended to refund time + grace days (not old expiry + grace days)
    const expiresAt = new Date(refunded.expiresAt).getTime();
    expect(expiresAt).toBeGreaterThan(cancelledAt + graceDays * DAY - 5 * 60_000);
    expect(expiresAt).toBeLessThan(Date.now() + graceDays * DAY + 5 * 60_000);
    const history = await apiAs(request, member.token, 'GET', `/account/gift-vouchers/${refunded.id}/history`);
    expect(history.some((t) => t.kind === 'Refund' && t.orderCode === code && t.amount === order.grandTotal)).toBe(true);
  });

  test('Trả hàng (chỉ hoàn tiền) → shop chấp thuận → số dư phiếu được hoàn đúng', async ({ request }) => {
    const member = await memberOf(request, admin, org, 'Đoàn Viên Trả Hàng');
    const faceValue = 800_000;
    const batchName = `Phiếu trả hàng E2E ${member.phone.slice(-6)}`;
    const { issue } = await issueGiftBatch(request, admin, [member.phone], { faceValue, name: batchName });
    expect(issue.issued).toBe(1);

    await addToCart(request, member.token, shop.productId);
    const { code } = await giftCheckout(request, member.token, shop.shopId, member.phone);
    const order = await apiAs(request, member.token, 'GET', `/orders/${code}`);
    await shopConfirms(request, shop, order.id);
    await deliverViaSimulator(request, admin, member.token, code);
    const spentBalance = (await walletVoucher(request, member.token, batchName)).balance;
    expect(spentBalance).toBe(faceValue - order.grandTotal);

    const evidence = await uploadEvidence(request, member.token);
    const ret = await apiAs(request, member.token, 'POST', `/orders/${code}/returns`, {
      type: 'RefundOnly', reason: 'Damaged', description: 'Bánh chưng bị dập hộp, không dùng được.',
      lines: [{ orderItemId: order.items[0].id, quantity: 1 }], evidenceAssetIds: [evidence],
    });
    expect(ret.status).toBe('Requested');
    const done = await apiAs(request, shop.token, 'POST', `/seller/shops/${shop.shopId}/returns/${ret.id}/actions`,
      { action: 'Approve', note: 'Đồng ý hoàn tiền', amount: null, restock: true });
    expect(done.status).toBe('Refunded');

    const after = await apiAs(request, member.token, 'GET', `/orders/${code}`);
    expect(after.giftVoucherRefunded, 'phiếu được hoàn').toBeGreaterThan(0);
    expect(after.giftVoucherRefunded).toBeLessThanOrEqual(after.giftVoucherPaid);
    const voucher = await walletVoucher(request, member.token, batchName);
    expect(voucher.balance, 'số dư = sau khi chi + phần hoàn').toBe(spentBalance + after.giftVoucherRefunded);
    expect(voucher.usable).toBe(true);
    const history = await apiAs(request, member.token, 'GET', `/account/gift-vouchers/${voucher.id}/history`);
    expect(history.some((t) => t.kind === 'Refund' && t.orderCode === code && t.amount === after.giftVoucherRefunded)).toBe(true);
  });
});
