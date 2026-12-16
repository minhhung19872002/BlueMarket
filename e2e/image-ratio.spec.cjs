// L299 (wave 9): no picture on the buyer pages is drawn stretched or squeezed. The footer's app QR code was drawn
// 82 × 84 on every page (a 92 px box with padding, the global img max-width and the 84 px height attribute) — a skewed
// QR code may not scan, and Lighthouse marks it down. Checks every <img> drawn with object-fit: fill.
//   SH_E2E_BASE_URL=http://localhost:18300 npx playwright test image-ratio.spec.cjs
const { test, expect } = require('@playwright/test');

const guest = { storageState: { cookies: [], origins: [] } };
const PAGES = ['/', '/tim-kiem?q=qua', '/flash-sale', '/tin-tuc', '/ma-giam-gia', '/tai-ung-dung', '/lien-he'];

test.describe('Ảnh không bị kéo méo', () => {
  for (const viewport of [{ width: 375, height: 812 }, { width: 1366, height: 768 }]) {
    test(`${viewport.width} px: mọi ảnh giữ đúng tỉ lệ`, async ({ browser }) => {
      test.setTimeout(180_000);
      const context = await browser.newContext({ ...guest, viewport });
      const page = await context.newPage();
      const skewed = [];
      for (const path of PAGES) {
        await page.goto(path, { waitUntil: 'networkidle' });
        // Lazy images load as they come into view
        await page.evaluate(async () => {
          for (let y = 0; y < document.body.scrollHeight; y += 600) {
            window.scrollTo(0, y);
            await new Promise((r) => setTimeout(r, 100));
          }
        });
        await page.waitForLoadState('networkidle');
        const found = await page.evaluate(() => [...document.images]
          .filter((i) => i.complete && i.naturalWidth > 0 && i.width > 4 && i.height > 4 && getComputedStyle(i).objectFit === 'fill')
          .filter((i) => Math.abs((i.width / i.height) / (i.naturalWidth / i.naturalHeight) - 1) > 0.015)
          .map((i) => `${i.width}×${i.height} (gốc ${i.naturalWidth}×${i.naturalHeight}) alt="${i.alt}" trong .${i.parentElement.className}`));
        skewed.push(...found.map((f) => `${path}: ${f}`));
      }
      await context.close();
      expect(skewed, 'ảnh bị kéo méo').toEqual([]);
    });
  }
});
