import { describe, expect, it } from 'vitest';
import type { Cart, CheckoutQuote, CheckoutRequest, CheckoutResult } from '../api/commerce';
import { placeProxyBatch, tickedLines, type BatchDeps } from '../lib/proxyBatch';

/** A fake server: a cart whose ticked lines an order removes, and a member the officer may not buy for. */
const fakeServer = (failFor: string | null = null) => {
  let lines = [
    { skuId: 'A', quantity: 2, isSelected: true },
    { skuId: 'B', quantity: 1, isSelected: true },
    { skuId: 'C', quantity: 5, isSelected: false },
  ];
  const placed: { key: string; request: CheckoutRequest }[] = [];
  const cart = (): Cart => ({ shops: [{ shopId: 's1', lines }] } as unknown as Cart);
  const deps: BatchDeps = {
    cart: async () => cart(),
    add: async (skuId, quantity) => { lines = [...lines, { skuId, quantity, isSelected: true }]; },
    update: async (skuId, change) => { lines = lines.map((l) => (l.skuId === skuId ? { ...l, quantity: change.quantity ?? l.quantity, isSelected: change.selected ?? l.isSelected } : l)); },
    quote: async (request) => {
      if (request.proxyForUserId === failFor) return { canPlace: false, problems: ['Đoàn viên không thuộc đơn vị của bạn.'], shops: [] } as unknown as CheckoutQuote;
      const ticked = lines.filter((l) => l.isSelected);
      return { canPlace: ticked.length > 0, problems: [], shops: [{ shopId: 's1', carrierCode: 'GHN' }], grandTotal: ticked.length * 100, address: { id: 'addr' } } as unknown as CheckoutQuote;
    },
    place: async (key, request) => {
      placed.push({ key, request });
      lines = lines.filter((l) => !l.isSelected);
      return { grandTotal: 200, orders: [{ code: `DH${placed.length}` }] } as unknown as CheckoutResult;
    },
    addressFor: async () => null,
  };
  return { deps, placed, cart };
};

describe('UC53 batch proxy orders', () => {
  it('places one COD order per member with the same ticked lines, keyed per member', async () => {
    const { deps, placed, cart } = fakeServer();
    const lines = tickedLines(cart());
    expect(lines).toEqual([{ skuId: 'A', quantity: 2 }, { skuId: 'B', quantity: 1 }]);
    const results = await placeProxyBatch([{ userId: 'm1', fullName: 'An' }, { userId: 'm2', fullName: 'Bình' }], lines, 'batch', deps);
    expect(results.map((r) => r.ok)).toEqual([true, true]);
    expect(placed.map((p) => p.key)).toEqual(['batch-m1', 'batch-m2']);
    expect(placed.every((p) => p.request.paymentMethod === 'Cod')).toBe(true);
    expect(placed.map((p) => p.request.proxyForUserId)).toEqual(['m1', 'm2']);
    // The unticked line was never bought nor touched
    expect(cart().shops[0].lines.map((l) => l.skuId)).toEqual(['C']);
  });

  it('reports a refused member and carries on, without doubling the lines left in the cart', async () => {
    const { deps, placed, cart } = fakeServer('m2');
    const lines = tickedLines(cart());
    const results = await placeProxyBatch(
      [{ userId: 'm1', fullName: 'An' }, { userId: 'm2', fullName: 'Bình' }, { userId: 'm3', fullName: 'Chi' }], lines, 'b', deps);
    expect(results.map((r) => r.ok)).toEqual([true, false, true]);
    expect(results[1]).toMatchObject({ ok: false, error: 'Đoàn viên không thuộc đơn vị của bạn.' });
    expect(placed.map((p) => p.request.proxyForUserId)).toEqual(['m1', 'm3']);
  });
});
