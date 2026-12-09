import { describe, expect, it } from 'vitest';
import { ORDER_TABS } from '../pages/account/CommercePages';

// Phase 15 (HSMT UC44 / UC45): "Chờ xác nhận" and "Chờ lấy hàng" are two tabs of "Đơn mua", not one shared "Vận chuyển" tab
describe('buyer order tabs', () => {
  it('has one tab per waiting state, in the order of the order flow', () => {
    const keys = ORDER_TABS.map((t) => t.key);
    expect(keys).not.toContain('Processing');
    expect(keys.indexOf('PendingConfirm')).toBeGreaterThan(keys.indexOf('AwaitingPayment'));
    expect(keys.indexOf('AwaitingPickup')).toBe(keys.indexOf('PendingConfirm') + 1);
    expect(keys.indexOf('Shipping')).toBe(keys.indexOf('AwaitingPickup') + 1);
  });

  it('labels them like the HSMT', () => {
    const label = (k: string) => ORDER_TABS.find((t) => t.key === k)?.label;
    expect(label('PendingConfirm')).toBe('Chờ xác nhận');
    expect(label('AwaitingPickup')).toBe('Chờ lấy hàng');
  });
});
