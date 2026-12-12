import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { SRC_ROOT } from './scan';
import { passwordGateReason } from '../lib/passwordGate';

// ATTT 1.3a, 1.3đ-e (Phase 17 item 33): a buyer who must change the password sees only the change screen
describe('password change gate', () => {
  it('the routes, the chat and the header sit behind the gate', () => {
    const app = readFileSync(join(SRC_ROOT, 'App.tsx'), 'utf8');
    const gate = app.indexOf('<PasswordChangeGate>');
    expect(gate).toBeGreaterThan(-1);
    expect(app.indexOf('<ChatProvider>')).toBeGreaterThan(gate);
    expect(app.indexOf('<SiteHeader />')).toBeGreaterThan(gate);
    expect(app.indexOf('<Routes>')).toBeGreaterThan(gate);
  });

  it('names an expired password apart from one the system issued', () => {
    const now = Date.parse('2027-01-20T00:00:00Z');
    expect(passwordGateReason({ mustChangePassword: false, passwordExpiry: null }, now)).toBeNull();
    expect(passwordGateReason({ mustChangePassword: true, passwordExpiry: { expiresAt: '2027-01-19T00:00:00Z' } }, now)).toBe('expired');
    expect(passwordGateReason({ mustChangePassword: true, passwordExpiry: { expiresAt: '2027-03-01T00:00:00Z' } }, now)).toBe('issued');
    expect(passwordGateReason({ mustChangePassword: true, passwordExpiry: null }, now)).toBe('issued');
  });
});
