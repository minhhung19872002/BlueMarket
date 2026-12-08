import { describe, expect, it } from 'vitest';
import { timeLeft } from '../pages/account/GiftPages';

// UC43: thời gian còn lại của phiếu quà tặng
describe('gift voucher time left', () => {
  const now = Date.parse('2027-01-20T00:00:00Z');
  it('counts days, then hours, then minutes', () => {
    expect(timeLeft('2027-01-23T06:00:00Z', now)).toBe('Còn 3 ngày');
    expect(timeLeft('2027-01-20T05:30:00Z', now)).toBe('Còn 5 giờ');
    expect(timeLeft('2027-01-20T00:10:00Z', now)).toBe('Còn 10 phút');
    expect(timeLeft('2027-01-19T23:00:00Z', now)).toBe('Đã hết hạn');
  });
});
