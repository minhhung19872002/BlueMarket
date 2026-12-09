import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './admin'

// HSMT 3.1: TLĐ tra cứu nhật ký CSDL / máy chủ (qua Loki, câu truy vấn do máy chủ dựng từ bộ lọc) và truy cập khẩn cấp

export type SystemLogSource = 'db' | 'host'
export type SystemLogLevel = 'Warning' | 'Error'

export interface SystemLogEntry {
  time: string
  source: string | null
  origin: string | null
  line: string
}

export interface SystemLogResult {
  query: string
  from: string
  to: string
  limit: number
  entries: SystemLogEntry[]
}

export interface SystemLogFilter {
  from?: string
  to?: string
  user?: string
  level?: SystemLogLevel
  keyword?: string
  limit: number
}

export type BreakGlassStatus = 'Pending' | 'Approved' | 'Rejected' | 'Revoked' | 'Expired'

export const BREAK_GLASS_STATUS_LABEL: Record<BreakGlassStatus, string> = {
  Pending: 'Chờ duyệt',
  Approved: 'Đang hiệu lực',
  Rejected: 'Từ chối',
  Revoked: 'Đã thu hồi',
  Expired: 'Hết hạn',
}

export interface BreakGlassRow {
  id: string
  userId: string
  userName: string | null
  reason: string
  permissions: string[]
  minutes: number
  status: BreakGlassStatus
  requestedAt: string
  expiresAt: string
  decidedByName: string | null
  decidedAt: string | null
  decisionNote: string | null
  useCount: number
}

export interface BreakGlassPermission { code: string; name: string }

const q = (params: Record<string, string | number | undefined | null>) =>
  new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '').map(([k, v]) => [k, String(v)])).toString()

export const systemLogsApi = {
  search: (source: SystemLogSource, f: SystemLogFilter) =>
    apiRequest<SystemLogResult>(`/admin/system-logs/${source}?${q({ ...f })}`),
}

export const breakGlassApi = {
  permissions: () => apiRequest<BreakGlassPermission[]>('/admin/break-glass/permissions'),
  mine: () => apiRequest<BreakGlassRow[]>('/admin/break-glass/mine'),
  request: (body: { reason: string; permissions: string[]; minutes: number }) =>
    apiCommand<string>('/admin/break-glass', { method: 'POST', body }),
  list: (p: { status?: BreakGlassStatus; page: number; pageSize: number }) =>
    apiRequest<PagedResult<BreakGlassRow>>(`/admin/break-glass?${q(p)}`),
  approve: (id: string, note?: string) => apiCommand(`/admin/break-glass/${id}/approve`, { method: 'POST', body: { note } }),
  reject: (id: string, note: string) => apiCommand(`/admin/break-glass/${id}/reject`, { method: 'POST', body: { note } }),
  revoke: (id: string, note: string) => apiCommand(`/admin/break-glass/${id}/revoke`, { method: 'POST', body: { note } }),
}
