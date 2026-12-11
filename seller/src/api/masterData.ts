// UC13 màu / UC14 đơn vị tính / UC15 kệ hàng / UC16 size — the shop's own lists and the platform lists to copy from.
import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './seller'

export type MasterKind = 'color' | 'size' | 'unit' | 'shelf'

export interface MasterItem {
  id: string
  code: string | null
  name: string
  hex: string | null
  group: string | null
  baseUnit: string | null
  conversionFactor: number | null
  warehouseId: string | null
  warehouseName: string | null
  location: string | null
  isActive: boolean
  sortOrder: number
  fromSystem: boolean
  createdAt: string
}

export interface MasterItemInput {
  code?: string | null
  name: string
  hex?: string | null
  group?: string | null
  baseUnit?: string | null
  conversionFactor?: number | null
  warehouseId?: string | null
  location?: string | null
  isActive: boolean
  sortOrder: number
}

export interface SystemMasterItem {
  id: string
  code: string | null
  name: string
  hex: string | null
  group: string | null
  baseUnit: string | null
  conversionFactor: number | null
  location: string | null
  alreadyAdded: boolean
}

export interface MasterListQuery {
  keyword?: string
  isActive?: boolean
  page: number
  pageSize: number
}

const base = (shopId: string, kind: MasterKind) => `/seller/shops/${shopId}/master/${kind}`

export const masterDataApi = {
  list: (shopId: string, kind: MasterKind, q: MasterListQuery) => {
    const qs = new URLSearchParams({ page: String(q.page), pageSize: String(q.pageSize) })
    if (q.keyword) qs.set('keyword', q.keyword)
    if (q.isActive !== undefined) qs.set('isActive', String(q.isActive))
    return apiRequest<PagedResult<MasterItem>>(`${base(shopId, kind)}?${qs}`)
  },
  create: (shopId: string, kind: MasterKind, body: MasterItemInput) => apiCommand<string>(base(shopId, kind), { method: 'POST', body }),
  update: (shopId: string, kind: MasterKind, id: string, body: MasterItemInput) =>
    apiCommand<string>(`${base(shopId, kind)}/${id}`, { method: 'PUT', body }),
  setActive: (shopId: string, kind: MasterKind, ids: string[], isActive: boolean) =>
    apiCommand<number>(`${base(shopId, kind)}/status`, { method: 'POST', body: { ids, isActive } }),
  remove: (shopId: string, kind: MasterKind, ids: string[]) => apiCommand<number>(`${base(shopId, kind)}/delete`, { method: 'POST', body: { ids } }),
  system: (shopId: string, kind: MasterKind, keyword?: string) =>
    apiRequest<SystemMasterItem[]>(`${base(shopId, kind)}/system${keyword ? `?keyword=${encodeURIComponent(keyword)}` : ''}`),
  /** Shelves go into the shop's branch `warehouseId` (UC15, L261). */
  fromSystem: (shopId: string, kind: MasterKind, ids: string[], warehouseId?: string) =>
    apiCommand<{ added: number; skipped: number }>(`${base(shopId, kind)}/from-system`, { method: 'POST', body: { ids, warehouseId: warehouseId ?? null } }),
}
