import { apiCommand, apiRequest } from './http';

// UC55: the buyer's chat with the platform's customer service

export interface SupportMessage {
  id: string;
  fromStaff: boolean;
  senderName: string | null;
  body: string;
  createdAt: string;
}

export interface MySupportChat {
  conversationId: string | null;
  status: 'Open' | 'Closed';
  unread: number;
  messages: SupportMessage[];
}

export const supportApi = {
  mine: () => apiRequest<MySupportChat>('/support/chat'),
  send: (body: string) => apiCommand<SupportMessage>('/support/chat/messages', { method: 'POST', body: { body } }),
  read: () => apiCommand('/support/chat/read', { method: 'POST' }),
};
