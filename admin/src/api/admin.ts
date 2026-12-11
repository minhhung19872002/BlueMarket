import { apiCommand, apiRequest } from './http'
import type { AuthResult } from '../stores/auth'

export interface Me {
  id: string
  fullName: string
  username: string | null
  mustChangePassword: boolean
  roles: string[]
  permissions: string[]
  // ATTT 1.3c-d: null when the password never expires for this account
  passwordExpiry?: { expiresAt: string; daysLeft: number; shouldWarn: boolean } | null
  // ATTT 2.1: sign out after this many idle minutes (0 = off)
  idleTimeoutMinutes?: number
}

export interface AdminIpRule {
  id: string
  cidr: string
  note: string | null
  isActive: boolean
  createdAt: string
}

export interface AdminIpRules {
  yourIp: string | null
  yourIpAllowed: boolean
  items: AdminIpRule[]
}

export interface UserPermissions {
  userId: string
  roleCodes: string[]
  fromRoles: string[]
  granted: string[]
  denied: string[]
  effective: string[]
}

export interface PagedResult<T> {
  items: T[]
  totalCount: number
  page: number
  pageSize: number
}

export type UserStatus = 'Active' | 'Locked' | 'Deleted'

export interface AdminUser {
  id: string
  fullName: string
  phone: string | null
  email: string | null
  username: string | null
  status: UserStatus
  lockReason: string | null
  roles: string[]
  createdAt: string
  lastLoginAt: string | null
  twoFactorEnabled?: boolean
  department?: string | null
  position?: string | null
}

export type MasterKind = 'color' | 'size' | 'unit' | 'shelf'

export interface SystemMasterItem {
  id: string
  code: string | null
  name: string
  hex: string | null
  group: string | null
  baseUnit: string | null
  conversionFactor: number | null
  location: string | null
  isActive: boolean
  sortOrder: number
}

export type SystemMasterInput = Omit<SystemMasterItem, 'id'>

export interface SecretSetting {
  key: string
  group: string
  label: string
  description: string
  environmentVariable: string
  source: 'database' | 'environment' | null
  hint: string | null
  updatedAt: string | null
}

export interface UpdateStaffInput {
  fullName: string
  phone?: string
  email?: string
  username?: string
  department?: string
  position?: string
}

export interface CreateStaffInput {
  fullName: string
  phone?: string
  email?: string
  username?: string
  department?: string
  position?: string
  roleIds: string[]
  sendCredentials: boolean
}

export interface Permission {
  code: string
  module: string
  name: string
}

export interface Role {
  id: string
  code: string
  name: string
  description: string
  isSystem: boolean
  permissions: string[]
  userCount: number
}

export interface SystemParameter {
  key: string
  value: string
  dataType: string
  group: string
  name: string
  description: string
  version: number
  updatedAt: string | null
  id: string
}

export interface AuditLog {
  id: string
  userId: string | null
  userName: string | null
  ip: string | null
  // CREATE / UPDATE / DELETE from the change journal; LOGIN…, VIEW_PERSONAL_DATA, SEARCH_SYSTEM_LOG… from explicit records
  action: string
  entity: string
  entityId: string | null
  oldValue: string | null
  newValue: string | null
  occurredAt: string
}

const query = (params: Record<string, string | number | boolean | undefined | null>) => {
  const qs = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== null && v !== '') qs.set(k, String(v))
  const s = qs.toString()
  return s ? `?${s}` : ''
}

