// Phase 15 F.2 scenario 5 — ATTT cấp độ 2 (QĐ 742, SPEC 6): lockout after N wrong passwords (1.4), forced password
// change for a default / expired password (1.3a, 1.3đ-e), admin IP whitelist (2.2), idle session timeout (2.1).
//   SH_E2E_BASE_URL=http://localhost:18000 SH_E2E_ADMIN_USER=... SH_E2E_ADMIN_PASSWORD=... npx playwright test f2-5-attt.spec.cjs
// The IP whitelist case also calls the API port directly (SH_E2E_API_URL, default http://127.0.0.1:18080 of
// docker-compose.yml) so the request can come from another address than the gateway's.
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, apiLogin, registerViaApi, loginInBrowser } = require('./helpers.cjs');
const { HAS_ADMIN, adminLogin, getParam, runId } = require('./f2-helpers.cjs');

const API_DIRECT = process.env.SH_E2E_API_URL || 'http://127.0.0.1:18080';
const guest = { storageState: { cookies: [], origins: [] } };
const strongPassword = () => `Ct-Attt-${runId()}-9a`;

/** A staff account created by the platform admin (UC03): temporary password, must change it at first sign-in. */
async function newStaff(request, admin, roleCode, fullName) {
  const roles = await apiAs(request, admin.accessToken, 'GET', '/admin/roles');
  const role = roles.find((r) => r.code === roleCode);
  const id = runId().toLowerCase();
  const phone = `097${String(require('node:crypto').randomInt(0, 10_000_000)).padStart(7, '0')}`;
  const created = await apiAs(request, admin.accessToken, 'POST', '/admin/users/staff', {
    fullName, phone, email: `e2e.${id}@example.test`, username: `e2e_${id}`.slice(0, 30), department: 'Kiểm thử', position: null,
    roleIds: [role.id], sendCredentials: false,
  });
  return { userId: created.userId, phone, password: created.temporaryPassword, fullName };
}

test.describe('F.2-5 — ATTT: khoá đăng nhập sai', () => {
  test('Sai mật khẩu N lần → báo số lần còn lại → khoá, mật khẩu đúng cũng bị từ chối', async ({ request }) => {
    const user = await registerViaApi(request, 'Người Dùng Thử Khoá');
    const login = (password) => request.post(`${BASE}/api/auth/login`, { data: { identifier: user.phone, password } });
    // N from the security policy (AUTH.MAX_FAILED_LOGIN), read through the remaining-tries message of the first failure
    const first = await login('Sai-mat-khau-1');
    expect(first.status()).toBe(401);
    const firstMessage = (await first.json()).message;
    const left = Number(firstMessage.match(/còn (\d+) lần thử/)?.[1]);
    expect(left, firstMessage).toBeGreaterThan(0);
    for (let i = left; i >= 1; i--) {
      const res = await login(`Sai-mat-khau-${i}x`);
      expect(res.status()).toBe(401);
      const message = (await res.json()).message;
      if (i > 1) expect(message).toContain(`còn ${i - 1} lần thử`);
      else expect(message).toContain('tạm khoá');
    }
    const right = await login(user.password);
    expect(right.status(), 'mật khẩu đúng cũng bị từ chối khi đang khoá').toBe(401);
    expect((await right.json()).message).toMatch(/tạm khoá.*\d+ phút/);
  });

  test('Trang đăng nhập web hiện thông báo khoá', async ({ browser, request }) => {
    const user = await registerViaApi(request, 'Người Dùng Thử Khoá Web');
    for (let i = 0; i < 10; i++) {
      const res = await request.post(`${BASE}/api/auth/login`, { data: { identifier: user.phone, password: `Sai-${i}` } });
      if ((await res.json()).message?.includes('tạm khoá')) break;
    }
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.goto(`${BASE}/dang-nhap`);
    await page.locator('input[aria-label="Tên đăng nhập"]').fill(user.phone);
    await page.locator('input[aria-label="Mật khẩu"]').fill(user.password);
    await page.getByTestId('login-submit').click();
    await expect(page.getByText(/tạm khoá do đăng nhập sai nhiều lần/)).toBeVisible();
    await expect(page.getByTestId('user-menu')).toHaveCount(0);
    await context.close();
  });
});

