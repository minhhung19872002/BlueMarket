import { apiRequest } from './http';
import type { AuthResult } from '../stores/auth';

// UC40: đơn vị công đoàn, hồ sơ đoàn viên, kích hoạt tài khoản đã import

export type UnionLevel = 'Confederation' | 'Provincial' | 'Grassroots';
export type MemberVerification = 'Unverified' | 'Verified' | 'Rejected';

export interface UnionOrganization {
  id: string;
  code: string;
  name: string;
  level: UnionLevel;
  parentId: string | null;
  provinceCode: string | null;
  hasChildren: boolean;
}

export interface MembershipInput {
  unionOrganizationId: string | null;
  provinceCode: string | null;
  wardCode: string | null;
  memberCode: string | null;
}

export interface MyMembership extends MembershipInput {
  unionPath: string | null;
  verification: MemberVerification;
  rejectReason: string | null;
  source: 'SelfRegistered' | 'Imported';
}

export const VERIFICATION_LABEL: Record<MemberVerification, string> = {
  Unverified: 'Chưa xác minh đoàn viên',
  Verified: 'Đã xác minh đoàn viên',
  Rejected: 'Không được xác minh',
};

export const membersApi = {
  unions: (params: { parentId?: string | null; q?: string; provinceCode?: string | null }) => {
    const qs = new URLSearchParams();
    if (params.parentId) qs.set('parentId', params.parentId);
    if (params.q) qs.set('q', params.q);
    if (params.provinceCode) qs.set('provinceCode', params.provinceCode);
    return apiRequest<UnionOrganization[]>(`/union-organizations?${qs}`, { auth: false });
  },

  myMembership: () => apiRequest<MyMembership | null>('/account/union-membership'),

  updateMembership: (body: MembershipInput) =>
    apiRequest<MyMembership | null>('/account/union-membership', { method: 'PUT', body }),

  activate: (body: { phone: string; ticket: string; password: string; fullName?: string; acceptTerms: boolean }) =>
    apiRequest<AuthResult>('/auth/activate', { method: 'POST', body, auth: false }),
};
