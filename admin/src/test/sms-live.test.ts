import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { SRC_ROOT, stripComments } from './scan';

// HSMT 3.2.5 d (Phase 17 item 37): the SMS monitor re-reads its figures when the server pushes "sms.changed",
// shows the alerts the server raised and the OTP requests refused as abuse; the hub connection ends with the sign-out.
const read = (path: string) => stripComments(readFileSync(join(SRC_ROOT, path), 'utf8'));

describe('SMS monitor updates live', () => {
  const page = read('pages/SmsMonitorPage.tsx');

  it('re-reads on the realtime event', () => {
    expect(page).toMatch(/useRealtimeEvent[^(]*\('sms\.changed'/);
    expect(page).toMatch(/invalidateQueries\(\{ queryKey: \['sms-monitor'\] \}\)/);
  });

  it('shows the threshold alerts and the refused OTP requests', () => {
    expect(page).toContain('data-testid="sms-alerts"');
    expect(page).toContain('m.alerts.map');
    expect(page).toContain('data-testid="otp-abuse"');
    expect(page).toContain('m.recentAbuse');
  });

  it('closes the hub connection on sign-out', () => {
    expect(read('App.tsx')).toMatch(/await stopRealtime\(\)/);
  });
});