test.describe('F.2-5 — ATTT: bắt đổi mật khẩu', () => {
  test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
  test.setTimeout(120_000);

  // An expired password and a default (temporary) one go through the same gate: the login sets mustChangePassword,
  // the token carries pcr=true and every API but the password change answers 403 until it is changed. A fresh
  // account cannot be made "older than N days" without touching the clock, so the expiry itself is checked through
  // the policy (SECURITY.PASSWORD_MAX_AGE_DAYS_STAFF) and the expiry date the server computes for the account.
  test('Mật khẩu khởi tạo → mọi API bị chặn tới khi đổi; chính sách hết hạn áp cho tài khoản quản trị', async ({ browser, request }) => {
    const admin = await adminLogin(request);
    const staff = await newStaff(request, admin, 'TLD_OPERATOR', 'Nhân Viên Đổi Mật Khẩu');

    const first = await apiLogin(request, staff.phone, staff.password);
    expect(first.user.mustChangePassword).toBe(true);
    const blocked = await request.get(`${BASE}/api/admin/orders?pageSize=1`, { headers: { Authorization: `Bearer ${first.accessToken}` } });
    expect(blocked.status()).toBe(403);
    expect((await blocked.json()).message).toContain('đổi mật khẩu');

    // In the admin site the forced change screen is the only one shown
    const context = await browser.newContext({ ...guest, viewport: { width: 1366, height: 768 } });
    const page = await context.newPage();
    await page.goto(`${BASE}/admin/`);
    await page.getByLabel('Tên đăng nhập').fill(staff.phone);
    await page.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(staff.password);
    await page.getByTestId('login-submit').click();
    await expect(page.getByText('Bạn cần đổi mật khẩu khởi tạo trước khi sử dụng trang quản trị.')).toBeVisible();
    const fresh = strongPassword();
    await page.getByLabel('Mật khẩu hiện tại').fill(staff.password);
    await page.getByLabel('Mật khẩu mới', { exact: true }).fill(fresh);
    await page.getByLabel('Xác nhận mật khẩu mới').fill(fresh);
    await page.getByRole('button', { name: 'Đổi mật khẩu' }).click();
    // Signed out after the change: sign in again with the new password → the admin site opens
    await expect(page.getByTestId('login-submit')).toBeVisible({ timeout: 15_000 });
    await page.getByLabel('Tên đăng nhập').fill(staff.phone);
    await page.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(fresh);
    await page.getByTestId('login-submit').click();
    await expect(page.getByTestId('user-menu')).toBeVisible({ timeout: 20_000 });
    await context.close();

    const second = await apiLogin(request, staff.phone, fresh);
    expect(second.user.mustChangePassword).toBe(false);
    expect((await request.get(`${BASE}/api/admin/orders?pageSize=1`, { headers: { Authorization: `Bearer ${second.accessToken}` } })).status()).toBe(200);
    // The old (temporary) password no longer works, the last ones cannot be reused
    expect((await request.post(`${BASE}/api/auth/login`, { data: { identifier: staff.phone, password: staff.password } })).status()).toBe(401);
    const reuse = await request.put(`${BASE}/api/account/password`,
      { headers: { Authorization: `Bearer ${second.accessToken}` }, data: { currentPassword: fresh, newPassword: fresh } });
    expect(reuse.status()).toBe(400);

    // Expiry policy: staff passwords expire after SECURITY.PASSWORD_MAX_AGE_DAYS_STAFF days, counted from this change
    const maxAge = Number((await getParam(request, admin, 'SECURITY.PASSWORD_MAX_AGE_DAYS_STAFF')).value);
    expect(maxAge, 'mật khẩu quản trị có thời hạn').toBeGreaterThan(0);
    const me = await apiAs(request, second.accessToken, 'GET', '/account/me');
    expect(me.passwordExpiry, 'máy chủ tính ngày hết hạn').toBeTruthy();
    const expected = Date.now() + maxAge * 86_400_000;
    expect(Math.abs(new Date(me.passwordExpiry.expiresAt).getTime() - expected)).toBeLessThan(10 * 60_000);

    // UC03: the admin resets the password → temporary password, the gate is back, every session cut
    const reset = await apiAs(request, admin.accessToken, 'POST', `/admin/users/${staff.userId}/reset-password`);
    expect(reset.temporaryPassword).toBeTruthy();
    expect((await request.get(`${BASE}/api/account/me`, { headers: { Authorization: `Bearer ${second.accessToken}` } })).status()).toBe(401);
    const third = await apiLogin(request, staff.phone, reset.temporaryPassword);
    expect(third.user.mustChangePassword).toBe(true);
    expect((await request.get(`${BASE}/api/admin/orders?pageSize=1`, { headers: { Authorization: `Bearer ${third.accessToken}` } })).status()).toBe(403);
    await apiAs(request, third.accessToken, 'PUT', '/account/password', { currentPassword: reset.temporaryPassword, newPassword: strongPassword() });
  });
});

