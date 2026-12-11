import { describe, expect, it } from 'vitest';
import { tierNote } from '../api/commerce';

// UC62 quyền lợi (Phase 17 item 30): a voucher kept for some CRM tiers says which ones
describe('tierNote', () => {
  it('names the tiers a voucher is kept for', () => {
    expect(tierNote({ tierNames: ['Vàng', 'Kim cương'] })).toBe('Dành cho hạng Vàng, Kim cương');
  });
  it('says nothing for a voucher every buyer may use', () => {
    expect(tierNote({ tierNames: [] })).toBeNull();
    expect(tierNote({ tierNames: null })).toBeNull();
    expect(tierNote({})).toBeNull();
  });
});
