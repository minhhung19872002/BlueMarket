import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { proxyLabel } from '../api/commerce';

// Phase 15 (UC53 / Q44): a member sees the order a union officer placed for them, labelled, without actions
describe('proxy order label', () => {
  it('names the officer for the member and the member for the officer', () => {
    expect(proxyLabel({ placedByName: 'Trần Cán Bộ', forName: 'Lê Đoàn Viên', placedForMe: true })).toBe('Đặt hộ bởi Trần Cán Bộ');
    expect(proxyLabel({ placedByName: 'Trần Cán Bộ', forName: 'Lê Đoàn Viên', placedForMe: false })).toBe('Đặt hộ cho Lê Đoàn Viên');
    expect(proxyLabel(null)).toBe('');
  });

  it('the order detail leaves out the action buttons of an order placed for me', () => {
    const page = readFileSync(join(__dirname, '..', 'pages', 'account', 'CommercePages.tsx'), 'utf8');
    expect(page).toContain('{!data.proxy?.placedForMe && <OrderActions order={data} />}');
    expect(page).toContain("o.status === 'PendingPayment' && !o.proxy?.placedForMe");
  });
});
