// Phase 15 F.2 scenario 4 (SPEC 8, UC40): import 1,000 members with some bad rows → the job reports them → the error
// file lists each bad row with its reason → one imported member activates the account with an OTP.
//   SH_E2E_BASE_URL=http://localhost:18000 SH_E2E_ADMIN_USER=... SH_E2E_ADMIN_PASSWORD=... npx playwright test f2-4-member-import.spec.cjs
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, apiLogin } = require('./helpers.cjs');
const { HAS_ADMIN, adminLogin, adminSignIn, unionOrgs, importCsv, runImport, activateViaApi, newPhone } = require('./f2-helpers.cjs');

const TOTAL = 1000;

test.describe('F.2-4 — import 1.000 đoàn viên có dòng lỗi', () => {
  test.skip(!HAS_ADMIN, 'Cần SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD');
  test.setTimeout(300_000);

  test('Job báo đúng số dòng lỗi → tải tệp lỗi → kích hoạt 1 tài khoản', async ({ browser, request }) => {
    const admin = await adminLogin(request);
    const org = await unionOrgs(request, admin);

    // 1,000 unique numbers of this run: 098 + 3 random digits of the run + 4 digits of the row
    const block = String(require('node:crypto').randomInt(0, 1000)).padStart(3, '0');
    const phoneOf = (i) => `098${block}${String(i).padStart(4, '0')}`;
    const rows = Array.from({ length: TOTAL }, (_, i) => ({ fullName: `Đoàn Viên Import ${i + 1}`, phone: phoneOf(i), orgCode: org.code }));
    // The member who will activate: a number of the e2e suite (its OTP is readable on a demo site too)
    const activator = { fullName: 'Đoàn Viên Kích Hoạt E2E', phone: newPhone(), password: 'Ct-Import-2027a' };
    rows[10] = { ...rows[10], ...activator };
    // Bad rows, each with one reason (CSV line = index + 2)
    const bad = {
      100: { phone: '12345', reason: 'Số điện thoại không hợp lệ' },
      200: { phone: phoneOf(0), reason: 'Số điện thoại trùng dòng 2' },
      300: { orgCode: 'KHONG-CO-DON-VI', reason: 'Không có đơn vị công đoàn mã' },
      400: { birthDate: '31/02/2000', reason: 'Ngày sinh' },
      500: { idCard: '123', reason: 'CCCD gồm 12 chữ số' },
    };
    for (const [index, change] of Object.entries(bad)) {
      const { reason, ...cells } = change;
      rows[Number(index)] = { ...rows[Number(index)], ...cells };
    }
    const errorCount = Object.keys(bad).length;

    const started = Date.now();
    const job = await runImport(request, admin, importCsv(rows), `doan-vien-1000-${block}.csv`);
    expect(job.status, job.error ?? '').toBe('Completed');
    expect(job.total).toBe(TOTAL);
    expect(job.failed).toBe(errorCount);
    expect(job.succeeded).toBe(TOTAL - errorCount);
    expect(job.percent).toBe(100);
    expect(Date.now() - started, '1.000 dòng xong trong 2 phút').toBeLessThan(120_000);

    // The error file: one line per bad row with its file line number and reason; the CCCD is masked
    const res = await request.get(`${BASE}/api/admin/members/import/${job.id}/errors`, { headers: { Authorization: `Bearer ${admin.accessToken}` } });
    expect(res.status()).toBe(200);
    expect(res.headers()['content-type']).toContain('text/csv');
    const csv = (await res.text()).replace(/^﻿/, '');
    const lines = csv.split(/\r?\n/).filter((l) => l.trim().length > 0);
    expect(lines[0]).toMatch(/^"?Dòng"?,"?Lý do"?/);
    expect(lines.length - 1).toBe(errorCount);
    for (const [index, { reason }] of Object.entries(bad)) {
      const line = lines.find((l) => l.startsWith(`${Number(index) + 2},`) || l.startsWith(`"${Number(index) + 2}"`));
      expect(line, `dòng ${Number(index) + 2}`).toBeTruthy();
      expect(line).toContain(reason);
    }

    // The imported accounts wait for activation
    const listed = await apiAs(request, admin.accessToken, 'GET', `/admin/members?keyword=${activator.phone}&pageSize=5`);
    expect(listed.items).toHaveLength(1);
    expect(listed.items[0].status).toBe('PendingActivation');
    expect(listed.items[0].source).toBe('Imported');
    expect(listed.items[0].unionName).toContain('Công đoàn cơ sở thử E2E');
    // No password yet: signing in is refused
    expect((await request.post(`${BASE}/api/auth/login`, { data: { identifier: activator.phone, password: activator.password } })).ok()).toBe(false);

    // UC40: activation by OTP, then the password works
    await activateViaApi(request, activator.phone, activator.password);
    const login = await apiLogin(request, activator.phone, activator.password);
    expect(login.user.fullName).toBe(activator.fullName);
    const after = await apiAs(request, admin.accessToken, 'GET', `/admin/members?keyword=${activator.phone}&pageSize=5`);
    expect(after.items[0].status).toBe('Active');

    // The admin screen lists the job with its counts
    const page = await (await browser.newContext()).newPage();
    await adminSignIn(page);
    await page.goto(`${BASE}/admin/doan-vien/import`);
    await expect(page.getByText(`doan-vien-1000-${block}.csv`).first()).toBeVisible({ timeout: 20_000 });
  });
});
