// Phase 15 F.2 scenario 6 (A1, HSMT 3.1 "đơn vị vận hành không được truy cập dữ liệu"): the operator's technical
// account (TECH_OPS) gets 403 on business data → break-glass access, approved by TLĐ, for a limited time → TLĐ reads
// the 3 tabs of "Nhật ký hệ thống" → opening a member's detail writes VIEW_PERSONAL_DATA in the audit log.
//   SH_E2E_BASE_URL=http://localhost:18000 SH_E2E_ADMIN_USER=... SH_E2E_ADMIN_PASSWORD=... npx playwright test f2-6-oversight.spec.cjs
// Loki is not part of the CI stack: the database / server log tabs may answer "chưa cấu hình kho nhật ký" — the
// screen and the tab switching are checked, not the log lines.
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, apiLogin, registerViaApi } = require('./helpers.cjs');
const { HAS_ADMIN, adminLogin, runId } = require('./f2-helpers.cjs');

const guest = { storageState: { cookies: [], origins: [] } };

/** Staff account with one role (UC03), its temporary password already changed (the gate would 403 everything). */
async function readyStaff(request, admin, roleCode, fullName) {
  const roles = await apiAs(request, admin.accessToken, 'GET', '/admin/roles');
  const role = roles.find((r) => r.code === roleCode);
  expect(role, roleCode).toBeTruthy();
  const id = runId().toLowerCase();
  const phone = `096${String(require('node:crypto').randomInt(0, 10_000_000)).padStart(7, '0')}`;
  const created = await apiAs(request, admin.accessToken, 'POST', '/admin/users/staff', {
    fullName, phone, email: `e2e.${id}@example.test`, username: `e2e_${id}`.slice(0, 30), department: 'Kiểm thử', position: null,
    roleIds: [role.id], sendCredentials: false,
  });
  const first = await apiLogin(request, phone, created.temporaryPassword);
  const password = `Ct-Ops-${id}-9a`;
  await apiAs(request, first.accessToken, 'PUT', '/account/password', { currentPassword: created.temporaryPassword, newPassword: password });
  const login = await apiLogin(request, phone, password);
  expect(login.user.mustChangePassword).toBe(false);
  return { userId: created.userId, phone, password, fullName, token: login.accessToken };
}

const status = async (request, token, method, path, data) =>
  (await request.fetch(`${BASE}/api${path}`, { method, headers: { Authorization: `Bearer ${token}` }, data })).status();

