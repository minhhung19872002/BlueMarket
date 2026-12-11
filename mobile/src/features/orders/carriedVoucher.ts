import type { VoucherInfo } from './api';

/**
 * UC43 "Mua ngay với voucher" (Phase 17 item 25): the wallet's code waits here until the checkout opens and applies it — a shop
 * voucher on its shop (once that shop is in the order), a free-shipping code or a platform voucher. Kept in memory for the app
 * session; the server re-checks the code on every quote.
 */
type Carried = { shop: Record<string, string>; platform: string | null; freeship: string | null };

let carried: Carried = { shop: {}, platform: null, freeship: null };

export const carriedVoucher = {
  get: (): Carried => carried,
  carry: (v: Pick<VoucherInfo, 'owner' | 'shopId' | 'type' | 'code'>) => {
    if (v.owner === 'Shop' && v.shopId) carried = { ...carried, shop: { ...carried.shop, [v.shopId]: v.code } };
    else if (v.type === 'FreeShipping') carried = { ...carried, freeship: v.code };
    else carried = { ...carried, platform: v.code };
  },
  /** The shop voucher waiting for this shop, removed once handed over */
  takeShop: (shopId: string): string | null => {
    const code = carried.shop[shopId] ?? null;
    if (code) {
      const { [shopId]: _, ...rest } = carried.shop;
      carried = { ...carried, shop: rest };
    }
    return code;
  },
  /** The platform and freeship codes, removed once handed over */
  takeMarket: (): { platform: string | null; freeship: string | null } => {
    const { platform, freeship } = carried;
    carried = { ...carried, platform: null, freeship: null };
    return { platform, freeship };
  },
};