test.describe('F.2-5 — ATTT: giới hạn IP quản trị', () => {
  test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
  // The whitelist is global: keep this test alone in its describe and remove every rule it adds in finally
  test.describe.configure({ mode: 'serial' });

  test('Địa chỉ ngoài danh sách bị chặn ở /api/admin, không tự khoá được mình, gỡ quy tắc thì mở lại', async ({ request }) => {
    const admin = await adminLogin(request);
    const auth = { Authorization: `Bearer ${admin.accessToken}` };
    const rules = await apiAs(request, admin.accessToken, 'GET', '/admin/security/ip-rules');
    expect(rules.yourIp).toBeTruthy();
    const added = [];
    try {
      // Self-lockout guard: a list that would leave out the caller's own address is refused
      if (rules.items.filter((r) => r.isActive).length === 0) {
        const self = await request.post(`${BASE}/api/admin/security/ip-rules`,
          { headers: auth, data: { cidr: '203.0.113.0/24', note: 'E2E tự khoá', isActive: true } });
        expect(self.status()).toBe(409);
        expect(await self.text()).toContain('SELF_LOCKOUT');
      }
      // Allow the gateway's address (ours) only
      const mine = rules.yourIp.includes(':') ? `${rules.yourIp}/128` : `${rules.yourIp}/32`;
      if (!rules.items.some((r) => r.isActive && r.cidr === mine)) {
        added.push(await apiAs(request, admin.accessToken, 'POST', '/admin/security/ip-rules', { cidr: mine, note: `E2E ${runId()}`, isActive: true }));
      }
      // Through the gateway we are still in
      expect((await request.get(`${BASE}/api/admin/system-parameters?group=SITE`, { headers: auth })).status()).toBe(200);
      // From another address (trusted proxy hop on the API port, X-Forwarded-For = a documentation address): refused,
      // before authentication — even with a valid admin token
      const outside = await request.get(`${API_DIRECT}/api/admin/system-parameters?group=SITE`,
        { headers: { ...auth, 'X-Forwarded-For': '198.51.100.7' } });
      expect(outside.status(), `${API_DIRECT} với X-Forwarded-For lạ`).toBe(403);
      expect((await outside.json()).message).toContain('không được phép truy cập phân hệ quản trị');
      // The buyer API is not concerned by the admin whitelist
      expect((await request.get(`${API_DIRECT}/api/site`, { headers: { 'X-Forwarded-For': '198.51.100.7' } })).status()).toBe(200);
    } finally {
      for (const id of added) await apiAs(request, admin.accessToken, 'DELETE', `/admin/security/ip-rules/${id}`);
    }
    // Rule removed: the other address gets in again (the list is back to what it was)
    const back = await apiAs(request, admin.accessToken, 'GET', '/admin/security/ip-rules');
    expect(back.items.length).toBe(rules.items.length);
    if (rules.items.filter((r) => r.isActive).length === 0) {
      const open = await request.get(`${API_DIRECT}/api/admin/system-parameters?group=SITE`,
        { headers: { ...auth, 'X-Forwarded-For': '198.51.100.7' } });
      expect(open.status()).toBe(200);
    }
  });
});

