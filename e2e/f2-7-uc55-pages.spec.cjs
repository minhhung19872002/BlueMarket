// Phase 15 F.2 scenario 7 (A2): the 8 customer-care items of UC55 open on the buyer site — help center + 7 guide /
// policy pages, each reached from the footer link a visitor would click.
//   SH_E2E_BASE_URL=http://localhost:18000 npx playwright test f2-7-uc55-pages.spec.cjs
const { test, expect } = require('@playwright/test');
const { BASE } = require('./helpers.cjs');

const guest = { storageState: { cookies: [], origins: [] } };

// The privacy policy may have its own page (chinh-sach-quyen-rieng-tu); older seeds only have chinh-sach-bao-mat
const PRIVACY = ['chinh-sach-quyen-rieng-tu', 'chinh-sach-bao-mat'];
const PAGES = ['huong-dan-mua-hang', 'huong-dan-ban-hang', 'chinh-sach-tra-hang', 'chinh-sach-thanh-toan', 'chinh-sach-bao-hanh',
  'dieu-khoan-su-dung'];

async function privacySlug(request) {
  for (const slug of PRIVACY) {
    const res = await request.get(`${BASE}/api/cms/${slug}`);
    if (res.ok()) return slug;
  }
  throw new Error(`Không có trang quyền riêng tư (${PRIVACY.join(' / ')})`);
}

test.describe('F.2-7 — 8 mục UC55 mở được trên web', () => {
  test('Trung tâm trợ giúp có chủ đề và ô tìm câu hỏi', async ({ browser }) => {
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.goto(`${BASE}/tro-giup`);
    await expect(page.getByRole('heading', { level: 1 })).toContainText('giúp gì');
    await expect(page.getByTestId('help-tile').first()).toBeVisible();
    await expect(page.getByTestId('help-search').first()).toBeVisible();
    await context.close();
  });

  test('7 trang hướng dẫn / chính sách: API trả nội dung, trang hiện tiêu đề và thân bài', async ({ browser, request }) => {
    const slugs = [...PAGES, await privacySlug(request)];
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    for (const slug of slugs) {
      const res = await request.get(`${BASE}/api/cms/${slug}`);
      expect(res.status(), `GET /api/cms/${slug}`).toBe(200);
      const cms = (await res.json()).data;
      expect(cms.title, slug).toBeTruthy();
      expect((cms.content ?? '').length, `${slug} có nội dung`).toBeGreaterThan(50);

      await page.goto(`${BASE}/trang/${slug}`);
      const article = page.getByTestId('cms-page');
      await expect(article, slug).toBeVisible();
      await expect(article.getByRole('heading', { level: 1 })).toHaveText(cms.title);
      await expect(page.getByText('Không tìm thấy trang.')).toHaveCount(0);
    }
    await context.close();
  });

  test('Chân trang dẫn tới các trang UC55', async ({ browser }) => {
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.goto(`${BASE}/`);
    const footer = page.locator('footer');
    await expect(footer.locator('a[href="/tro-giup"]').first()).toBeAttached();
    for (const slug of PAGES) await expect(footer.locator(`a[href="/trang/${slug}"]`).first(), slug).toBeAttached();
    // Clicking a footer link opens the page in place (the visitor's path)
    await footer.locator('a[href="/trang/chinh-sach-bao-hanh"]').first().click();
    await expect(page).toHaveURL(/\/trang\/chinh-sach-bao-hanh$/);
    await expect(page.getByTestId('cms-page')).toBeVisible();
    await context.close();
  });
});
