import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './admin'

// UC55: the operators' "Chat với CSKH" inbox

export type SupportFilter = 'Open' | 'Unread' | 'Mine' | 'Closed' | 'All'

export interface SupportConversationRow {
  id: string
  userId: string
  userName: string
  userPhoneMasked: string | null
  status: 'Open' | 'Closed'
  assignedTo: string | null
  assignedName: string | null
  lastMessagePreview: string | null
  lastMessageAt: string
  unread: number
}

export interface SupportMessage {
  id: string
  fromStaff: boolean
  senderName: string | null
  body: string
  createdAt: string
}

export const supportApi = {
  list: (p: { filter: SupportFilter; q?: string; page: number; pageSize: number }) =>
    apiRequest<PagedResult<SupportConversationRow>>(`/admin/support/conversations?filter=${p.filter}&page=${p.page}&pageSize=${p.pageSize}${p.q ? `&q=${encodeURIComponent(p.q)}` : ''}`),
  messages: (id: string) => apiRequest<SupportMessage[]>(`/admin/support/conversations/${id}/messages`),
  reply: (id: string, body: string) => apiCommand<SupportMessage>(`/admin/support/conversations/${id}/messages`, { method: 'POST', body: { body } }),
  update: (id: string, body: { close?: boolean; assignToMe?: boolean }) => apiCommand(`/admin/support/conversations/${id}`, { method: 'POST', body }),
}
