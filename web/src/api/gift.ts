import { useQuery } from '@tanstack/react-query';
import { apiCommand, apiRequest } from './http';
import type { OrderStatus, PaymentMethod } from './commerce';

// SPEC 7.1 phiếu quà tặng Công đoàn (UC43) and UC53 mua hộ, nhận hộ

export type GiftVoucherStatus = 'Active' | 'Used' | 'Revoked';

export interface MyGiftVoucher {
  id: string;
  code: string;
  batchName: string;
  description: string | null;
  faceValue: number;
  balance: number;
  validFrom: string;
  expiresAt: string;
  status: GiftVoucherStatus;
  multiUse: boolean;
  usable: boolean;
  shopCount: number;
  shopNames: string[];
}

export interface MyGiftVouchers {
  usableBalance: number;
  usableCount: number;
  items: MyGiftVoucher[];
}

export interface GiftTransaction {
  id: string;
  kind: 'Spend' | 'Refund';
  amount: number;
  orderCode: string | null;
  shopName: string | null;
  note: string;
  placedByOfficer: boolean;
  createdAt: string;
}

export interface GiftOtpSent {
  maskedPhone: string;
  expiresInSeconds: number;
  resendAfterSeconds: number;
}

export interface UnionOfficerInfo {
  isOfficer: boolean;
  unionName: string | null;
  memberCount: number;
}

export interface UnionMember {
  userId: string;
  fullName: string;
  maskedPhone: string | null;
  memberCode: string | null;
  unionName: string | null;
  giftBalance: number;
  giftCount: number;
}

export interface UnionMemberAddress {
  id: string;
  receiverName: string;
  maskedPhone: string | null;
  street: string;
  wardName: string | null;
  provinceName: string | null;
  isDefault: boolean;
}

export interface ProxyOrder {
  id: string;
  code: string;
  memberName: string;
  memberPhoneMasked: string | null;
  shopName: string;
  grandTotal: number;
  status: OrderStatus;
  paymentMethod: PaymentMethod;
  createdAt: string;
}

interface Paged<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export const giftApi = {
  mine: () => apiRequest<MyGiftVouchers>('/account/gift-vouchers'),
  history: (id: string) => apiRequest<GiftTransaction[]>(`/account/gift-vouchers/${id}/history`),
  // The OTP goes to the voucher owner's phone: the buyer's own, or the member an officer buys for
  sendOtp: (forMemberId: string | null) => apiCommand<GiftOtpSent>('/account/gift-vouchers/otp', { method: 'POST', body: { forMemberId } }),
  verifyOtp: (forMemberId: string | null, code: string) =>
    apiRequest<{ ticket: string }>('/account/gift-vouchers/otp/verify', { method: 'POST', body: { forMemberId, code } }),
};

export const unionApi = {
  me: () => apiRequest<UnionOfficerInfo>('/union/me'),
  members: (keyword: string, page: number) =>
    apiRequest<Paged<UnionMember>>(`/union/members?page=${page}&pageSize=20${keyword ? `&keyword=${encodeURIComponent(keyword)}` : ''}`),
  addresses: (memberId: string) => apiRequest<UnionMemberAddress[]>(`/union/members/${memberId}/addresses`),
  giftVouchers: (memberId: string) => apiRequest<MyGiftVoucher[]>(`/union/members/${memberId}/gift-vouchers`),
  orders: (page: number) => apiRequest<Paged<ProxyOrder>>(`/union/orders?page=${page}&pageSize=20`),
};

/** Whether the signed-in member is a union officer (shows "Mua hộ đoàn viên"); cached for 5 minutes. */
export const useUnionOfficer = (enabled: boolean) =>
  useQuery({ queryKey: ['union-me'], queryFn: unionApi.me, enabled, staleTime: 300_000 });
