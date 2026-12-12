import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { SRC_ROOT, stripComments } from './scan';

// HSMT 3.2.6 (Phase 17 item 40): the admin console listens on SignalR for new orders, shops waiting for review and OTP
// abuse — each refreshes its list and shows a notice that leads to the screen where it is handled.
const read = (path: string) => stripComments(readFileSync(join(SRC_ROOT, path), 'utf8'));

describe('admin live alerts', () => {
  const alerts = read('components/LiveAlerts.tsx');

  it('is mounted in the signed-in shell', () => {
    expect(read('App.tsx')).toContain('<LiveAlerts permissions={perms} />');
  });

  it('listens to the three events, each only with the permission that sees it', () => {
    expect(alerts).toMatch(/useRealtimeEvent<[^>]+>\('admin\.orders\.placed'[\s\S]*can\(permissions, P\.OrderView\)\)/);
    expect(alerts).toMatch(/useRealtimeEvent<[^>]+>\('admin\.shop\.submitted'[\s\S]*can\(permissions, P\.ShopReview\)\)/);
    expect(alerts).toMatch(/useRealtimeEvent<[^>]+>\('sms\.changed'[\s\S]*P\.SmsMonitor\)\)/);
  });

  it('refreshes the lists the events touch', () => {
    expect(alerts).toContain("invalidateQueries({ queryKey: ['admin-orders'] })");
    expect(alerts).toContain("invalidateQueries({ queryKey: ['shops'] })");
  });

  it('leads to the shop file from the notice', () => {
    expect(alerts).toContain('`/shop?xem=${shopId}`');
    expect(read('pages/ShopsPage.tsx')).toMatch(/params\.get\('xem'\)/);
  });
});
