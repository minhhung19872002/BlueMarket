// Screenshots of the screens Phase 17 changed (bid file, docs/11 "Ảnh minh hoạ"), taken on a running site after a deploy.
// Read-only on the site except one buyer it registers (a 099… number, OTP read through the demo's e2e key) to show the
// voucher wallet; nothing is submitted: the handover dialog and the forced password change are shown, then left.
//
//   cd e2e && npm ci && npx playwright install chromium && cd ..
//   SH_E2E_BASE_URL=https://bluemarket.bluestar.com.vn SH_E2E_OTP_KEY=… \
//   SH_E2E_ADMIN_USER=… SH_E2E_ADMIN_PASSWORD=… \
//   SH_SMOKE_BUYER_USER=… SH_SMOKE_BUYER_PASSWORD=… \   # a sample buyer still on its issued password (mục 33)
//   node tools/screenshots/phase17.cjs
// Output: screenshots/phase17-<date>/ (*.png + INDEX.md); /screenshots/ is not committed.
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..');
const { chromium } = require(require.resolve('@playwright/test', { paths: [path.join(ROOT, 'e2e')] }));
const { registerViaApi } = require(path.join(ROOT, 'e2e', 'helpers.cjs'));

const BASE = (process.env.SH_E2E_BASE_URL || 'http://localhost:18000').replace(/\/$/, '');
const day = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date()).replace(/-/g, '');
const OUT = path.resolve(process.env.SHOT_OUT || path.join(ROOT, 'screenshots', `phase17-${day}`));
const VIEWPORT = { width: 1440, height: 900 };
const shots = [];
const problems = [];

async function settle(page) {
  await page.waitForLoadState('networkidle', { timeout: 15_000 }).catch(() => {});
  await page.waitForTimeout(600);
}

async function context(browser) {
  const ctx = await browser.newContext({ viewport: VIEWPORT, locale: 'vi-VN', timezoneId: 'Asia/Ho_Chi_Minh' });
  await ctx.addInitScript(() => localStorage.setItem('sh_popup_seen', JSON.stringify({ at: Date.now() })));
  return ctx;
}

async function signIn(browser, app, user, password) {
  const page = await (await context(browser)).newPage();
  await page.goto(app === 'web' ? `${BASE}/dang-nhap` : `${BASE}/${app}/`);
  await page.locator('input[aria-label="Tên đăng nhập"], input#username, input[name="username"]').first().fill(user);
  await page.locator('input[aria-label="Mật khẩu"], input[type="password"]').first().fill(password);
  await page.getByTestId('login-submit').click();
  await page.waitForURL((u) => !u.pathname.endsWith('/dang-nhap'), { timeout: 20_000 }).catch(() => {});
  await settle(page);
  return page;
}

