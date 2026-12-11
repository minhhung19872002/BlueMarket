import { router } from 'expo-router';
import type { VoucherInfo } from './api';
import { carriedVoucher } from './carriedVoucher';

/**
 * "Mua ngay" / "Dùng ngay" of a voucher: its shop, its only product, or the search page for a platform-wide code — and the code
 * goes along so the checkout opens with it applied (UC43, Phase 17 item 25)
 */
export function openVoucherTarget(v: Pick<VoucherInfo, 'owner' | 'shopId' | 'productIds' | 'type' | 'code'>) {
  carriedVoucher.carry(v);
  if (v.productIds?.length === 1) router.push(`/product/${v.productIds[0]}`);
  else if (v.owner === 'Shop' && v.shopId) router.push(`/shop/${v.shopId}` as never);
  else router.push('/tim-kiem');
}
