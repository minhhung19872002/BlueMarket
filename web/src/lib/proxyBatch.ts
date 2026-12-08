import type { Cart, CheckoutQuote, CheckoutRequest, CheckoutResult } from '../api/commerce';

/**
 * UC53 "đặt hộ gộp nhiều đoàn viên – mỗi đoàn viên một đơn": the lines ticked in the officer's cart are bought once
 * for every member chosen, as separate proxy checkouts (COD). Each order goes through the normal checkout (scope check,
 * stock, limits, idempotency); placing empties the ticked lines, so they are put back before the next member.
 * Gift vouchers are not offered here: each member would have to read out their own OTP (use the one-by-one flow).
 */
export interface BatchLine {
  skuId: string;
  quantity: number;
}

export interface BatchMember {
  userId: string;
  fullName: string;
}

export type BatchResult =
  | { member: BatchMember; ok: true; codes: string[]; total: number }
  | { member: BatchMember; ok: false; error: string };

export interface BatchDeps {
  cart: () => Promise<Cart>;
  add: (skuId: string, quantity: number) => Promise<unknown>;
  update: (skuId: string, change: { quantity?: number; selected?: boolean }) => Promise<unknown>;
  quote: (request: CheckoutRequest) => Promise<CheckoutQuote>;
  place: (idempotencyKey: string, request: CheckoutRequest, expectedGrandTotal: number) => Promise<CheckoutResult>;
  // Where this member's order goes; null = the officer's own default address ("nhận hộ")
  addressFor: (member: BatchMember) => Promise<string | null>;
}

export const tickedLines = (cart: Cart): BatchLine[] =>
  cart.shops.flatMap((s) => s.lines.filter((l) => l.isSelected).map((l) => ({ skuId: l.skuId, quantity: l.quantity })));

/** The ticked lines of the cart become exactly `lines` again (after an order removed them, or a failure left them). */
export const restoreLines = async (deps: BatchDeps, lines: BatchLine[]) => {
  const cart = await deps.cart();
  const present = new Map(cart.shops.flatMap((s) => s.lines).map((l) => [l.skuId, l]));
  for (const line of lines) {
    const current = present.get(line.skuId);
    if (!current) await deps.add(line.skuId, line.quantity);
    else if (current.quantity !== line.quantity || !current.isSelected) await deps.update(line.skuId, { quantity: line.quantity, selected: true });
  }
};

const messageOf = (err: unknown) => (err instanceof Error && err.message ? err.message : 'Không đặt được đơn.');

/** One COD proxy order per member, in turn; a member who fails does not stop the others. */
export const placeProxyBatch = async (
  members: BatchMember[],
  lines: BatchLine[],
  batchKey: string,
  deps: BatchDeps,
  onProgress?: (results: BatchResult[]) => void,
): Promise<BatchResult[]> => {
  const results: BatchResult[] = [];
  for (const [i, member] of members.entries()) {
    try {
      if (i > 0) await restoreLines(deps, lines);
      const base: CheckoutRequest = {
        addressId: await deps.addressFor(member),
        shops: [],
        platformVoucherCode: null,
        freeshipVoucherCode: null,
        useCoins: false,
        paymentMethod: 'Cod',
        proxyForUserId: member.userId,
      };
      const quote = await deps.quote(base);
      if (!quote.canPlace) throw new Error(quote.problems[0] ?? 'Không đặt được đơn.');
      const request: CheckoutRequest = {
        ...base,
        addressId: base.addressId ?? quote.address?.id ?? null,
        shops: quote.shops.map((s) => ({ shopId: s.shopId, carrierCode: s.carrierCode, voucherCode: null, note: null })),
      };
      // Stable per member within the batch: a retry of the same batch never places a second order for them
      const placed = await deps.place(`${batchKey}-${member.userId}`, request, quote.grandTotal);
      results.push({ member, ok: true, codes: placed.orders.map((o) => o.code), total: placed.grandTotal });
    } catch (err) {
      results.push({ member, ok: false, error: messageOf(err) });
    }
    onProgress?.([...results]);
  }
  return results;
};