export const adminApi = {
  login: (identifier: string, password: string, captchaToken?: string | null) =>
    apiRequest<AuthResult>('/auth/login', { method: 'POST', body: { identifier, password, captchaToken: captchaToken ?? undefined }, auth: false }),
  logout: () => apiCommand('/auth/logout', { method: 'POST', body: {}, auth: false }),
  // UC01 two-step sign-in
  loginTwoFactor: (ticket: string, code: string) =>
    apiRequest<AuthResult>('/auth/login-2fa', { method: 'POST', body: { ticket, code }, auth: false }),
  twoFactorStatus: () => apiRequest<{ enabled: boolean; enabledAt: string | null }>('/account/two-factor'),
  twoFactorSetup: (password: string) =>
    apiRequest<{ secret: string; otpAuthUri: string }>('/account/two-factor/setup', { method: 'POST', body: { password } }),
  twoFactorEnable: (code: string) => apiCommand('/account/two-factor/enable', { method: 'POST', body: { code } }),
  twoFactorDisable: (password: string, code: string) => apiCommand('/account/two-factor/disable', { method: 'POST', body: { password, code } }),
  resetTwoFactor: (id: string, reason: string) => apiCommand(`/admin/users/${id}/two-factor/reset`, { method: 'POST', body: { reason } }),
  me: () => apiRequest<Me>('/account/me'),
  changePassword: (currentPassword: string, newPassword: string) =>
    apiCommand('/account/password', { method: 'PUT', body: { currentPassword, newPassword } }),

  users: (p: { page: number; pageSize: number; q?: string; status?: UserStatus; adminsOnly?: boolean }) =>
    apiRequest<PagedResult<AdminUser>>(`/admin/users${query(p)}`),
  lockUser: (id: string, reason: string) => apiCommand(`/admin/users/${id}/lock`, { method: 'POST', body: { reason } }),
  unlockUser: (id: string) => apiCommand(`/admin/users/${id}/unlock`, { method: 'POST' }),
  setUserRoles: (id: string, roleIds: string[]) => apiCommand(`/admin/users/${id}/roles`, { method: 'PUT', body: { roleIds } }),
  // UC03 staff accounts
  createStaff: (body: CreateStaffInput) =>
    apiRequest<{ userId: string; temporaryPassword: string; sentTo: string | null }>('/admin/users/staff', { method: 'POST', body }),
  updateStaff: (id: string, body: UpdateStaffInput) => apiCommand(`/admin/users/${id}/staff`, { method: 'PUT', body }),
  deleteStaff: (id: string) => apiCommand(`/admin/users/${id}`, { method: 'DELETE' }),
  updateStaffProfile: (id: string, department: string, position: string) =>
    apiCommand(`/admin/users/${id}/staff-profile`, { method: 'PUT', body: { department, position } }),
  userPermissions: (id: string) => apiRequest<UserPermissions>(`/admin/users/${id}/permissions`),
  setUserPermissions: (id: string, granted: string[], denied: string[]) =>
    apiCommand(`/admin/users/${id}/permissions`, { method: 'PUT', body: { granted, denied } }),
  ipRules: () => apiRequest<AdminIpRules>('/admin/security/ip-rules'),
  saveIpRule: (id: string | null, body: { cidr: string; note: string | null; isActive: boolean }) =>
    apiCommand<string>(id ? `/admin/security/ip-rules/${id}` : '/admin/security/ip-rules', { method: id ? 'PUT' : 'POST', body }),
  deleteIpRule: (id: string) => apiCommand(`/admin/security/ip-rules/${id}`, { method: 'DELETE' }),
  // Shared colour / size / unit / shelf lists shops copy from (UC13 – UC16)
  systemMaster: (kind: MasterKind, keyword?: string) =>
    apiRequest<SystemMasterItem[]>(`/admin/master/${kind}${keyword ? `?keyword=${encodeURIComponent(keyword)}` : ''}`),
  createSystemMaster: (kind: MasterKind, body: SystemMasterInput) => apiCommand<string>(`/admin/master/${kind}`, { method: 'POST', body }),
  updateSystemMaster: (kind: MasterKind, id: string, body: SystemMasterInput) =>
    apiCommand<string>(`/admin/master/${kind}/${id}`, { method: 'PUT', body }),
  deleteSystemMaster: (kind: MasterKind, id: string) => apiCommand(`/admin/master/${kind}/${id}`, { method: 'DELETE' }),
  // ATTT 4.4 provider credentials — values are write-only
  secrets: () => apiRequest<SecretSetting[]>('/admin/security/secrets'),
  setSecret: (key: string, value: string) => apiCommand(`/admin/security/secrets/${encodeURIComponent(key)}`, { method: 'PUT', body: { value } }),
  clearSecret: (key: string) => apiCommand(`/admin/security/secrets/${encodeURIComponent(key)}`, { method: 'DELETE' }),

  permissions: () => apiRequest<Permission[]>('/admin/permissions'),
  roles: (q?: string) => apiRequest<Role[]>(q?.trim() ? `/admin/roles?q=${encodeURIComponent(q.trim())}` : '/admin/roles'),
  createRole: (body: { code: string; name: string; description: string; permissions: string[] }) =>
    apiCommand<string>('/admin/roles', { method: 'POST', body }),
  updateRole: (id: string, body: { code: string; name: string; description: string; permissions: string[] }) =>
    apiCommand<string>(`/admin/roles/${id}`, { method: 'PUT', body }),
  deleteRole: (id: string) => apiCommand(`/admin/roles/${id}`, { method: 'DELETE' }),

  parameters: (group?: string) => apiRequest<SystemParameter[]>(`/admin/system-parameters${query({ group })}`),
  updateParameter: (key: string, value: string, version: number) =>
    apiCommand<SystemParameter>(`/admin/system-parameters/${encodeURIComponent(key)}`, { method: 'PUT', body: { value, version } }),

  auditLogs: (p: { page: number; pageSize: number; action?: string; entity?: string; entityId?: string; userId?: string; from?: string; to?: string }) =>
    apiRequest<PagedResult<AuditLog>>(`/admin/audit-logs${query(p)}`),
}
