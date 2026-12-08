// UC10 Danh mục khách hàng / nhà cung cấp of the shop.
import { apiCommand, apiRequest, ApiError } from './http'
import { download } from './orders'
import type { PagedResult } from './seller'
import { useAuthStore } from '../stores/auth'

export type PartnerType = 'Customer' | 'Supplier' | 'Both'

export const PARTNER_TYPE_LABELS: Record<PartnerType, string> = { Customer: 'Khách hàng', Supplier: 'Nhà cung cấp', Both: 'Cả hai' }

export interface PartnerRow {
  id: string
  code: string
  name: string
  type: PartnerType
  taxCode: string | null
  phone: string | null
  email: string | null
  contactName: string | null
  groupName: string | null
  debtLimit: number | null
  isActive: boolean
  addressCount: number
  createdAt: string
}

export interface PartnerAddress {
  id: string
  label: string
  contactName: string | null
  phone: string | null
  provinceCode: string
  provinceName: string | null
  wardCode: string
  wardName: string | null
  street: string
  isDefault: boolean
}

export interface PartnerDetail extends Omit<PartnerRow, 'addressCount'> {
  note: string | null
  updatedAt: string | null
  addresses: PartnerAddress[]
}

export interface PartnerInput {
  code?: string | null
  name: string
  type: PartnerType
  taxCode?: string | null
  phone?: string | null
  email?: string | null
  contactName?: string | null
  groupName?: string | null
  debtLimit?: number | null
  note?: string | null
  isActive: boolean
}

export interface PartnerAddressInput {
  label?: string | null
  contactName?: string | null
  phone?: string | null
  provinceCode: string
  wardCode: string
  street: string
}

export interface PartnerFilter {
  keyword?: string
  type?: PartnerType
  isActive?: boolean
  group?: string
  sort?: string
}

export interface PartnerImportResult {
  total: number
  created: number
  updated: number
  errors: { row: number; column: string; message: string }[]
}

const base = (shopId: string) => `/seller/shops/${shopId}/partners`

const filterQuery = (f: PartnerFilter) => {
  const qs = new URLSearchParams()
  if (f.keyword) qs.set('keyword', f.keyword)
  if (f.type) qs.set('type', f.type)
  if (f.isActive !== undefined) qs.set('isActive', String(f.isActive))
  if (f.group) qs.set('group', f.group)
  if (f.sort) qs.set('sort', f.sort)
  return qs
}

export const partnersApi = {
  list: (shopId: string, f: PartnerFilter, page: number, pageSize: number) => {
    const qs = filterQuery(f)
    qs.set('page', String(page))
    qs.set('pageSize', String(pageSize))
    return apiRequest<PagedResult<PartnerRow>>(`${base(shopId)}?${qs}`)
  },
  get: (shopId: string, id: string) => apiRequest<PartnerDetail>(`${base(shopId)}/${id}`),
  create: (shopId: string, body: PartnerInput) => apiCommand<string>(base(shopId), { method: 'POST', body }),
  update: (shopId: string, id: string, body: PartnerInput) => apiCommand<string>(`${base(shopId)}/${id}`, { method: 'PUT', body }),
  setActive: (shopId: string, ids: string[], isActive: boolean) => apiCommand<number>(`${base(shopId)}/status`, { method: 'POST', body: { ids, isActive } }),
  remove: (shopId: string, ids: string[]) => apiCommand<number>(`${base(shopId)}/delete`, { method: 'POST', body: { ids } }),
  addAddress: (shopId: string, id: string, body: PartnerAddressInput) => apiCommand<string>(`${base(shopId)}/${id}/addresses`, { method: 'POST', body }),
  updateAddress: (shopId: string, id: string, addressId: string, body: PartnerAddressInput) =>
    apiCommand<string>(`${base(shopId)}/${id}/addresses/${addressId}`, { method: 'PUT', body }),
  defaultAddress: (shopId: string, id: string, addressId: string) =>
    apiCommand(`${base(shopId)}/${id}/addresses/${addressId}/default`, { method: 'POST', body: {} }),
  removeAddress: (shopId: string, id: string, addressId: string) => apiCommand(`${base(shopId)}/${id}/addresses/${addressId}`, { method: 'DELETE' }),
  template: (shopId: string) => download(`${base(shopId)}/template`),
  exportSheet: (shopId: string, f: PartnerFilter) => download(`${base(shopId)}/export?${filterQuery(f)}`),

  importSheet: async (shopId: string, file: File): Promise<{ data: PartnerImportResult; message: string }> => {
    const form = new FormData()
    form.append('file', file)
    const token = useAuthStore.getState().accessToken
    const res = await fetch(`/api${base(shopId)}/import`, {
      method: 'POST', body: form, credentials: 'include', headers: token ? { Authorization: `Bearer ${token}` } : {},
    })
    const body = (await res.json().catch(() => null)) as
      { success: boolean; data: PartnerImportResult; message: string; errors: { field: string; message: string }[] } | null
    if (!res.ok || !body?.success) throw new ApiError(res.status, body?.errors?.[0]?.message ?? body?.message ?? 'Không tải được tệp.', body?.errors ?? [])
    return { data: body.data, message: body.message }
  },
}
