import { describe, expect, it } from 'vitest';
import { carryVoucherToCheckout, searchVouchers, voucherBuyNowPath } from '../lib/vouchers';
import { useFreeshipVoucher } from '../stores/freeshipVoucher';
import { usePlatformVoucher } from '../stores/platformVoucher';
import { useShopVouchers } from '../stores/shopVouchers';
import type { VoucherInfo } from '../api/commerce';

// UC52 / UC53 "Tìm kiếm mã giảm giá" (L228) and UC43 "Mua ngay với voucher" (L229)
describe('voucher search in checkout', () => {
  const options = [
    { code: 'FREESHIP', name: 'Miễn phí vận chuyển' },
    { code: 'TET50', name: 'Giảm 50.000₫ Chợ Tết' },
    { code: 'SHOP10', name: 'Ưu đãi của shop' },
  ];
  it('matches the code or the name, tones and case ignored', () => {
    expect(searchVouchers(options, 'tet').map((v) => v.code)).toEqual(['TET50']);
    expect(searchVouchers(options, 'van chuyen').map((v) => v.code)).toEqual(['FREESHIP']);
    expect(searchVouchers(options, 'UU DAI').map((v) => v.code)).toEqual(['SHOP10']);
    expect(searchVouchers(options, ' ')).toHaveLength(3);
    expect(searchVouchers(options, 'khong co')).toEqual([]);
  });
});

describe('wallet voucher "Mua ngay"', () => {
  const voucher = (v: Partial<VoucherInfo>) => ({ productIds: null, owner: 'Platform', ...v }) as unknown as VoucherInfo;
  it('leads to the one product, the shop, or the market', () => {
    expect(voucherBuyNowPath({ voucher: voucher({ productIds: ['p1'] }) })).toBe('/san-pham/p1');
    expect(voucherBuyNowPath({ voucher: voucher({ owner: 'Shop' }), shopSlug: 'shop-a' })).toBe('/shop/shop-a');
    expect(voucherBuyNowPath({ voucher: voucher({}) })).toBe('/tim-kiem');
  });
});

// UC43 "Mua ngay với voucher" (Phase 17 item 25): the code waits in the choice the checkout reads
describe('carrying a wallet voucher to the checkout', () => {
  it('puts a shop voucher on its shop, a freeship code in the freeship choice, any other platform code in the platform choice', () => {
    carryVoucherToCheckout({ owner: 'Shop', shopId: 's1', type: 'Amount', code: 'SHOP25' });
    expect(useShopVouchers.getState().codes.s1).toBe('SHOP25');
    carryVoucherToCheckout({ owner: 'Platform', shopId: null, type: 'FreeShipping', code: 'FREESHIP' });
    expect(useFreeshipVoucher.getState().code).toBe('FREESHIP');
    carryVoucherToCheckout({ owner: 'Platform', shopId: null, type: 'Percent', code: 'TET10' });
    expect(usePlatformVoucher.getState().code).toBe('TET10');
    expect(useFreeshipVoucher.getState().code).toBe('FREESHIP');
  });
});