test.describe('F.2-5 — ATTT: hết phiên khi không thao tác', () => {
  test.setTimeout(120_000);

  // SECURITY.IDLE_TIMEOUT_MINUTES stays as configured (changing it would cut the sessions of the parallel specs): the
  // page clock is moved past it instead
  test('Web người mua: quá thời gian chờ → cảnh báo → đóng phiên, về trang đăng nhập', async ({ browser, request }) => {
    const minutes = (await (await request.get(`${BASE}/api/app/config`)).json()).data.idleTimeoutMinutes;
    expect(minutes, 'SECURITY.IDLE_TIMEOUT_MINUTES bật').toBeGreaterThan(0);
    const user = await registerViaApi(request, 'Người Dùng Hết Phiên');
    const context = await browser.newContext(guest);
    const page = await context.newPage();
    await page.clock.install();
    await loginInBrowser(page, user);
    // The idle timer starts once the account (with SECURITY.IDLE_TIMEOUT_MINUTES) is loaded: moving the clock before
    // that would only start the timer from the new time
    const meLoaded = page.waitForResponse((r) => new URL(r.url()).pathname.endsWith('/api/account/me') && r.ok());
    await page.goto(`${BASE}/tai-khoan/ho-so`);
    await expect(page.getByTestId('user-menu')).toBeVisible();
    await meLoaded;
    // The name filled in from the account comes from an effect of the same render as the idle timer's: once it shows, the
    // timer is running (L254)
    await expect(page.getByLabel('Họ và tên')).not.toHaveValue('');
    // One minute before the end: the warning with "Tiếp tục"
    await page.clock.fastForward((minutes * 60 - 55) * 1000);
    await expect(page.getByTestId('confirm-dialog')).toBeVisible({ timeout: 10_000 });
    await page.clock.fastForward(65_000);
    await expect(page).toHaveURL(/\/dang-nhap/, { timeout: 15_000 });
    await expect(page.getByText('Phiên đăng nhập đã kết thúc do không thao tác').first()).toBeVisible();
    await expect(page.getByTestId('user-menu')).toHaveCount(0);
    await context.close();
  });

  test('Quản trị: quá thời gian chờ → "Phiên làm việc đã kết thúc"', async ({ browser, request }) => {
    test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
    const minutes = (await (await request.get(`${BASE}/api/app/config`)).json()).data.idleTimeoutMinutes;
    const context = await browser.newContext({ ...guest, viewport: { width: 1366, height: 768 } });
    const page = await context.newPage();
    await page.clock.install();
    await page.goto(`${BASE}/admin/`);
    await page.getByLabel('Tên đăng nhập').fill(process.env.SH_E2E_ADMIN_USER);
    await page.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(process.env.SH_E2E_ADMIN_PASSWORD);
    await page.getByTestId('login-submit').click();
    await expect(page.getByTestId('user-menu')).toBeVisible({ timeout: 20_000 });
    await page.clock.fastForward((minutes * 60 - 55) * 1000);
    await expect(page.getByText('Phiên làm việc sắp hết')).toBeVisible({ timeout: 10_000 });
    await page.clock.fastForward(65_000);
    // The title is in two elements, one of them hidden: the visible one
    await expect(page.getByText('Phiên làm việc đã kết thúc').filter({ visible: true })).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Đăng nhập lại' }).click();
    await expect(page.getByTestId('login-submit')).toBeVisible();
    await context.close();
  });
});
