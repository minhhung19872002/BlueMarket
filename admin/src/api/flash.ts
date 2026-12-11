// UC59 chương trình Flash Sale (CRM): danh sách, tạo, thêm sản phẩm của mọi shop, sao chép, huỷ / mở lại, xoá
import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './admin'
import type { FlashSlot } from './marketing'

export type FlashProgramState = 'Upcoming' | 'Running' | 'Ended' | 'Cancelled'

export const FLASH_STATE_LABEL: Record<FlashProgramState, string> = {
  Upcoming: 'Sắp diễn ra', Running: 'Đang diễn ra', Ended: 'Đã kết thúc', Cancelled: 'Đã huỷ',
}

export interface FlashProgramRow {
  id: string
  name: string | null
  startAt: string
  endAt: string
  status: 'Open' | 'Cancelled'
  state: string
  items: number
  pending: number
  quota: number
  sold: number
}

export interface FlashProgram extends FlashSlot {
  name: string | null
  status: 'Open' | 'Cancelled'
}

export interface PlatformSku {
  skuId: string
  productId: string
  productName: string
  variant: string | null
  price: number
  available: number
  rating: number
  shopName: string
}

export interface FlashItemInput { skuId: string; flashPrice: number; quota: number; perUserLimit: number }

const qs = (p: object) => {
  const s = new URLSearchParams()
  for (const [k, v] of Object.entries(p)) if (v !== undefined && v !== null && v !== '') s.set(k, String(v))
  return s.toString()
}

export const flashApi = {
  programs: (p: { q?: string; state?: FlashProgramState; from?: string; to?: string; page: number; pageSize: number }) =>
    apiRequest<PagedResult<FlashProgramRow>>(`/admin/marketing/flash-programs?${qs(p)}`),
  program: (id: string) => apiRequest<FlashProgram>(`/admin/marketing/flash-programs/${id}`),
  create: (body: { date: string; hour: number; minDiscountBp: number; minRating: number; categoryIds: string[]; name: string }) =>
    apiCommand<string>('/admin/marketing/flash-slots', { method: 'POST', body }),
  rename: (id: string, name: string) => apiCommand(`/admin/marketing/flash-programs/${id}/name`, { method: 'PUT', body: { name } }),
  addItems: (id: string, items: FlashItemInput[]) => apiCommand<number>(`/admin/marketing/flash-programs/${id}/items`, { method: 'POST', body: { items } }),
  removeItem: (id: string, itemId: string) => apiCommand(`/admin/marketing/flash-programs/${id}/items/${itemId}`, { method: 'DELETE' }),
  copy: (id: string, date: string, hour: number) => apiCommand<string>(`/admin/marketing/flash-programs/${id}/copy`, { method: 'POST', body: { date, hour } }),
  // UC59 Sửa khung giờ (Phase 17 item 28): only before the programme starts
  reschedule: (id: string, date: string, hour: number) => apiCommand(`/admin/marketing/flash-programs/${id}/time`, { method: 'PUT', body: { date, hour } }),
  setStatus: (id: string, open: boolean) => apiCommand(`/admin/marketing/flash-programs/${id}/status`, { method: 'PUT', body: { open } }),
  remove: (id: string) => apiCommand(`/admin/marketing/flash-programs/${id}`, { method: 'DELETE' }),
  skus: (q: string) => apiRequest<PlatformSku[]>(`/admin/marketing/skus?${qs({ q })}`),
}