/** One screenshot; a failure is noted and the run goes on. */
async function shot(page, file, item, what, act) {
  try {
    if (act) await act();
    await settle(page);
    await page.screenshot({ path: path.join(OUT, file), fullPage: false });
    shots.push({ file, item, what });
    console.log(`✔ ${file}`);
  } catch (e) {
    problems.push(`${file}: ${e.message.split('\n')[0]}`);
    console.log(`✘ ${file}: ${e.message.split('\n')[0]}`);
  }
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const browser = await chromium.launch();
  try {
    // --- Buyer still on an issued password: the web shows only the forced change (mục 33)
    if (process.env.SH_SMOKE_BUYER_USER) {
      const page = await signIn(browser, 'web', process.env.SH_SMOKE_BUYER_USER, process.env.SH_SMOKE_BUYER_PASSWORD);
      await shot(page, 'Muc33_doi-mat-khau-bat-buoc.png', 'Mục 33 (ATTT 1.3a, 1.3đ)', 'Web người mua: tài khoản còn mật khẩu được cấp chỉ thấy màn đổi mật khẩu',
        () => page.getByTestId('forced-password').waitFor({ timeout: 15_000 }));
      await page.context().close();
    } else problems.push('Mục 33: thiếu SH_SMOKE_BUYER_USER');

    // --- A buyer of its own: the voucher wallet shows the tier, its benefits and its vouchers (mục 30)
    try {
      const buyer = await registerViaApi(await (await browser.newContext()).request, 'Người Mua Ảnh P17');
      const page = await signIn(browser, 'web', buyer.phone, buyer.password);
      await shot(page, 'Muc30_kho-voucher-hang-khach-hang.png', 'Mục 30 (UC43, UC62)', 'Kho voucher: hạng khách hàng, quyền lợi và voucher theo hạng',
        () => page.goto(`${BASE}/tai-khoan/voucher`));
      await page.context().close();
    } catch (e) {
      problems.push(`Mục 30: ${e.message.split('\n')[0]}`);
    }

    // --- Admin screens
    const admin = await signIn(browser, 'admin', process.env.SH_E2E_ADMIN_USER, process.env.SH_E2E_ADMIN_PASSWORD);
    await shot(admin, 'Muc36-38_khoa-bi-mat.png', 'Mục 36, 38 (HSMT 3.2.5 d; ATTT 4.4)', 'Chính sách bảo mật → Khoá bí mật: captcha, đăng nhập Google, cổng thanh toán nhập và mã hoá trên giao diện',
      async () => {
        await admin.goto(`${BASE}/admin/chinh-sach-bao-mat`);
        await admin.getByRole('tab', { name: 'Khoá bí mật' }).click();
      });
    await shot(admin, 'Muc36_kiem-tra-mo-ban.png', 'Mục 36', 'Kiểm tra trước mở bán: dòng captcha đỏ khi captcha đang tắt',
      () => admin.goto(`${BASE}/admin/kiem-tra-mo-ban`));
    await shot(admin, 'Muc37_giam-sat-sms.png', 'Mục 37 (mục 7.2)', 'Giám sát SMS tự cập nhật, cảnh báo theo ngưỡng',
      () => admin.goto(`${BASE}/admin/giam-sat-sms`));
    await shot(admin, 'Muc42_mat-khau-ban-giao.png', 'Mục 42 (HSMT 3.1)', 'Xuất dữ liệu bàn giao: hộp nhập mật khẩu bàn giao (gói ZIP AES-256)',
      async () => {
        await admin.goto(`${BASE}/admin/ban-giao-du-lieu`);
        await admin.getByRole('button', { name: /Tạo gói bàn giao/ }).click();
        await admin.getByTestId('handover-password').waitFor();
      });
    await admin.keyboard.press('Escape');
    // Flash sale: the "move slot" dialog of a programme that has not started shows its Vietnam day and hour (L283)
    await shot(admin, 'L283_flash-sale-doi-khung-gio.png', 'L283 (UC59)', 'Flash Sale → Đổi khung giờ: ngày và giờ theo giờ Việt Nam',
      async () => {
        await admin.goto(`${BASE}/admin/crm/flash-sale`);
        await settle(admin);
        const move = admin.getByTestId('flash-move').first();
        await move.click({ timeout: 10_000 });
        await admin.getByRole('dialog').waitFor();
      });
    await admin.keyboard.press('Escape');
  } finally {
    await browser.close();
  }

  const lines = [
    `# Ảnh Phase 17 — ${BASE} (${day})`, '',
    '| Ảnh | Mục | Nội dung |', '|---|---|---|',
    ...shots.map((s) => `| [${s.file}](${s.file}) | ${s.item} | ${s.what} |`),
    '', problems.length ? '## Chưa chụp được' : '', ...problems.map((p) => `- ${p}`),
  ];
  fs.writeFileSync(path.join(OUT, 'INDEX.md'), lines.join('\n') + '\n');
  console.log(`${shots.length} ảnh → ${OUT}`);
  if (problems.length) process.exitCode = 1;
})();
