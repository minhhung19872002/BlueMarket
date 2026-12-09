import { router } from 'expo-router';
import type { VoucherInfo } from './api';

/** "Mua ngay" / "Dùng ngay" of a voucher: its shop, its only product, or the search page for a platform-wide code */
export function openVoucherTarget(v: Pick<VoucherInfo, 'owner' | 'shopId' | 'productIds'>) {
  if (v.productIds?.length === 1) router.push(`/product/${v.productIds[0]}`);
  else if (v.owner === 'Shop' && v.shopId) router.push(`/shop/${v.shopId}` as never);
  else router.push('/tim-kiem');
}
