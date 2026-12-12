// Phase 17 (Chương V, đối chiếu từng dòng): admin screens whose behaviour only shows in the browser.
const { test, expect } = require('@playwright/test');
const { HAS_ADMIN, adminLogin, adminSignIn } = require('./f2-helpers.cjs');
const { BASE, apiAs, apiLogin, loginInBrowser, registerViaApi } = require('./helpers.cjs');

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
      // The dialog's own "Tên chương trình" field stays in the page until it has closed
      await expect(create).toBeHidden();
      const search = page.getByRole('searchbox', { name: 'Tên chương trình' });
      await search.fill(name);
      await search.press('Enter');
      const row = page.locator('.ant-table-row').filter({ hasText: name });
      await expect(row).toContainText(`12:00 ${ddmmyyyy}`);
      await row.getByTestId('flash-move').click();
      const move = page.getByRole('dialog', { name: new RegExp(`^Đổi khung giờ`) });
      // The current hour is shown on top of the select's input: open it from the select box
      await expect(move.getByText('12:00', { exact: true })).toBeVisible();
      await move.locator('.ant-select').filter({ has: move.getByLabel('Giờ bắt đầu') }).click();
      await page.getByRole('option', { name: '21:00', exact: true }).click();
      await move.getByRole('button', { name: 'Lưu' }).click();
      await expect(page.getByText('Đã đổi khung giờ Flash Sale.')).toBeVisible();
      await expect(row).toContainText(`21:00 ${ddmmyyyy}`);
    } finally {
      await apiAs(request, admin.accessToken, 'DELETE', `/admin/marketing/flash-programs/${id}`).catch(() => undefined);
    }
  });

  test('UC63 chiến dịch nhắm một hạng: đúng người trong hạng nhận thông báo trong ứng dụng (mục 31)', async ({ page, request }) => {
    const admin = await adminLogin(request);
    const inTier = await registerViaApi(request, 'Đoàn Viên Trong Hạng');
    const outside = await registerViaApi(request, 'Đoàn Viên Ngoài Hạng');
    const inTierId = (await apiLogin(request, inTier.phone, inTier.password)).user.id;
    // The CRM opens a profile for the first buyer only; a new tier with no conditions is the one a buyer with no order reaches
    await apiAs(request, admin.accessToken, 'PUT', `/admin/crm/customers/${inTierId}`, { statusId: null, note: 'E2E hạng', tags: [] });
    const code = `E2E${Date.now().toString(36).toUpperCase().slice(-6)}`;
    const tierId = await apiAs(request, admin.accessToken, 'POST', '/admin/crm/tiers', {
      code, name: `Hạng E2E ${code}`, minSpend: 0, minOrders: 0, benefits: 'Ưu đãi riêng', iconUrl: null, color: 'blue', sortOrder: 0, isActive: true,
    });
    let campaignId = null;
    try {
      await apiAs(request, admin.accessToken, 'POST', '/admin/crm/customers/rank');
      expect(await apiAs(request, admin.accessToken, 'POST', '/admin/crm/campaigns/audience-count', { tierId })).toBeGreaterThan(0);
      const title = `Tri ân hạng ${code}`;
      campaignId = await apiAs(request, admin.accessToken, 'POST', '/admin/crm/campaigns', {
        name: `Chiến dịch ${code}`, goal: 'E2E', startAt: new Date(Date.now() - 3_600_000).toISOString(), endAt: new Date(Date.now() + 86_400_000).toISOString(),
        audience: { tierId }, channels: 'InApp', title, message: 'Voucher hạng đã có trong kho', landingPageId: null,
      });
      await apiAs(request, admin.accessToken, 'POST', `/admin/crm/campaigns/${campaignId}/send`, { at: null });

      // The member in the tier sees it in the bell's page
      await loginInBrowser(page, inTier);
      await expect.poll(async () => {
        await page.goto(`${BASE}/thong-bao`);
        await page.getByTestId('noti-list').waitFor();
        return page.getByTestId('noti-item').filter({ hasText: title }).count();
      }, { timeout: 30_000 }).toBe(1);
      // The other member does not
      const other = await apiLogin(request, outside.phone, outside.password);
      const bell = await apiAs(request, other.accessToken, 'GET', '/notifications?page=1&pageSize=50');
      expect(bell.items.map((n) => n.title)).not.toContain(title);
    } finally {
      if (campaignId) await apiAs(request, admin.accessToken, 'DELETE', `/admin/crm/campaigns/${campaignId}`).catch(() => undefined);
      await apiAs(request, admin.accessToken, 'DELETE', `/admin/crm/tiers/${tierId}`).catch(() => undefined);
    }
  });
});
