// Phase 17 (Chương V, đối chiếu từng dòng): admin screens whose behaviour only shows in the browser.
const { test, expect } = require('@playwright/test');
const { HAS_ADMIN, adminSignIn } = require('./f2-helpers.cjs');

test.describe('Phase 17 — quản trị', () => {
  test.skip(!HAS_ADMIN, 'needs the admin account');

  test('UC04 Xem danh sách: mở trang cửa hàng là thấy mọi shop, không chỉ hồ sơ chờ duyệt (mục 4)', async ({ page }) => {
    await adminSignIn(page);
    const listed = page.waitForResponse((r) => r.url().includes('/api/admin/shops?') && r.request().method() === 'GET');
    await page.goto(`${new URL(page.url()).origin}/admin/shop`);
    const url = new URL((await listed).url());
    expect(url.searchParams.get('status'), 'không lọc trạng thái khi mới mở').toBeNull();
    await expect(page.getByRole('combobox', { name: 'Lọc theo trạng thái' })).toBeVisible();
    // A shop that is selling (not waiting for review) is in the first page
    await expect(page.locator('.ant-table-row').filter({ hasText: 'Hoạt động' }).first()).toBeVisible();
  });
});
