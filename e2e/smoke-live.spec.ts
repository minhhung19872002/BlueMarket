// Phase 15 F.3 — smoke test of the running demo site, after each deploy. Read-mostly: at most ONE test order (COD,
// note SMOKE-TEST) that is cancelled right away; no real SMS (no OTP step at all); accounts only from the environment.
//
//   cd e2e
//   SH_E2E_BASE_URL=https://bluemarket.bluestar.com.vn \
//   SH_SMOKE_BUYER_USER=… SH_SMOKE_BUYER_PASSWORD=… \
//   SH_SMOKE_SELLER_USER=… SH_SMOKE_SELLER_PASSWORD=… \
//   SH_E2E_ADMIN_USER=… SH_E2E_ADMIN_PASSWORD=… \
//   npx playwright test smoke-live.spec.ts
//
// playwright.config.cjs picks this file up only when the base URL is the live site (or SH_E2E_LIVE=1), so the default
// run on the Docker stack never touches it. Optional: SH_SMOKE_ORDER=0 skips the test order.
import { test, expect, type APIRequestContext, type Page } from '@playwright/test';

const BASE = (process.env.SH_E2E_BASE_URL || 'https://bluemarket.bluestar.com.vn').replace(/\/$/, '');
const env = (name: string) => process.env[name] || '';
const BUYER = { user: env('SH_SMOKE_BUYER_USER'), password: env('SH_SMOKE_BUYER_PASSWORD') };
const SELLER = { user: env('SH_SMOKE_SELLER_USER'), password: env('SH_SMOKE_SELLER_PASSWORD') };
const ADMIN = { user: env('SH_E2E_ADMIN_USER'), password: env('SH_E2E_ADMIN_PASSWORD') };
const guest = { storageState: { cookies: [], origins: [] } };

// Never run twice: a retry would place a second test order
test.describe.configure({ retries: 0 });
test.setTimeout(90_000);

async function getData<T = any>(request: APIRequestContext, path: string): Promise<T> {
  const res = await request.get(`${BASE}/api${path}`);
  expect(res.status(), `GET /api${path}`).toBe(200);
  return (await res.json()).data as T;
}

async function signIn(page: Page, path: string, user: string, password: string) {
  await page.goto(`${BASE}${path}`);
  await page.getByLabel('Tên đăng nhập').fill(user);
  await page.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(password);
  await page.getByTestId('login-submit').click();
}