test.describe('F.2-6 — đơn vị vận hành không xem dữ liệu nghiệp vụ; TLĐ giám sát', () => {
  test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
  test.setTimeout(180_000);

  test('TECH_OPS bị 403 → truy cập khẩn cấp có thời hạn do TLĐ duyệt → thu hồi là mất quyền', async ({ request }) => {
    const admin = await adminLogin(request);
    const ops = await readyStaff(request, admin, 'TECH_OPS', 'Kỹ Thuật Vận Hành E2E');
    const tld = await readyStaff(request, admin, 'TLD_ADMIN', 'Cán Bộ TLĐ E2E');
    const member = await registerViaApi(request, 'Đoàn Viên Bị Tra Cứu');
    const memberId = (await apiLogin(request, member.phone, member.password)).user.id;

    // Technical work is allowed…
    for (const path of ['/admin/job-runs', '/admin/system-parameters?group=SITE']) {
      expect(await status(request, ops.token, 'GET', path), path).toBe(200);
    }
    // …business and personal data are not
    for (const path of ['/admin/orders?pageSize=1', `/admin/users/${memberId}`, '/admin/members?pageSize=1', '/admin/crm/customers?pageSize=1',
      '/admin/gift/batches', '/admin/audit-logs?pageSize=1', '/admin/system-logs/db']) {
      expect(await status(request, ops.token, 'GET', path), path).toBe(403);
    }

    // Break-glass: a reasoned request for one permission, for 15 minutes
    const grantId = await apiAs(request, ops.token, 'POST', '/admin/break-glass', {
      reason: 'Kiểm thử E2E: tra cứu tài khoản đoàn viên báo lỗi đăng nhập', permissions: ['IAM.USER.VIEW'], minutes: 15,
    });
    expect(await status(request, ops.token, 'GET', `/admin/users/${memberId}`), 'chưa duyệt thì chưa có quyền').toBe(403);
    // The requester cannot approve; TLĐ approves
    expect(await status(request, ops.token, 'POST', `/admin/break-glass/${grantId}/approve`, { note: 'tự duyệt' })).toBe(403);
    await apiAs(request, tld.token, 'POST', `/admin/break-glass/${grantId}/approve`, { note: 'Đồng ý 15 phút' });
    const approvedAt = Date.now();

    const grants = await apiAs(request, tld.token, 'GET', '/admin/break-glass?pageSize=50');
    const grant = grants.items.find((g) => g.id === grantId);
    expect(grant.status).toBe('Approved');
    expect(grant.decidedByName).toBe(tld.fullName);
    const expiresAt = new Date(grant.expiresAt).getTime();
    expect(expiresAt, 'hết hạn sau 15 phút').toBeGreaterThan(approvedAt + 14 * 60_000);
    expect(expiresAt).toBeLessThan(approvedAt + 16 * 60_000);

    // Within the grant: only the granted permission, every use logged
    expect(await status(request, ops.token, 'GET', `/admin/users/${memberId}`)).toBe(200);
    expect(await status(request, ops.token, 'GET', '/admin/orders?pageSize=1'), 'quyền không được cấp vẫn bị chặn').toBe(403);
    const used = await apiAs(request, tld.token, 'GET', `/admin/audit-logs?action=BREAK_GLASS_ACCESS&userId=${ops.userId}&pageSize=20`);
    expect(used.items.length).toBeGreaterThan(0);

    // Revoked (an expiry ends it the same way: expiresAt ≤ now) → the next request is refused, no new token needed
    await apiAs(request, tld.token, 'POST', `/admin/break-glass/${grantId}/revoke`, { note: 'Xong việc' });
    expect(await status(request, ops.token, 'GET', `/admin/users/${memberId}`)).toBe(403);
    const closed = (await apiAs(request, tld.token, 'GET', '/admin/break-glass?pageSize=50')).items.find((g) => g.id === grantId);
    expect(closed.status).toBe('Revoked');
    expect(new Date(closed.expiresAt).getTime()).toBeLessThanOrEqual(Date.now() + 5_000);
  });

  test('TLĐ xem 3 tab Nhật ký hệ thống; xem chi tiết đoàn viên sinh VIEW_PERSONAL_DATA', async ({ browser, request }) => {
    const admin = await adminLogin(request);
    const tld = await readyStaff(request, admin, 'TLD_ADMIN', 'Cán Bộ TLĐ Nhật Ký');
    const member = await registerViaApi(request, 'Đoàn Viên Xem Hồ Sơ');
    const memberId = (await apiLogin(request, member.phone, member.password)).user.id;

    // Opening the member's detail (UC03 / UC60 screens) is personal-data access: logged with who, what, from where
    const detail = await apiAs(request, tld.token, 'GET', `/admin/users/${memberId}`);
    expect(detail.fullName).toBe(member.fullName);
    await expect(async () => {
      const logs = await apiAs(request, tld.token, 'GET', `/admin/audit-logs?action=VIEW_PERSONAL_DATA&entity=users&entityId=${memberId}&pageSize=10`);
      const row = logs.items.find((l) => l.userId === tld.userId);
      expect(row, 'có dòng VIEW_PERSONAL_DATA của TLĐ').toBeTruthy();
      expect(row.ip).toBeTruthy();
      expect(row.newValue).toContain(`/api/admin/users/${memberId}`);
    }).toPass({ timeout: 15_000 });

    // The screen: /admin/nhat-ky-he-thong with its 3 tabs
    const context = await browser.newContext({ ...guest, viewport: { width: 1366, height: 768 } });
    const page = await context.newPage();
    await page.goto(`${BASE}/admin/`);
    await page.getByLabel('Tên đăng nhập').fill(tld.phone);
    await page.getByRole('textbox', { name: 'Mật khẩu', exact: true }).fill(tld.password);
    await page.getByTestId('login-submit').click();
    await expect(page.getByTestId('user-menu')).toBeVisible({ timeout: 20_000 });
    await page.goto(`${BASE}/admin/nhat-ky-he-thong`);
    await expect(page.getByRole('heading', { name: 'Nhật ký hệ thống' })).toBeVisible();
    const tabs = ['Nhật ký phần mềm', 'Nhật ký CSDL', 'Nhật ký máy chủ'];
    for (const name of tabs) await expect(page.getByRole('tab', { name })).toBeVisible();

    // Software log = the audit log: the VIEW_PERSONAL_DATA row above is listed
    await expect(page.getByRole('tab', { name: tabs[0] })).toHaveAttribute('aria-selected', 'true');
    const software = page.getByRole('tabpanel').filter({ visible: true });
    await software.locator('.ant-select').filter({ hasText: 'Hành động' }).click();
    await page.locator('.ant-select-item-option').filter({ hasText: 'Xem dữ liệu cá nhân' }).click();
    await expect(software.locator('.ant-table-row').filter({ hasText: 'VIEW_PERSONAL_DATA' }).first()).toBeVisible({ timeout: 15_000 });

    // Database and server logs: the search form; with Loki off the answer is an explained error, not a blank page
    for (const [name, source] of [[tabs[1], 'db'], [tabs[2], 'host']]) {
      await page.getByRole('tab', { name }).click();
      await expect(page.getByRole('tab', { name })).toHaveAttribute('aria-selected', 'true');
      const search = page.getByTestId(`log-search-${source}`);
      await expect(search).toBeVisible();
      const [answer] = await Promise.all([
        page.waitForResponse((r) => r.url().includes(`/api/admin/system-logs/${source}`)),
        search.click(),
      ]);
      expect([200, 503], `system-logs/${source}`).toContain(answer.status());
      const panel = page.getByRole('tabpanel').filter({ visible: true });
      if (answer.status() === 503) await expect(panel.getByRole('alert')).toContainText(/kho nhật ký/i);
      else await expect(panel.locator('.ant-table')).toBeVisible();
    }
    await context.close();

    // Each log search is itself logged (SEARCH_SYSTEM_LOG)
    const searches = await apiAs(request, tld.token, 'GET', `/admin/audit-logs?action=SEARCH_SYSTEM_LOG&userId=${tld.userId}&pageSize=10`);
    expect(searches.items.length).toBeGreaterThan(0);
  });
});
