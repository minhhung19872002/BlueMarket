// UC08 "Thông tin tài khoản": the signed-in person's own account (shop owner or staff) — the same /account endpoints as the
// buyer's "Hồ sơ" page on the web. A new phone / email is confirmed by the code sent to that new contact.
import { apiCommand, apiRequest } from './http'

export type Gender = 'Male' | 'Female' | 'Other'

export interface MyAccount {
  id: string
  fullName: string
  phone: string | null
  email: string | null
  username: string | null
  avatarUrl: string | null
  gender: Gender | null
  dateOfBirth: string | null
  createdAt: string
}

export interface ProfileInput {
  fullName: string
  gender: Gender | null
  dateOfBirth: string | null
}

export const GENDER_LABELS: Record<Gender, string> = { Male: 'Nam', Female: 'Nữ', Other: 'Khác' }

/** Body of PUT /account/profile: trimmed name, empty date → null */
export const profileBody = (v: { fullName: string; gender?: Gender | null; dateOfBirth?: string | null }): ProfileInput => ({
  fullName: v.fullName.trim(),
  gender: v.gender ?? null,
  dateOfBirth: v.dateOfBirth?.trim() ? v.dateOfBirth.trim() : null,
})

/** A new contact the server can send a code to: a Vietnamese mobile number (0xxxxxxxxx / +84…) or an email; null otherwise */
export const contactKind = (raw: string): 'phone' | 'email' | null => {
  const v = raw.trim()
  if (/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v)) return 'email'
  const digits = v.replace(/[\s.-]/g, '')
  return /^(\+?84|0)\d{9}$/.test(digits) ? 'phone' : null
}

export const accountApi = {
  me: () => apiRequest<MyAccount>('/account/me'),
  updateProfile: (body: ProfileInput) => apiCommand('/account/profile', { method: 'PUT', body }),
  setAvatar: (assetId: string) => apiCommand<string>('/account/avatar', { method: 'PUT', body: { assetId } }),
  requestContactChange: (newValue: string) =>
    apiRequest<{ expiresInSeconds: number; resendAfterSeconds: number }>('/account/contact/otp', { method: 'POST', body: { newValue } }),
  confirmContactChange: (newValue: string, code: string) => apiCommand('/account/contact', { method: 'PUT', body: { newValue, code } }),
}
