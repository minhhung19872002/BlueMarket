import { api, command } from '@/lib/api';
import { withCaptcha } from '@/lib/captcha';
import type { AuthResult } from '@/lib/types';

export interface CmsPage { slug: string; title: string; content: string; updatedAt: string }
export interface ConsentStatus { policyVersion: string; accepted: boolean; acceptedAt: string | null }

export const PRIVACY_SLUG = 'chinh-sach-bao-mat';

export const consentApi = {
  page: (slug: string) => api<CmsPage>(`/cms/${encodeURIComponent(slug)}`, { auth: false }),
  status: () => api<ConsentStatus>('/account/consents'),
  accept: () => api<ConsentStatus>('/account/consents', { method: 'POST', body: {} }),
};

export const passwordApi = {
  change: (currentPassword: string, newPassword: string) =>
    command('/account/password', { method: 'PUT', body: { currentPassword, newPassword } }),
};

// ---------- Sign-up, activation, password reset (M05, M06, M08) ----------

export type OtpPurpose = 'Register' | 'Activate' | 'ResetPassword';
export interface OtpIssued { expiresInSeconds: number; resendAfterSeconds: number }

export interface MembershipInput {
  unionOrganizationId: string | null;
  provinceCode: string | null;
  wardCode: string | null;
  memberCode: string | null;
}

export interface ActivationPreview { maskedName: string; unionName: string | null; maskedPhone: string }

export const authFlowApi = {
  sendOtp: (target: string, purpose: OtpPurpose) =>
    withCaptcha((captchaToken) => api<OtpIssued>('/auth/otp/send', { body: { target, purpose, captchaToken }, auth: false })),
  verifyOtp: (target: string, purpose: OtpPurpose, code: string) =>
    api<{ ticket: string }>('/auth/otp/verify', { body: { target, purpose, code }, auth: false }),
  register: (body: { target: string; ticket: string; password: string; fullName: string; acceptTerms: boolean; device: string; member: MembershipInput }) =>
    api<AuthResult>('/auth/register', { body, auth: false }),
  activationPreview: (phone: string, ticket: string) => api<ActivationPreview>('/auth/activate/preview', { body: { phone, ticket }, auth: false }),
  activate: (body: { phone: string; ticket: string; password: string; acceptTerms: boolean; device: string }) =>
    api<AuthResult>('/auth/activate', { body, auth: false }),
  forgotPassword: (target: string) =>
    withCaptcha((captchaToken) => api<OtpIssued>('/auth/forgot-password', { body: { target, captchaToken }, auth: false })),
  resetPassword: (target: string, ticket: string, newPassword: string) =>
    command('/auth/reset-password', { body: { target, ticket, newPassword }, auth: false }),
};

// ---------- Directories: administrative units (2 levels), union organisations ----------

export interface AdminDivision { code: string; name: string; level: string; parentCode: string | null }
export type UnionLevel = 'Confederation' | 'Provincial' | 'Grassroots';
export interface UnionOrganization {
  id: string; code: string; name: string; level: UnionLevel; parentId: string | null; provinceCode: string | null; hasChildren: boolean;
}

export const directoryApi = {
  /** Provinces without a parent, the wards of a province with one */
  divisions: (parent?: string | null) =>
    api<AdminDivision[]>(`/admin-divisions${parent ? `?parent=${encodeURIComponent(parent)}` : ''}`, { auth: false }),
  /** Children of a unit (top level without parentId), or a search by name / code when q is given (max 50) */
  unions: (p: { parentId?: string | null; q?: string; provinceCode?: string | null }) => {
    const qs = Object.entries(p).filter(([, v]) => !!v).map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join('&');
    return api<UnionOrganization[]>(`/union-organizations${qs ? `?${qs}` : ''}`, { auth: false });
  },
};

// ---------- Profile (M11) ----------

export type Gender = 'Male' | 'Female' | 'Other';
export interface Me {
  id: string; fullName: string; phone: string | null; email: string | null; username: string | null; avatarUrl: string | null;
  gender: Gender | null; dateOfBirth: string | null; mustChangePassword: boolean; createdAt: string;
}
export interface MyMembership extends MembershipInput {
  unionPath: string | null;
  verification: 'Unverified' | 'Verified' | 'Rejected';
  rejectReason: string | null;
  source: 'SelfRegistered' | 'Imported';
}
export interface MediaAsset { id: string; kind: string; url: string | null; thumbnailUrl: string | null }

export const profileApi = {
  me: () => api<Me>('/account/me'),
  membership: () => api<MyMembership | null>('/account/union-membership'),
  /** dateOfBirth as yyyy-MM-dd */
  update: (body: { fullName: string; gender: Gender | null; dateOfBirth: string | null }) => command('/account/profile', { method: 'PUT', body }),
  uploadAvatar: (uri: string) => {
    const form = new FormData();
    // React Native's FormData takes { uri, name, type } for a file on the phone
    form.append('file', { uri, name: 'avatar.jpg', type: 'image/jpeg' } as unknown as Blob);
    return api<MediaAsset>('/media/avatar', { form });
  },
  setAvatar: (assetId: string) => api<string>('/account/avatar', { method: 'PUT', body: { assetId } }),
};

// ---------- Account deletion (M12) ----------

export const deleteAccountApi = {
  sendOtp: () => api<OtpIssued>('/account/delete/otp', { method: 'POST', body: {} }),
  remove: (confirm: { password?: string; code?: string }) => command('/account/delete', { body: confirm }),
};

// ---------- Address book (M60) ----------

export type AddressType = 'Home' | 'Office' | 'Union';
export interface AddressDetail {
  id: string; receiverName: string; phone: string; provinceCode: string; provinceName: string; wardCode: string; wardName: string;
  street: string; type: AddressType; isDefault: boolean; needsUpdate: boolean;
}
export interface AddressInput {
  receiverName: string; phone: string; provinceCode: string; wardCode: string; street: string; lat: number | null; lng: number | null;
  type: AddressType; isDefault: boolean;
}

export const addressApi = {
  list: () => api<AddressDetail[]>('/account/addresses'),
  create: (body: AddressInput) => command<AddressDetail>('/account/addresses', { body }),
  update: (id: string, body: AddressInput) => command<AddressDetail>(`/account/addresses/${id}`, { method: 'PUT', body }),
  setDefault: (id: string) => command(`/account/addresses/${id}/default`, { method: 'POST', body: {} }),
  remove: (id: string) => command(`/account/addresses/${id}`, { method: 'DELETE' }),
};

// ---------- Notification preferences (M92) ----------

export type NotificationCategory = 'Order' | 'Promotion' | 'Wallet' | 'Activity';
export type NotificationChannel = 'InApp' | 'Email' | 'Sms' | 'Push';
export interface NotificationPref { category: NotificationCategory; channel: NotificationChannel; enabled: boolean; locked: boolean }

export const notificationPrefsApi = {
  get: () => api<{ prefs: NotificationPref[]; hasEmail: boolean; hasPhone: boolean }>('/notifications/prefs'),
  save: (prefs: { category: NotificationCategory; channel: NotificationChannel; enabled: boolean }[]) =>
    command('/notifications/prefs', { method: 'PUT', body: { prefs } }),
};
