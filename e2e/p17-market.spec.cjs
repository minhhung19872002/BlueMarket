// Phase 17 (Chương V, đối chiếu từng dòng): the market (UC28–UC56) lines checked on the buyer's web.
const { test, expect } = require('@playwright/test');
const { BASE, addAddressViaApi, apiAs, apiLogin, loginInBrowser, registerViaApi, shopWithProduct } = require('./helpers.cjs');
const { HAS_ADMIN, adminLogin } = require('./f2-helpers.cjs');

test.describe('Phase 17 — sàn thương mại', () => {
  test.skip(!HAS_ADMIN, 'needs the admin account');
  test.setTimeout(90_000);

  test('UC43 Mua ngay với voucher: từ kho voucher tới thanh toán, mã đã áp sẵn (mục 25)', async ({ page, request }) => {
    const admin = await adminLogin(request);
    const shop = await shopWithProduct(request, admin, { price: 200_000 });
    const code = `KHO${shop.seller.phone.slice(-6)}`;
    const now = Date.now();
    // One product: "Mua ngay" leads to it
    const voucherId = await apiAs(request, shop.token, 'POST', `/seller/shops/${shop.shopId}/vouchers`, {
      code, name: 'Giảm 25k hộp quà', type: 'Amount', discountValue: 25_000, discountPercentBp: 0, maxDiscount: null, minOrder: 100_000,
      audience: 'Everyone', categoryIds: [], productIds: [shop.productId], startAt: new Date(now - 60_000).toISOString(),
      endAt: new Date(now + 86_400_000).toISOString(), totalQuota: null, perUserLimit: 1, isPublic: true, channel: 'All',
    });
    const buyer = await registerViaApi(request, 'Người Mua Từ Kho Voucher');
    await addAddressViaApi(request, buyer);
    const token = (await apiLogin(request, buyer.phone, buyer.password)).accessToken;
    await apiAs(request, token, 'POST', `/account/vouchers/${voucherId}/claim`);
    await loginInBrowser(page, buyer);

    await page.goto(`${BASE}/tai-khoan/voucher`);
    const ticket = page.getByTestId('my-voucher').filter({ hasText: code });
    await ticket.getByTestId('my-voucher-buy').click();
    await page.waitForURL(`${BASE}/san-pham/${shop.productId}`);
    await page.getByTestId('add-to-cart').click();
    await expect(page.locator('.header-cart .header-cart-badge')).toHaveText('1');
    await page.goto(`${BASE}/gio-hang`);
    await page.getByTestId('checkout').click();
    await page.waitForURL(`${BASE}/thanh-toan`);
    // Applied without the buyer picking it again
    await expect(page.getByTestId('shop-voucher-value')).toContainText(code);
  });
});
