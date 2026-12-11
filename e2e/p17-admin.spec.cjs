// Phase 17 (Chương V, đối chiếu từng dòng): admin screens whose behaviour only shows in the browser.
const { test, expect } = require('@playwright/test');
const { HAS_ADMIN, adminLogin, adminSignIn } = require('./f2-helpers.cjs');
const { apiAs } = require('./helpers.cjs');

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

  test('UC59 Flash Sale: tạo chương trình trên màn quản trị, đổi khung giờ trước khi bắt đầu (mục 27, 28)', async ({ page, request }) => {
    const admin = await adminLogin(request);
    const name = `Flash E2E ${Date.now().toString(36)}`;
    // A day far ahead, free of other programmes
    const day = new Date(Date.now() + (400 + Math.floor(Math.random() * 2000)) * 86_400_000);
    const ddmmyyyy = `${String(day.getUTCDate()).padStart(2, '0')}/${String(day.getUTCMonth() + 1).padStart(2, '0')}/${day.getUTCFullYear()}`;
    await adminSignIn(page);
    await page.goto(`${new URL(page.url()).origin}/admin/crm/flash-sale`);
    await page.getByRole('button', { name: 'Tạo chương trình' }).click();
    const create = page.getByRole('dialog', { name: 'Tạo chương trình Flash Sale' });
    await create.getByLabel('Tên chương trình').fill(name);
    await create.getByLabel('Ngày').fill(ddmmyyyy);
    await create.getByLabel('Ngày').press('Enter');
    const created = page.waitForResponse((r) => r.url().endsWith('/api/admin/marketing/flash-slots') && r.request().method() === 'POST');
    await create.getByRole('button', { name: 'Tạo' }).click();
    const res = await created;
    expect(res.status(), await res.text()).toBe(200);
    const id = (await res.json()).data;
    try {
      await page.keyboard.press('Escape');
      await page.getByLabel('Tên chương trình').fill(name);
      await page.getByLabel('Tên chương trình').press('Enter');
      const row = page.locator('.ant-table-row').filter({ hasText: name });
      await expect(row).toContainText(`${ddmmyyyy} 12:00`);
      await row.getByTestId('flash-move').click();
      const move = page.getByRole('dialog', { name: new RegExp(`^Đổi khung giờ`) });
      await move.getByLabel('Giờ bắt đầu').click();
      await page.getByRole('option', { name: '21:00', exact: true }).click();
      await move.getByRole('button', { name: 'Lưu' }).click();
      await expect(page.getByText('Đã đổi khung giờ Flash Sale.')).toBeVisible();
      await expect(row).toContainText(`${ddmmyyyy} 21:00`);
    } finally {
      await apiAs(request, admin.accessToken, 'DELETE', `/admin/marketing/flash-programs/${id}`).catch(() => undefined);
    }
  });
});
