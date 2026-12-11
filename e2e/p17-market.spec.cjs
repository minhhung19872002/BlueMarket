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

  test('UC43 lấy mã ngay ở kho voucher: bấm Lưu, mã chuyển sang danh sách của tôi (mục 27)', async ({ page, request }) => {
    const admin = await adminLogin(request);
    const code = `LUU${Date.now().toString(36).toUpperCase().slice(-6)}`;
    const now = Date.now();
    const voucher = await apiAs(request, admin.accessToken, 'POST', '/admin/vouchers', {
      code, name: 'Voucher lưu ở kho E2E', type: 'Amount', discountValue: 5_000, discountPercentBp: 0, maxDiscount: null, minOrder: 50_000,
      audience: 'Everyone', categoryIds: [], productIds: [], startAt: new Date(now - 60_000).toISOString(),
      endAt: new Date(now + 86_400_000).toISOString(), totalQuota: 100, perUserLimit: 1, isPublic: true, channel: 'All',
    });
    try {
      const buyer = await registerViaApi(request, 'Người Lưu Mã Ở Kho');
      await loginInBrowser(page, buyer);
      await page.goto(`${BASE}/tai-khoan/voucher`);
      const offered = page.getByTestId('available-voucher').filter({ hasText: code });
      await offered.getByTestId('claim-voucher').click();
      await expect(page.getByTestId('my-voucher').filter({ hasText: code })).toBeVisible();
      await expect(offered).toHaveCount(0);
    } finally {
      await apiAs(request, admin.accessToken, 'DELETE', `/admin/vouchers/${voucher.id}`).catch(() => undefined);
    }
  });

  test('UC64 landing page /lp/:slug: khối văn bản, nút CTA, lượt xem tăng (mục 27)', async ({ page, request }) => {
    const admin = await adminLogin(request);
    const slug = `lp-e2e-${Date.now().toString(36)}`;
    const now = Date.now();
    const block = (type, extra) => ({ type, title: null, body: null, imageUrl: null, link: null, voucherCodes: null, keyword: null, categoryId: null,
      maxPrice: null, limit: null, ...extra });
    const id = await apiAs(request, admin.accessToken, 'POST', '/admin/marketing/campaigns', {
      id: null, name: 'Trang sự kiện kiểm thử E2E', slug, frameImageUrl: null, isActive: true,
      startAt: new Date(now - 60_000).toISOString(), endAt: new Date(now + 86_400_000).toISOString(),
      blocks: [
        block('Text', { title: 'Giới thiệu', body: 'Chợ Tết Công đoàn: hàng Việt, giá ưu đãi cho đoàn viên.' }),
        block('Cta', { title: 'Xem voucher Tết', link: '/ma-giam-gia' }),
      ],
    });
    try {
      const views = async () => (await apiAs(request, admin.accessToken, 'GET', '/admin/marketing/campaigns')).find((c) => c.id === id)?.viewCount ?? 0;
      const before = await views();
      await page.goto(`${BASE}/lp/${slug}`);
      await expect(page.getByTestId('campaign-page')).toBeVisible();
      await expect(page.getByRole('heading', { level: 1, name: 'Trang sự kiện kiểm thử E2E' })).toBeVisible();
      await expect(page.getByTestId('campaign-text')).toContainText('hàng Việt, giá ưu đãi cho đoàn viên');
      await expect.poll(views).toBeGreaterThan(before);
      await page.getByTestId('campaign-cta').click();
      await page.waitForURL(`${BASE}/ma-giam-gia`);
      // An unknown slug says so
      await page.goto(`${BASE}/lp/${slug}-khong-co`);
      await expect(page.getByTestId('campaign-not-found')).toBeVisible();
    } finally {
      await apiAs(request, admin.accessToken, 'DELETE', `/admin/marketing/campaigns/${id}`).catch(() => undefined);
    }
  });
});
