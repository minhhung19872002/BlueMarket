import { describe, expect, it } from 'vitest';
import { periodPresetIso } from '../lib/datetime';

// 2026-12-09 (Wednesday) 10:00 in Vietnam
const NOW = Date.parse('2026-12-09T03:00:00Z');

describe('periodPresetIso', () => {
  it('builds the UC26 report periods in Vietnam days', () => {
    expect(periodPresetIso('today', NOW)).toEqual(['2026-12-09', '2026-12-09']);
    expect(periodPresetIso('week', NOW)).toEqual(['2026-12-07', '2026-12-09']);
    expect(periodPresetIso('month', NOW)).toEqual(['2026-12-01', '2026-12-09']);
    expect(periodPresetIso('quarter', NOW)).toEqual(['2026-10-01', '2026-12-09']);
  });

  it('uses the Vietnam date just after midnight there', () => {
    // 2027-01-01 00:30 in Vietnam is still 31/12 in UTC
    expect(periodPresetIso('month', Date.parse('2026-12-31T17:30:00Z'))).toEqual(['2027-01-01', '2027-01-01']);
  });
});
