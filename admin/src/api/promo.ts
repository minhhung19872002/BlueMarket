import { apiCommand, apiRequest } from './http'

export type VoucherType = 'Amount' | 'Percent' | 'FreeShipping' | 'CoinCashback'
export type VoucherAudience = 'Everyone' | 'NewBuyer' | 'MemberGold' | 'MemberDiamond' | 'RepeatBuyer'
export type VoucherChannel = 'All' | 'Web' | 'App'

export interface PlatformVoucherInput {
  code: string
  name: string
  type: VoucherType
  discountValue: number
  discountPercentBp: number
  maxDiscount: number | null
  minOrder: number
  audience: VoucherAudience
  categoryIds: string[]
  productIds: string[]
  startAt: string
  endAt: string
  totalQuota: number | null
  perUserLimit: number
  isPublic: boolean
  channel: VoucherChannel
  /** Only shops in Freeship Xtra (free shipping) / Voucher Xtra (other types) */
  xtraOnly: boolean
  // UC58 đối tượng: đơn vị công đoàn (gồm đơn vị con), tỉnh của đoàn viên, hạng khách hàng CRM — trống = không giới hạn
  targetUnionIds: string[]
  targetProvinceCodes: string[]
  targetTierIds: string[]
}

export type VoucherStateFilter = 'Upcoming' | 'Running' | 'Ended' | 'Stopped'

export const VOUCHER_STATE_FILTER: Record<VoucherStateFilter, string> = {
  Upcoming: 'Sắp diễn ra', Running: 'Đang diễn ra', Ended: 'Đã kết thúc', Stopped: 'Đã dừng',
}

export interface VoucherUsage {
  id: string
  userId: string
  fullName: string
  phoneMasked: string | null
  orderId: string | null
  orderCode: string | null
  amount: number
  usedAt: string
  reverted: boolean
}

export interface PlatformVoucher extends Omit<PlatformVoucherInput, 'audience'> {
  id: string
  audience: string
  usedCount: number
  isActive: boolean
  state: string
}

export const promoApi = {
  vouchers: (q: string, page = 1, pageSize = 20, state?: VoucherStateFilter, type?: VoucherType) =>
    apiRequest<{ items: PlatformVoucher[]; totalCount: number }>(
      `/admin/vouchers?page=${page}&pageSize=${pageSize}${q ? `&q=${encodeURIComponent(q)}` : ''}${state ? `&state=${state}` : ''}${type ? `&type=${type}` : ''}`),
  createVoucher: (body: PlatformVoucherInput) => apiCommand<PlatformVoucher>('/admin/vouchers', { method: 'POST', body }),
  updateVoucher: (id: string, body: PlatformVoucherInput) => apiCommand<PlatformVoucher>(`/admin/vouchers/${id}`, { method: 'PUT', body }),
  stopVoucher: (id: string) => apiCommand<PlatformVoucher>(`/admin/vouchers/${id}/stop`, { method: 'POST' }),
  resumeVoucher: (id: string) => apiCommand<PlatformVoucher>(`/admin/vouchers/${id}/resume`, { method: 'POST' }),
  deleteVoucher: (id: string) => apiCommand(`/admin/vouchers/${id}`, { method: 'DELETE' }),
  usages: (id: string, q: string, page: number) =>
    apiRequest<{ items: VoucherUsage[]; totalCount: number }>(`/admin/vouchers/${id}/usages?page=${page}&pageSize=10${q ? `&q=${encodeURIComponent(q)}` : ''}`),
  provinces: () => apiRequest<{ code: string; name: string }[]>('/admin-divisions'),
  grantCoins: (userId: string, delta: number, reason: string) =>
    apiCommand<number>(`/admin/users/${userId}/coins`, { method: 'POST', body: { delta, reason } }),
}
