import { ApiError, apiCommand, apiRequest, refreshSession } from './http'
import type { PagedResult } from './admin'
import { fetchFile } from './platform'
import { useAuthStore } from '../stores/auth'

// D. CRM: UC60 khách hàng (hồ sơ 360°, lịch sử mua, voucher đã dùng, import), UC61 trạng thái, UC62 hạng khách hàng

export const CRM_COLORS = ['default', 'blue', 'green', 'gold', 'orange', 'red', 'purple', 'cyan', 'magenta', 'lime', 'geekblue', 'volcano'] as const
export type CrmColor = (typeof CRM_COLORS)[number]

export interface CustomerStatus {
  id: string
  code: string
  name: string
  color: CrmColor
  description: string | null
  sortOrder: number
  isActive: boolean
  customerCount: number
}
export type CustomerStatusInput = Omit<CustomerStatus, 'id' | 'customerCount'>

export interface CustomerTier {
  id: string
  code: string
  name: string
  minSpend: number
  minOrders: number
  benefits: string | null
  iconUrl: string | null
  color: CrmColor
  sortOrder: number
  isActive: boolean
  customerCount: number
  // UC62: vouchers kept for this tier (Phase 17 item 30)
  voucherCount: number
}
export type CustomerTierInput = Omit<CustomerTier, 'id' | 'customerCount' | 'voucherCount'>

export type CustomerSort = 'Newest' | 'SpendDesc' | 'OrdersDesc' | 'LastOrderDesc' | 'NameAsc'

export const CUSTOMER_SORT_LABEL: Record<CustomerSort, string> = {
  Newest: 'Mới nhất',
  SpendDesc: 'Chi tiêu cao nhất',
  OrdersDesc: 'Nhiều đơn nhất',
  LastOrderDesc: 'Mua gần đây',
  NameAsc: 'Tên A–Z',
}

export interface CustomerRow {
  userId: string
  fullName: string
  phoneMasked: string | null
  email: string | null
  unionName: string | null
  provinceCode: string | null
  statusId: string | null
  statusName: string | null
  statusColor: CrmColor | null
  tierId: string | null
  tierName: string | null
  tierColor: CrmColor | null
  totalSpend: number
  orderCount: number
  lastOrderAt: string | null
  accountStatus: 'Active' | 'Locked' | 'Deleted' | 'PendingActivation'
  createdAt: string
}

export interface CustomerFilter {
  q?: string
  statusId?: string
  tierId?: string
  unionOrganizationId?: string
  provinceCode?: string
  minSpend?: number
  maxSpend?: number
  sort?: CustomerSort
}

export interface CustomerDetail {
  userId: string
  fullName: string
  phone: string | null
  email: string | null
  gender: 'Male' | 'Female' | 'Other' | null
  dateOfBirth: string | null
  memberCode: string | null
  unionName: string | null
  provinceCode: string | null
  verification: 'Unverified' | 'Verified' | 'Rejected'
  isUnionOfficer: boolean
  accountStatus: CustomerRow['accountStatus']
  createdAt: string
  lastLoginAt: string | null
  source: 'Market' | 'Manual' | 'Imported'
  statusId: string | null
  tierId: string | null
  tierName: string | null
  tierSince: string | null
  totalSpend: number
  orderCount: number
  lastOrderAt: string | null
  rankedAt: string | null
  note: string | null
  tags: string[]
  lifetimeSpend: number
  lifetimeOrders: number
  cancelledOrders: number
  voucherUses: number
  voucherSaved: number
  giftVouchers: number
  giftBalance: number
  wishlist: number
  followedShops: number
}

export interface CustomerOrder { id: string; code: string; shopId: string; shopName: string; status: string; grandTotal: number; createdAt: string }
export interface CustomerVoucherUse {
  voucherId: string
  code: string
  name: string
  orderId: string | null
  orderCode: string | null
  amount: number
  usedAt: string
  reverted: boolean
}

export interface CustomerInput {
  fullName: string
  phone: string
  email: string | null
  unionOrganizationId: string | null
  statusId: string | null
  note: string | null
  tags: string[]
}

export interface CustomerImportResult { total: number; created: number; updated: number; errors: { row: number; column: string; message: string }[] }

const qs = (p: object) => {
  const s = new URLSearchParams()
  for (const [k, v] of Object.entries(p)) if (v !== undefined && v !== null && v !== '') s.set(k, String(v))
  return s.toString()
}

async function upload<T>(path: string, file: File, retried = false): Promise<{ data: T; message: string }> {
  const form = new FormData()
  form.append('file', file)
  const token = useAuthStore.getState().accessToken
  const res = await fetch(`/api${path}`, { method: 'POST', body: form, credentials: 'include', headers: token ? { Authorization: `Bearer ${token}` } : {} })
  if (res.status === 401 && !retried && (await refreshSession())) return upload(path, file, true)
  const body = (await res.json().catch(() => null)) as { success: boolean; data: T; message: string } | null
  if (!res.ok || !body?.success) throw new ApiError(res.status, body?.message ?? 'Không nhập được tệp.')
  return { data: body.data, message: body.message }
}

