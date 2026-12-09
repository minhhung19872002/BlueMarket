import { describe, expect, it } from 'vitest';
import { searchVouchers, voucherBuyNowPath } from '../lib/vouchers';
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