test.describe('F.3 — hạ tầng & bảo mật', () => {
  test('HTTPS, HSTS và security headers', async ({ request }) => {
    expect(BASE.startsWith('https://'), 'site chạy HTTPS').toBe(true);
    const res = await request.get(`${BASE}/`);
    expect(res.status()).toBe(200);
    const h = res.headers();
    expect(h['strict-transport-security'], 'HSTS').toMatch(/max-age=\d{7,}/);
    expect(h['x-content-type-options']).toBe('nosniff');
    expect(h['x-frame-options']?.toUpperCase()).toMatch(/SAMEORIGIN|DENY/);
    expect(h['referrer-policy']).toBeTruthy();
    expect(h['content-security-policy'], 'CSP').toContain("default-src 'self'");
    // Plain HTTP is redirected to HTTPS
    const plain = await request.get(BASE.replace('https://', 'http://') + '/', { maxRedirects: 0 }).catch(() => null);
    if (plain) expect([301, 302, 307, 308], 'http → https').toContain(plain.status());
    // The API answers carry the same baseline
    const api = await request.get(`${BASE}/api/site`);
    expect(api.headers()['strict-transport-security']).toBeTruthy();
    expect(api.headers()['x-content-type-options']).toBe('nosniff');
  });

  test('/health/ready và GET /api/app/config', async ({ request }) => {
    expect((await request.get(`${BASE}/health/ready`)).status()).toBe(200);
    const config = await getData(request, '/app/config');
    expect(config.minVersion).toBeTruthy();
    expect(config.idleTimeoutMinutes).toBeGreaterThan(0);
    expect(config.passwordRules).toBeTruthy();
    expect(Array.isArray(config.features)).toBe(true);
  });

  test('AASA và assetlinks.json trả đúng', async ({ request }) => {
    const aasa = await request.get(`${BASE}/.well-known/apple-app-site-association`, { maxRedirects: 0 });
    expect(aasa.status()).toBe(200);
    expect(aasa.headers()['content-type']).toContain('application/json');
    const applinks = (await aasa.json()).applinks;
    const appIds: string[] = applinks.details.flatMap((d: any) => d.appIDs ?? (d.appID ? [d.appID] : []));
    expect(appIds.some((id) => id.endsWith('.vn.com.bluestar.chotetcongdoan')), 'appID').toBe(true);
    // A real Apple Team ID, not the placeholder of the repo
    expect(appIds.some((id) => id.startsWith('TEAMID.')), 'AASA còn TEAMID giữ chỗ').toBe(false);

    const links = await request.get(`${BASE}/.well-known/assetlinks.json`, { maxRedirects: 0 });
    expect(links.status()).toBe(200);
    expect(links.headers()['content-type']).toContain('application/json');
    const statements = await links.json();
    const android = statements.find((s: any) => s.target?.namespace === 'android_app');
    expect(android.target.package_name).toBe('vn.com.bluestar.chotetcongdoan');
    expect(android.relation).toContain('delegate_permission/common.handle_all_urls');
    const fingerprints: string[] = android.target.sha256_cert_fingerprints;
    expect(fingerprints.length).toBeGreaterThan(0);
    expect(fingerprints.every((f) => /^([0-9A-F]{2}:){31}[0-9A-F]{2}$/.test(f)), 'định dạng SHA-256').toBe(true);
    expect(fingerprints.some((f) => /^(00:){31}00$/.test(f)), 'assetlinks còn vân tay giữ chỗ').toBe(false);
  });

  test('Không lộ Swagger, Hangfire, /metrics ra Internet', async ({ request }) => {
    // A path the gateway does not route to the API falls to the buyer SPA (index.html) — that is fine, the tool
    // itself must not answer
    const notTool = async (path: string, marker: RegExp) => {
      const res = await request.get(`${BASE}${path}`, { maxRedirects: 0 });
      const body = await res.text();
      expect(body, `${path} lộ ra ngoài`).not.toMatch(marker);
      return res.status();
    };
    await notTool('/swagger/index.html', /swagger-ui/i);
    await notTool('/swagger/v1/swagger.json', /"openapi"|"swagger"\s*:/);
    await notTool('/api/swagger/v1/swagger.json', /"openapi"|"swagger"\s*:/);
    await notTool('/metrics', /# (HELP|TYPE) /);
    await notTool('/api/metrics', /# (HELP|TYPE) /);
    // The Hangfire dashboard lives at /api/admin/jobs and needs a one-time ticket of a signed-in admin
    for (const path of ['/hangfire', '/api/admin/jobs', '/api/admin/jobs/recurring']) {
      const status = await notTool(path, /hangfire/i);
      if (path.startsWith('/api/')) expect([301, 302, 401, 403, 404], path).toContain(status);
    }
  });

  test('Không còn nhãn mã UC trên màn hình (bỏ từ 09/12/2026)', async ({ browser }) => {
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.goto(`${BASE}/`);
    await expect(page.locator('footer')).toBeVisible();
    await expect(page.locator('[data-testid="uc-badge"], .uc-badge')).toHaveCount(0);
    await context.close();
  });
});

test.describe('F.3 — trang người mua (chỉ đọc)', () => {
  test('Trang chủ → tìm kiếm → chi tiết sản phẩm → trang shop', async ({ browser, request }) => {
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    const errors: string[] = [];
    page.on('response', (r) => { if (r.status() >= 500 && r.url().startsWith(BASE)) errors.push(`${r.status()} ${r.url()}`); });

    await page.goto(`${BASE}/`);
    await expect(page.locator('footer')).toBeVisible();

    const result = await getData(request, '/search/products?inStock=true&pageSize=20&page=1');
    expect(result.totalCount, 'có sản phẩm đang bán').toBeGreaterThan(0);
    const card = result.items[0];
    await page.goto(`${BASE}/tim-kiem?q=${encodeURIComponent(card.name.split(' ').slice(0, 2).join(' '))}`);
    await expect(page.locator('a[href*="/san-pham/"]').first()).toBeVisible({ timeout: 15_000 });

    const product = await getData(request, `/products/${card.id}`);
    await page.goto(`${BASE}/san-pham/${card.id}`);
    await expect(page.getByRole('heading', { level: 1 })).toContainText(product.name.slice(0, 20));
    await page.goto(`${BASE}/shop/${product.shop.slug}`);
    await expect(page.getByText(product.shop.name).first()).toBeVisible();
    expect(errors, 'không có lỗi 5xx').toEqual([]);
    await context.close();
  });

  test('Tin tức: danh sách và một bài', async ({ browser, request }) => {
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.goto(`${BASE}/tin-tuc`);
    const first = page.locator('a[href^="/tin-tuc/"]').first();
    await expect(first).toBeVisible({ timeout: 15_000 });
    await first.click();
    await expect(page).toHaveURL(/\/tin-tuc\/.+/);
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await context.close();
    expect((await request.get(`${BASE}/api/site`)).status()).toBe(200);
  });

  test('8 mục UC55 mở được', async ({ browser, request }) => {
    let privacy = 'chinh-sach-bao-mat';
    if ((await request.get(`${BASE}/api/cms/chinh-sach-quyen-rieng-tu`)).ok()) privacy = 'chinh-sach-quyen-rieng-tu';
    const slugs = ['huong-dan-mua-hang', 'huong-dan-ban-hang', 'chinh-sach-tra-hang', 'chinh-sach-thanh-toan', 'chinh-sach-bao-hanh',
      privacy, 'dieu-khoan-su-dung'];
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.goto(`${BASE}/tro-giup`);
    await expect(page.getByTestId('help-tile').first()).toBeVisible();
    for (const slug of slugs) {
      await page.goto(`${BASE}/trang/${slug}`);
      await expect(page.getByTestId('cms-page'), slug).toBeVisible();
      await expect(page.getByText('Không tìm thấy trang.')).toHaveCount(0);
    }
    await context.close();
  });
});

test.describe('F.3 — đăng nhập 3 phân hệ', () => {
  test('Sàn (người mua)', async ({ browser }) => {
    test.skip(!BUYER.user || !BUYER.password, 'Bỏ qua: chưa đặt SH_SMOKE_BUYER_USER / SH_SMOKE_BUYER_PASSWORD');
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.goto(`${BASE}/dang-nhap`);
    await page.locator('input[aria-label="Tên đăng nhập"]').fill(BUYER.user);
    await page.locator('input[aria-label="Mật khẩu"]').fill(BUYER.password);
    await page.getByTestId('login-submit').click();
    await expect(page.getByTestId('user-menu')).toBeVisible({ timeout: 20_000 });
    await context.close();
  });

  test('Kênh Người Bán', async ({ browser }) => {
    test.skip(!SELLER.user || !SELLER.password, 'Bỏ qua: chưa đặt SH_SMOKE_SELLER_USER / SH_SMOKE_SELLER_PASSWORD');
    const context = await browser.newContext({ ...guest, viewport: { width: 1366, height: 768 } });
    const page = await context.newPage();
    await signIn(page, '/seller/', SELLER.user, SELLER.password);
    await expect(page.getByTestId('user-menu')).toBeVisible({ timeout: 20_000 });
    await context.close();
  });

  test('Quản trị', async ({ browser }) => {
    test.skip(!ADMIN.user || !ADMIN.password, 'Bỏ qua: chưa đặt SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
    const context = await browser.newContext({ ...guest, viewport: { width: 1366, height: 768 } });
    const page = await context.newPage();
    await signIn(page, '/admin/', ADMIN.user, ADMIN.password);
    // A 2FA step (if the account has it) or the IP whitelist would stop here: report it, do not work around it
    await expect(page.getByTestId('user-menu'), 'đăng nhập quản trị (2FA / whitelist IP?)').toBeVisible({ timeout: 20_000 });
    await context.close();
  });
});

test.describe('F.3 — một đơn thử COD rồi huỷ', () => {
  test('Đặt 1 đơn COD ghi chú SMOKE-TEST → huỷ ngay', async ({ request }) => {
    test.skip(!BUYER.user || !BUYER.password, 'Bỏ qua: chưa đặt SH_SMOKE_BUYER_USER / SH_SMOKE_BUYER_PASSWORD');
    test.skip(process.env.SH_SMOKE_ORDER === '0', 'Bỏ qua: SH_SMOKE_ORDER=0');
    const login = await request.post(`${BASE}/api/auth/login`, { data: { identifier: BUYER.user, password: BUYER.password } });
    expect(login.status(), 'đăng nhập người mua thử').toBe(200);
    const token = (await login.json()).data.accessToken as string;
    const call = async (method: string, path: string, data?: unknown, headers: Record<string, string> = {}) => {
      const res = await request.fetch(`${BASE}/api${path}`, { method, data, headers: { Authorization: `Bearer ${token}`, ...headers } });
      expect(res.ok(), `${method} ${path} → ${res.status()} ${res.ok() ? '' : await res.text()}`).toBe(true);
      return (await res.json()).data;
    };
    const addresses = await call('GET', '/account/addresses');
    test.skip(!Array.isArray(addresses) || addresses.length === 0, 'Bỏ qua: tài khoản thử chưa có địa chỉ giao hàng');

    // The cheapest in-stock product without variants
    const result = await getData(request, '/search/products?inStock=true&sort=PriceAsc&pageSize=30&page=1');
    let product: any = null;
    for (const card of result.items) {
      const p = await getData(request, `/products/${card.id}`);
      if (p.purchasable && p.tiers.length === 0 && p.skus[0]?.available > 0) { product = p; break; }
    }
    expect(product, 'có sản phẩm COD mua được').not.toBeNull();

    // Checkout takes every selected cart line, whatever shops the request lists: deselect what the account already
    // had (put back at the end) so that only the test line is ordered
    const before = await call('GET', '/cart');
    const wasSelected: string[] = before.shops.flatMap((sh: any) => sh.lines).filter((l: any) => l.isSelected).map((l: any) => l.skuId);
    await call('PUT', '/cart/selection', { shopId: null, selected: false });
    await call('POST', '/cart/items', { skuId: product.skus[0].id, quantity: 1 });
    try {
      const checkout = {
        addressId: null, shops: [{ shopId: product.shop.id, voucherCode: null, carrierCode: null, note: 'SMOKE-TEST' }],
        platformVoucherCode: null, freeshipVoucherCode: null, useCoins: false, paymentMethod: 'Cod',
      };
      const quote = await call('POST', '/checkout/quote', checkout);
      expect(quote.shops.length, 'chỉ đơn thử được thanh toán').toBe(1);
      const placed = await call('POST', '/checkout', { checkout, expectedGrandTotal: quote.grandTotal },
        { 'Idempotency-Key': `smoke-live-${Date.now()}` });
      const codes: string[] = placed.orders.map((o: any) => o.code);
      try {
        expect(codes.length).toBe(1);
        const order = await call('GET', `/orders/${codes[0]}`);
        expect(order.status).toBe('PendingConfirmation');
      } finally {
        // Cancel every order placed, whatever happens above: the live site must not keep a test order
        const reasons: string[] = await call('GET', '/orders/cancel-reasons');
        for (const code of codes) await call('POST', `/orders/${code}/cancel`, { reason: reasons[0] ?? 'Đơn kiểm thử SMOKE-TEST' });
      }
      const after = await call('GET', `/orders/${codes[0]}`);
      expect(after.status).toBe('Cancelled');
    } finally {
      for (const skuId of wasSelected) await call('PUT', `/cart/items/${skuId}`, { selected: true });
    }
  });
});
