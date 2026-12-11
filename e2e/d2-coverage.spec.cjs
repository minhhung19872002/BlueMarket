const path = require('path');
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, apiLogin, registerViaApi, loginInBrowser, shopWithProduct } = require('./helpers.cjs');
const { ADMIN_USER, ADMIN_PASSWORD, HAS_ADMIN, adminSignIn } = require('./f2-helpers.cjs');

// Phase 16 D2: screens that had no Playwright test of their own — the seller's books (UC20–27), the CRM screens
// (UC58–64 lists, UC61 add), news with a comment (UC36–38), the voucher hub (UC35) and the image search (UC29).
const SAMPLE_PNG = path.join(__dirname, 'fixtures', 'sample.png');
const confirmPop = (page) => page.locator('.ant-popconfirm-buttons .ant-btn-primary').click();

test.describe('D2 — màn hình chưa có phép thử', () => {
  test.skip(!HAS_ADMIN, 'needs SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');

  test('UC20–27: người bán lập và duyệt phiếu thu, xem kho, trả hàng, XNT, công nợ, thống kê', async ({ browser, request }) => {
    const admin = await apiLogin(request, ADMIN_USER, ADMIN_PASSWORD);
    const shop = await shopWithProduct(request, admin);
    const page = await (await browser.newContext({ viewport: { width: 1366, height: 768 } })).newPage();
    await page.goto(`${BASE}/seller/`);
    await page.getByLabel('Tên đăng nhập').fill(shop.seller.phone);
    await page.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(shop.seller.password);
    await page.getByTestId('login-submit').click();
    await expect(page.getByRole('menuitem', { name: 'Đơn hàng' })).toBeVisible();

    // UC20: a receipt made on the form, then approved
    const reason = `Thu tiền hàng E2E ${Date.now() % 100000}`;
    await page.goto(`${BASE}/seller/thu-chi`);
    await page.getByTestId('cash-new').click();
    await page.getByLabel('Người nộp tiền').fill('Chị Hoa');
    await page.getByLabel('Lý do').fill(reason);
    await page.getByLabel('Số tiền').fill('250000');
    await page.getByTestId('cash-save').click();
    const row = page.locator('.ant-table-row', { hasText: reason });
    await expect(row).toBeVisible();
    await row.getByRole('button', { name: 'Duyệt' }).click();
    await confirmPop(page);
    await expect(row.getByText('Đã duyệt')).toBeVisible();
    // ... and counted in the statistics
    await page.getByRole('tab', { name: 'Thống kê' }).click();
    await expect(page.getByText(/250\.000/).first()).toBeVisible();

    // UC23–27: each book opens on its data (no error)
    for (const [path, ready] of [
      ['/nhap-hang', page.getByTestId('stock-new')],
      ['/xuat-ban', page.getByTestId('stock-export')],
      ['/phieu-tra-hang', page.locator('.ant-table')],
      ['/xuat-nhap-ton', page.getByTestId('xnt-excel')],
      ['/cong-no', page.locator('.ant-table')],
      ['/thong-ke', page.getByTestId('shop-revenue-chart')],
    ]) {
      await page.goto(`${BASE}/seller${path}`);
      await expect(ready.first(), path).toBeVisible();
      await expect(page.locator('.ant-alert-error'), path).toHaveCount(0);
    }
  });

  test('UC58–64: các màn CRM mở được; thêm trạng thái khách hàng trên form', async ({ page }) => {
    await adminSignIn(page);
    for (const path of ['/crm/khach-hang', '/crm/trang-thai', '/crm/hang', '/crm/chien-dich', '/crm/landing-page', '/crm/flash-sale']) {
      await page.goto(`${BASE}/admin${path}`);
      await expect(page.locator('.ant-table').first(), path).toBeVisible();
      await expect(page.locator('.ant-alert-error'), path).toHaveCount(0);
    }

    const code = `E2E${Date.now() % 1000000}`;
    await page.goto(`${BASE}/admin/crm/trang-thai`);
    await page.getByRole('button', { name: 'Thêm trạng thái' }).click();
    const form = page.getByTestId('crm-status-form');
    await form.getByLabel('Mã', { exact: true }).fill(code);
    await form.getByLabel('Tên', { exact: true }).fill(`Khách E2E ${code}`);
    await page.getByRole('button', { name: 'Lưu' }).click();
    await expect(page.locator('.ant-table-row', { hasText: code })).toBeVisible();
  });

  test('UC36–38: tin tức — danh sách, bài viết có tác giả, bình luận khi đã đăng nhập', async ({ page, request }) => {
    await page.goto(`${BASE}/tin-tuc`);
    await expect(page.getByTestId('news-page')).toBeVisible();
    const first = page.getByTestId('news-page').locator('a[href^="/tin-tuc/"]').first();
    await expect(first).toBeVisible();
    const href = await first.getAttribute('href');

    // A guest reads it and is asked to sign in to comment
    await page.goto(`${BASE}${href}`);
    await expect(page.getByTestId('post-article')).toBeVisible();
    await expect(page.getByTestId('post-author')).toBeVisible();
    await expect(page.getByTestId('post-comments').getByRole('link', { name: 'Đăng nhập' })).toBeVisible();

    // A member comments
    const member = await registerViaApi(request, 'Người Đọc Tin E2E');
    await loginInBrowser(page, member);
    await page.goto(`${BASE}${href}`);
    const text = `Bài viết hữu ích, cảm ơn ban tổ chức ${Date.now() % 100000}`;
    await page.getByRole('textbox', { name: 'Bình luận' }).fill(text);
    await page.getByTestId('post-comment-send').click();
    await expect(page.getByTestId('post-comments').getByText(text)).toBeVisible();
  });

  test('UC35: trung tâm voucher — tìm theo tên shop, lấy mã, mua ngay', async ({ page, request }) => {
    const admin = await apiLogin(request, ADMIN_USER, ADMIN_PASSWORD);
    const shop = await shopWithProduct(request, admin);
    const code = `HUB${Date.now() % 1000000}`;
    const now = Date.now();
    await apiAs(request, shop.token, 'POST', `/seller/shops/${shop.shopId}/vouchers`, {
      code, name: 'Giảm 15k Chợ Tết', type: 'Amount', discountValue: 15_000, discountPercentBp: 0, maxDiscount: null, minOrder: 50_000,
      audience: 'Everyone', categoryIds: [], productIds: [], startAt: new Date(now - 60_000).toISOString(),
      endAt: new Date(now + 86_400_000).toISOString(), totalQuota: null, perUserLimit: 1, isPublic: true, channel: 'All',
    });
    const buyer = await registerViaApi(request, 'Người Săn Voucher E2E');
    await loginInBrowser(page, buyer);

    await page.goto(`${BASE}/ma-giam-gia`);
    await expect(page.getByTestId('voucher-hub')).toBeVisible();
    await page.getByLabel('Tìm voucher').fill(code);
    await page.getByLabel('Tìm voucher').press('Enter');
    const card = page.getByTestId('vh-voucher').filter({ hasText: 'Giảm 15k Chợ Tết' }).first();
    await expect(card).toBeVisible();
    await card.getByTestId('vh-claim').click();
    await expect(card.getByTestId('vh-claim')).toHaveText('Đã lưu');
    await expect(card.getByTestId('vh-claim')).toBeDisabled();
    // Saved to the wallet (UC43)
    const wallet = await apiAs(request, (await apiLogin(request, buyer.phone, buyer.password)).accessToken, 'GET', '/account/vouchers?tab=Valid');
    expect(JSON.stringify(wallet)).toContain(code);
    await card.getByTestId('vh-buy').click();
    await expect(page).not.toHaveURL(/\/ma-giam-gia/);
  });

  test('UC29: tìm kiếm theo ảnh — tải ảnh lên, dịch vụ trả lời, trang hiện kết quả hoặc gợi ý', async ({ page }) => {
    await page.goto(`${BASE}/tim-kiem-theo-anh`);
    await expect(page.getByTestId('image-search-page')).toBeVisible();
    const answered = page.waitForResponse((r) => new URL(r.url()).pathname === '/api/search/image' && r.request().method() === 'POST');
    await page.getByTestId('image-search-input').setInputFiles(SAMPLE_PNG);
    const res = await answered;
    expect(res.status(), await res.text()).toBe(200);
    await expect(page.getByRole('img', { name: 'Ảnh bạn đã chọn' })).toBeVisible();
    await expect(page.locator('.product-grid-section, .sh-empty').first()).toBeVisible();
  });
});
