// Phase 17 (Chương V, đối chiếu từng dòng): the shop management lines whose result shows on the buyer's web.
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, shopWithProduct } = require('./helpers.cjs');
const { HAS_ADMIN, adminLogin } = require('./f2-helpers.cjs');

test.describe('Phase 17 — quản lý cửa hàng', () => {
  test.skip(!HAS_ADMIN, 'needs the admin account');

  test('UC08 Chọn ảnh đầu trang: ảnh bìa shop chọn hiện trên trang shop của người mua (mục 6)', async ({ page, request }) => {
    const admin = await adminLogin(request);
    const shop = await shopWithProduct(request, admin);
    // A wide picture made in the browser itself: no file in the repo
    await page.setViewportSize({ width: 1200, height: 400 });
    await page.setContent('<body style="margin:0;background:linear-gradient(90deg,#c62828,#ffb300)"></body>');
    const png = await page.screenshot();
    const res = await request.post(`${BASE}/api/media/shop`, {
      headers: { Authorization: `Bearer ${shop.token}` },
      multipart: { file: { name: 'anh-bia.png', mimeType: 'image/png', buffer: png } },
    });
    expect(res.ok(), await res.text()).toBe(true);
    const cover = (await res.json()).data;
    await apiAs(request, shop.token, 'PUT', `/seller/shops/${shop.shopId}/profile`, { description: 'Có ảnh bìa', logoAssetId: null, coverAssetId: cover.id });
    const slug = (await apiAs(request, shop.token, 'GET', '/seller/shops')).find((s) => s.id === shop.shopId).slug;

    await page.setViewportSize({ width: 1366, height: 900 });
    await page.goto(`${BASE}/shop/${slug}`);
    const card = page.getByTestId('shop-card');
    await expect(card).toHaveAttribute('style', /background-image: url\(".*_1200\.webp"\)/);
    const url = (await card.getAttribute('style')).match(/url\("([^"]+)"\)/)[1];
    expect((await request.get(url)).ok(), 'ảnh bìa tải được').toBe(true);
  });
});
