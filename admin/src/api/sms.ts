import { apiRequest } from './http'
import type { PagedResult } from './admin'

// SPEC 7.2 giám sát SMS: tổng tin, theo ngày / mục đích, độ trễ, gói còn lại, tra cứu theo số điện thoại

export type SmsStatus = 'Queued' | 'Sent' | 'Delivered' | 'Failed'

export const SMS_STATUS_LABEL: Record<SmsStatus, string> = {
  Queued: 'Chờ gửi',
  Sent: 'Đã gửi, chờ báo cáo',
  Delivered: 'Đã tới máy',
  Failed: 'Thất bại',
}

export interface SmsMonitor {
  from: string
  to: string
  total: number
  delivered: number
  sent: number
  failed: number
  queued: number
  avgSendLatencyMs: number | null
  avgDeliveryLatencyMs: number | null
  withinFiveSeconds: number
  packageQuota: number
  packageStart: string
  packageUsed: number
  packageRemaining: number
  days: { day: string; total: number; delivered: number; failed: number }[]
  byPurpose: { purpose: string; label: string; total: number; delivered: number; failed: number }[]
  busyPhones: { phoneMasked: string; messages: number; lastAt: string }[]
  /** Thresholds crossed (HSMT 3.2.5 d): FAILED_RATE, PACKAGE, OTP_ABUSE */
  alerts: { code: string; message: string }[]
  /** OTP requests refused as abuse in the last 24 hours (security log OTP_ABUSE) */
  recentAbuse: { occurredAt: string; reason: string; reasonLabel: string; target: string; purpose: string | null; ip: string | null }[]
}

export interface SmsMessageRow {
  id: string
  provider: string
  phoneMasked: string
  purpose: string
  purposeLabel: string
  content: string
  requestId: string | null
  status: SmsStatus
  error: string | null
  attempts: number
  queuedAt: string
  sentAt: string | null
  deliveredAt: string | null
  sendLatencyMs: number | null
  deliveryLatencyMs: number | null
}

const q = (params: Record<string, string | number | boolean | undefined | null>) =>
  new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '').map(([k, v]) => [k, String(v)])).toString()

export const smsApi = {
  monitor: (p: { from: string; to: string }) => apiRequest<SmsMonitor>(`/admin/sms/monitor?${q(p)}`),
  messages: (p: { phone?: string; status?: SmsStatus; purpose?: string; from?: string; to?: string; page: number; pageSize: number }) =>
    apiRequest<PagedResult<SmsMessageRow>>(`/admin/sms/messages?${q(p)}`),
}
