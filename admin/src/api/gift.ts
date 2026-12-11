import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './admin'
import { fetchFile } from './platform'

// SPEC 7.1 phiếu quà tặng Công đoàn: đợt phát hành, phát hành, thu hồi, đối soát với cửa hàng, báo cáo cho TLĐ

export type GiftBatchStatus = 'Draft' | 'Issued' | 'Revoked'
export type GiftVoucherStatus = 'Active' | 'Used' | 'Revoked'
export type GiftIssueTarget = 'List' | 'Organizations' | 'All'

export const BATCH_STATUS_LABEL: Record<GiftBatchStatus, string> = { Draft: 'Nháp', Issued: 'Đã phát hành', Revoked: 'Đã thu hồi' }
export const VOUCHER_STATUS_LABEL: Record<GiftVoucherStatus, string> = { Active: 'Còn hiệu lực', Used: 'Đã dùng hết', Revoked: 'Đã thu hồi' }

export interface GiftBatchRow {
  id: string
  code: string
  name: string
  faceValue: number
  validFrom: string
  validTo: string
  multiUse: boolean
  shopCount: number
  status: GiftBatchStatus
  issuedCount: number
  issuedValue: number
  createdAt: string
  /** Trần số phiếu của đợt (SPEC 7.1 "số lượng"); null = không giới hạn */
  maxVouchers: number | null
}

export interface GiftBatch {
  id: string
  code: string
  name: string
  description: string | null
  faceValue: number
  validFrom: string
  validTo: string
  multiUse: boolean
  notifySms: boolean
  shops: { id: string; name: string }[]
  status: GiftBatchStatus
  issuedCount: number
  issuedValue: number
  issuedAt: string | null
  revokedAt: string | null
  revokeReason: string | null
  spent: number
  refunded: number
  remaining: number
  usedCount: number
  fullyUsedCount: number
  maxVouchers: number | null
}

export interface GiftBatchInput {
  name: string
  description: string | null
  faceValue: number
  validFrom: string
  validTo: string
  multiUse: boolean
  shopIds: string[]
  notifySms: boolean
  maxVouchers: number | null
}

export interface GiftIssueInput {
  target: GiftIssueTarget
  identifiers?: string[]
  organizationIds?: string[]
  provinceCode?: string | null
}

export interface GiftIssueResult {
  issued: number
  alreadyHad: number
  ineligible: number
  notFound: string[]
  issuedValue: number
}

export interface GiftVoucherRow {
  id: string
  code: string
  ownerUserId: string
  ownerName: string
  ownerPhoneMasked: string | null
  memberCode: string | null
  unionName: string | null
  faceValue: number
  balance: number
  expiresAt: string
  status: GiftVoucherStatus
  firstUsedAt: string | null
}

export interface GiftTransaction {
  id: string
  kind: 'Spend' | 'Refund'
  amount: number
  orderCode: string | null
  shopName: string | null
  note: string
  placedByOfficer: boolean
  createdAt: string
}

export interface GiftShopRow {
  shopId: string
  shopName: string
  taxCode: string | null
  spent: number
  refunded: number
  net: number
  orders: number
  settlementId: string | null
  settlementPaid: boolean | null
}

export interface GiftShopReport {
  from: string
  to: string
  spent: number
  refunded: number
  net: number
  orders: number
  rows: GiftShopRow[]
}

export interface GiftSettlement {
  id: string
  shopId: string
  shopName: string
  periodFrom: string
  periodTo: string
  spent: number
  refunded: number
  net: number
  orders: number
  isPaid: boolean
  paidAt: string | null
  paymentReference: string | null
  createdAt: string
}

export interface GiftBreakdown {
  key: string
  label: string
  vouchers: number
  issuedValue: number
  usedVouchers: number
  spentNet: number
  remaining: number
}

export interface GiftStats {
  batches: number
  vouchers: number
  issuedValue: number
  members: number
  activatedMembers: number
  usedVouchers: number
  spentNet: number
  remaining: number
  expired: number
  byProvince: GiftBreakdown[]
  byUnion: GiftBreakdown[]
  topShops: GiftShopRow[]
  days: { day: string; spent: number; refunded: number; orders: number }[]
}

const q = (params: Record<string, string | number | boolean | undefined | null>) =>
  new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '').map(([k, v]) => [k, String(v)])).toString()

export const giftApi = {
  batches: (p: { keyword?: string; status?: GiftBatchStatus; page: number; pageSize: number }) =>
    apiRequest<PagedResult<GiftBatchRow>>(`/admin/gift/batches?${q(p)}`),
  batch: (id: string) => apiRequest<GiftBatch>(`/admin/gift/batches/${id}`),
  saveBatch: (id: string | undefined, body: GiftBatchInput) =>
    apiCommand<string>(id ? `/admin/gift/batches/${id}` : '/admin/gift/batches', { method: id ? 'PUT' : 'POST', body }),
  deleteBatch: (id: string) => apiCommand(`/admin/gift/batches/${id}`, { method: 'DELETE' }),
  issue: (id: string, body: GiftIssueInput) => apiCommand<GiftIssueResult>(`/admin/gift/batches/${id}/issue`, { method: 'POST', body }),
  revokeBatch: (id: string, reason: string) => apiCommand<number>(`/admin/gift/batches/${id}/revoke`, { method: 'POST', body: { reason } }),
  vouchers: (p: { batchId?: string; keyword?: string; status?: GiftVoucherStatus; page: number; pageSize: number }) =>
    apiRequest<PagedResult<GiftVoucherRow>>(`/admin/gift/vouchers?${q(p)}`),
  history: (id: string) => apiRequest<GiftTransaction[]>(`/admin/gift/vouchers/${id}/history`),
  revokeVoucher: (id: string) => apiCommand(`/admin/gift/vouchers/${id}/revoke`, { method: 'POST' }),
  shopReport: (p: { from: string; to: string; keyword?: string }) => apiRequest<GiftShopReport>(`/admin/gift/shops?${q(p)}`),
  exportShopReport: (from: string, to: string) => fetchFile(`/admin/gift/shops/export?${q({ from, to })}`),
  settlements: (p: { isPaid?: boolean; page: number; pageSize: number }) =>
    apiRequest<PagedResult<GiftSettlement>>(`/admin/gift/settlements?${q(p)}`),
  createSettlements: (from: string, to: string) => apiCommand<number>('/admin/gift/settlements', { method: 'POST', body: { from, to } }),
  markPaid: (id: string, reference: string) => apiCommand(`/admin/gift/settlements/${id}/paid`, { method: 'POST', body: { reference } }),
  stats: (p: { batchId?: string; from?: string; to?: string }) => apiRequest<GiftStats>(`/admin/gift/stats?${q(p)}`),
  setOfficer: (userId: string, value: boolean) => apiCommand(`/admin/gift/union-officers/${userId}?value=${value}`, { method: 'POST' }),
}
