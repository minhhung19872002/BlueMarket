import type { VoucherInfo, WalletVoucher } from '../api/commerce';
import { removeTones } from './text';
import { formatCount, formatPrice } from './money';
import { useFreeshipVoucher } from '../stores/freeshipVoucher';
import { usePlatformVoucher } from '../stores/platformVoucher';
import { useShopVouchers } from '../stores/shopVouchers';

/** One line saying what a voucher gives: "Giảm ₫20.000 · Đơn từ ₫99.000". */
export const describeVoucher = (v: Pick<VoucherInfo, 'type' | 'discountValue' | 'discountPercentBp' | 'maxDiscount' | 'minOrder'>) => {
  const value = v.type === 'Amount' ? `Giảm ${formatPrice(v.discountValue)}`
    : v.type === 'FreeShipping' ? `Miễn phí vận chuyển tối đa ${formatPrice(v.maxDiscount ?? 0)}`
    : v.type === 'CoinCashback' ? `Hoàn ${v.discountPercentBp / 100}% xu, tối đa ${formatCount(v.maxDiscount ?? 0)} xu`
    : `Giảm ${v.discountPercentBp / 100}% tối đa ${formatPrice(v.maxDiscount ?? 0)}`;
  return `${value}${v.minOrder > 0 ? ` · Đơn từ ${formatPrice(v.minOrder)}` : ''}`;
};

/**
 * UC43 "Mua ngay với voucher" (Phase 17 item 25): the code goes where the cart and the checkout read their choice — the shop's
 * voucher, the free-shipping code or the platform voucher — so the checkout opens with it applied (the server re-checks it).
 */
export const carryVoucherToCheckout = (v: Pick<VoucherInfo, 'owner' | 'shopId' | 'type' | 'code'>) => {
  if (v.owner === 'Shop' && v.shopId) useShopVouchers.getState().set(v.shopId, v.code);
  else if (v.type === 'FreeShipping') useFreeshipVoucher.getState().setCode(v.code);
  else usePlatformVoucher.getState().setCode(v.code);
};

/** Where "Mua ngay" leads (UC35, UC43): the one product it covers, the shop, or the whole market. */
export const voucherBuyNowPath = (w: Pick<WalletVoucher, 'voucher' | 'shopSlug'>) => {
  if (w.voucher.productIds?.length === 1) return `/san-pham/${w.voucher.productIds[0]}`;
  if (w.voucher.owner === 'Shop' && w.shopSlug) return `/shop/${w.shopSlug}`;
  return '/tim-kiem';
};

/** UC52 / UC53 "Tìm kiếm mã giảm giá": vouchers whose code or name holds the words typed, tones and case ignored (L228). */
export const searchVouchers = <T extends { code: string; name: string }>(options: readonly T[], query: string): T[] => {
  const q = removeTones(query.trim()).toLowerCase();
  return q ? options.filter((v) => removeTones(`${v.code} ${v.name}`).toLowerCase().includes(q)) : [...options];
};
