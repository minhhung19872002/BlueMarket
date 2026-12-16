import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { REFUND_DESTINATION, refundDestinationLabel } from '../lib/status';

// Q60: the order drawer named every refund that was not into the wallet "Cổng thanh toán" — a refund kept by the TLĐ fund
// because the e-gift voucher had been revoked read as money sent back through a gateway.
const backendEnum = (): string[] => {
  const src = readFileSync(join(__dirname, '../../../backend/src/ShopHub.Domain/Sales/OrderAftercare.cs'), 'utf8');
  const body = /enum RefundDestination\s*\{([\s\S]*?)\}/.exec(src)?.[1] ?? '';
  return body.split(/\r?\n/).map((l) => l.replace(/\/\/.*$/, '').trim().replace(/,$/, '')).filter(Boolean);
};

describe('refund destinations', () => {
  it('every backend RefundDestination has its own admin label', () => {
    const members = backendEnum();
    expect(members).toContain('GiftFundRetained');
    for (const m of members) expect(REFUND_DESTINATION[m], m).toBeTruthy();
    expect(new Set(members.map(refundDestinationLabel)).size).toBe(members.length);
  });
});
