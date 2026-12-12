import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { SRC_ROOT } from './scan';
import { passwordExpiryNotice } from '../lib/passwordExpiry';

// ATTT 1.3c (Phase 17 item 34): inside SECURITY.PASSWORD_EXPIRY_WARN_DAYS the app asks for a new password, days left shown
describe('password expiry notice', () => {
  it('says how many days are left only while the server says to warn', () => {
    expect(passwordExpiryNotice(null)).toBeNull();
    expect(passwordExpiryNotice(undefined)).toBeNull();
    expect(passwordExpiryNotice({ daysLeft: 30, shouldWarn: false })).toBeNull();
    expect(passwordExpiryNotice({ daysLeft: 5, shouldWarn: true })).toBe('Mật khẩu của bạn sẽ hết hạn sau 5 ngày. Vui lòng đổi mật khẩu.');
    expect(passwordExpiryNotice({ daysLeft: 0, shouldWarn: true })).toBe('Mật khẩu của bạn hết hạn hôm nay. Vui lòng đổi mật khẩu.');
  });

  it('the notice is shown in the app shell', () => {
    const app = readFileSync(join(SRC_ROOT, 'App.tsx'), 'utf8');
    expect(app).toMatch(/passwordExpiryNotice\(/);
    expect(app).toMatch(/data-testid="password-expiry-warning"/);
  });
});