export const crmApi = {
  statuses: (p: { q?: string; isActive?: boolean; page: number; pageSize: number }) =>
    apiRequest<PagedResult<CustomerStatus>>(`/admin/crm/statuses?${qs(p)}`),
  saveStatus: (id: string | null, body: CustomerStatusInput) =>
    apiCommand<string>(id ? `/admin/crm/statuses/${id}` : '/admin/crm/statuses', { method: id ? 'PUT' : 'POST', body }),
  deleteStatus: (id: string) => apiCommand(`/admin/crm/statuses/${id}`, { method: 'DELETE' }),

  tiers: (p: { q?: string; isActive?: boolean; page: number; pageSize: number }) =>
    apiRequest<PagedResult<CustomerTier>>(`/admin/crm/tiers?${qs(p)}`),
  saveTier: (id: string | null, body: CustomerTierInput) =>
    apiCommand<string>(id ? `/admin/crm/tiers/${id}` : '/admin/crm/tiers', { method: id ? 'PUT' : 'POST', body }),
  deleteTier: (id: string) => apiCommand(`/admin/crm/tiers/${id}`, { method: 'DELETE' }),

  customers: (p: CustomerFilter & { page: number; pageSize: number }) => apiRequest<PagedResult<CustomerRow>>(`/admin/crm/customers?${qs(p)}`),
  exportCustomers: (p: CustomerFilter) => fetchFile(`/admin/crm/customers/export?${qs(p)}`),
  template: () => fetchFile('/admin/crm/customers/template'),
  importCustomers: (file: File) => upload<CustomerImportResult>('/admin/crm/customers/import', file),
  createCustomer: (body: CustomerInput) => apiCommand<string>('/admin/crm/customers', { method: 'POST', body }),
  rank: () => apiCommand<{ ranked: number; tierChanged: number }>('/admin/crm/customers/rank', { method: 'POST' }),
  customer: (userId: string) => apiRequest<CustomerDetail>(`/admin/crm/customers/${userId}`),
  orders: (userId: string, page: number) => apiRequest<PagedResult<CustomerOrder>>(`/admin/crm/customers/${userId}/orders?page=${page}&pageSize=10`),
  vouchers: (userId: string, page: number) =>
    apiRequest<PagedResult<CustomerVoucherUse>>(`/admin/crm/customers/${userId}/vouchers?page=${page}&pageSize=10`),
  updateCustomer: (userId: string, body: { statusId: string | null; note: string | null; tags: string[] }) =>
    apiCommand(`/admin/crm/customers/${userId}`, { method: 'PUT', body }),
}

// ---------- UC63 chiến dịch ----------

export type CampaignChannel = 'InApp' | 'Push' | 'Sms' | 'Email'
export type MarketingCampaignStatus = 'Draft' | 'Scheduled' | 'Sending' | 'Sent' | 'Cancelled'

export const CHANNEL_LABEL: Record<CampaignChannel, string> = { InApp: 'Thông báo in-app', Push: 'Push mobile', Sms: 'SMS', Email: 'Email' }
export const CAMPAIGN_STATUS_LABEL: Record<MarketingCampaignStatus, string> = {
  Draft: 'Nháp', Scheduled: 'Hẹn giờ', Sending: 'Đang gửi', Sent: 'Đã gửi', Cancelled: 'Đã huỷ',
}

/** The API sends a [Flags] enum as "InApp, Sms". */
export const parseChannels = (v: string): CampaignChannel[] => v.split(',').map((s) => s.trim()).filter(Boolean) as CampaignChannel[]

export interface CampaignAudience {
  statusId: string | null
  tierId: string | null
  unionOrganizationId: string | null
  provinceCode: string | null
  minSpend: number | null
  maxSpend: number | null
}

export interface MarketingCampaignRow {
  id: string
  name: string
  startAt: string
  endAt: string
  channels: string
  status: MarketingCampaignStatus
  scheduledAt: string | null
  sentAt: string | null
  recipients: number
  createdAt: string
}

export interface MarketingCampaignInput {
  name: string
  goal: string | null
  startAt: string
  endAt: string
  audience: CampaignAudience
  channels: string
  title: string
  message: string
  voucherId: string | null
  landingPageId: string | null
  link: string | null
}

export interface MarketingCampaign extends Omit<MarketingCampaignInput, 'channels'> {
  id: string
  channels: string
  voucherCode: string | null
  landingPageName: string | null
  landingPageSlug: string | null
  status: MarketingCampaignStatus
  scheduledAt: string | null
  sentAt: string | null
  stats: { recipients: number; opened: number; clicked: number; orders: number; orderValue: number; voucherUses: number }
}

export const campaignApi = {
  list: (p: { q?: string; status?: MarketingCampaignStatus; page: number; pageSize: number }) =>
    apiRequest<PagedResult<MarketingCampaignRow>>(`/admin/crm/campaigns?${qs(p)}`),
  get: (id: string) => apiRequest<MarketingCampaign>(`/admin/crm/campaigns/${id}`),
  audienceCount: (audience: CampaignAudience) => apiRequest<number>('/admin/crm/campaigns/audience-count', { method: 'POST', body: audience }),
  save: (id: string | null, body: MarketingCampaignInput) =>
    apiCommand<string>(id ? `/admin/crm/campaigns/${id}` : '/admin/crm/campaigns', { method: id ? 'PUT' : 'POST', body }),
  send: (id: string, at: string | null) => apiCommand(`/admin/crm/campaigns/${id}/send`, { method: 'POST', body: { at } }),
  cancel: (id: string) => apiCommand(`/admin/crm/campaigns/${id}/cancel`, { method: 'POST' }),
  remove: (id: string) => apiCommand(`/admin/crm/campaigns/${id}`, { method: 'DELETE' }),
}
