import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './admin'

// UC40: cây tổ chức công đoàn, xác minh đoàn viên

export type UnionLevel = 'Confederation' | 'Provincial' | 'Grassroots'
export type MemberVerification = 'Unverified' | 'Verified' | 'Rejected'
export type MemberSource = 'SelfRegistered' | 'Imported'

export const UNION_LEVEL_LABEL: Record<UnionLevel, string> = {
  Confederation: 'Tổng Liên đoàn',
  Provincial: 'LĐLĐ tỉnh / CĐ ngành',
  Grassroots: 'Công đoàn cơ sở',
}

export const VERIFICATION_LABEL: Record<MemberVerification, string> = {
  Unverified: 'Chưa xác minh',
  Verified: 'Đã xác minh',
  Rejected: 'Từ chối',
}

export interface UnionRow {
  id: string
  code: string
  name: string
  level: UnionLevel
  parentId: string | null
  parentName: string | null
  provinceCode: string | null
  isActive: boolean
  sortOrder: number
  childCount: number
  memberCount: number
}

export interface UnionInput {
  code: string
  name: string
  level: UnionLevel
  parentId: string | null
  provinceCode: string | null
  isActive: boolean
  sortOrder: number
}

export interface MemberRow {
  userId: string
  fullName: string
  phoneMasked: string | null
  memberCode: string | null
  unionOrganizationId: string | null
  unionName: string | null
  provinceCode: string | null
  source: MemberSource
  verification: MemberVerification
  rejectReason: string | null
  status: string
  isUnionOfficer: boolean
  createdAt: string
}

const q = (params: Record<string, string | number | boolean | undefined | null>) =>
  new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '').map(([k, v]) => [k, String(v)])).toString()

export const membersApi = {
  unions: (p: { keyword?: string; level?: UnionLevel; parentId?: string; isActive?: boolean; page: number; pageSize: number }) =>
    apiRequest<PagedResult<UnionRow>>(`/admin/union-organizations?${q(p)}`),
  saveUnion: (id: string | undefined, body: UnionInput) =>
    apiCommand<string>(id ? `/admin/union-organizations/${id}` : '/admin/union-organizations', { method: id ? 'PUT' : 'POST', body }),
  deleteUnion: (id: string) => apiCommand(`/admin/union-organizations/${id}`, { method: 'DELETE' }),
  members: (p: { keyword?: string; verification?: MemberVerification; unionOrganizationId?: string; source?: MemberSource; page: number; pageSize: number }) =>
    apiRequest<PagedResult<MemberRow>>(`/admin/members?${q(p)}`),
  verify: (body: { userIds: string[]; approve: boolean; reason?: string }) => apiCommand<number>('/admin/members/verify', { method: 'POST', body }),
}
