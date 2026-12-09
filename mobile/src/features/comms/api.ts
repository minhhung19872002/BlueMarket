import { api, command } from '@/lib/api';
import type { PagedResult, ProductCard } from '@/lib/types';

// Chat, notifications, news, landing pages and the "Tiện ích" screens (UC36–UC38, UC54–UC56, UC64, M65, M80–M87, M93–M95).
// Same endpoints and shapes as web/src/api/{chat,posts,content,support,marketing}.ts

const enc = encodeURIComponent;
const qs = (p: Record<string, string | number | boolean | undefined>) =>
  Object.entries(p).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => `${k}=${enc(String(v))}`).join('&');

// ---------- Chat with shops (M80, M81) ----------

export type MessageType = 'Text' | 'Image' | 'Product' | 'Order' | 'Voucher';

export interface ChatMessage {
  id: string;
  conversationId: string;
  senderRole: 'Buyer' | 'Shop' | 'System';
  senderId: string | null;
  senderName: string | null;
  type: MessageType;
  body: string;
  payload: Record<string, unknown> | null;
  flagged: boolean;
  createdAt: string;
  readAt: string | null;
}

export interface Conversation {
  id: string;
  shopId: string;
  shopName: string;
  shopLogoUrl: string | null;
  shopSlug: string;
  buyerId: string;
  buyerName: string;
  lastMessagePreview: string | null;
  lastMessageAt: string;
  unread: number;
  blockedByBuyer: boolean;
}

export interface SendInput {
  type: MessageType;
  text?: string;
  productId?: string;
  orderCode?: string;
  voucherId?: string;
  imageAssetId?: string;
}

export interface MediaAsset { id: string; url: string | null; thumbnailUrl: string | null }

export const MESSAGE_PAGE = 30;
export const CONVERSATIONS_KEY = ['chat', 'conversations'] as const;
export const CHAT_UNREAD_KEY = ['chat', 'unread'] as const;

export const chatApi = {
  start: (shopId: string) => api<Conversation>('/chat/conversations', { body: { shopId } }),
  list: () => api<PagedResult<Conversation>>('/chat/conversations?pageSize=50'),
  unread: () => api<number>('/chat/unread'),
  /** Newest first; `before` = createdAt of the oldest message already shown */
  messages: (id: string, before?: string) =>
    api<ChatMessage[]>(`/chat/conversations/${id}/messages?limit=${MESSAGE_PAGE}${before ? `&before=${enc(before)}` : ''}`),
  send: (id: string, input: SendInput) => api<ChatMessage>(`/chat/conversations/${id}/messages`, { body: input }),
  read: (id: string) => command(`/chat/conversations/${id}/read`, { method: 'POST' }),
  /** A photo for the chat (the server re-encodes it to WebP); then sent as { type: 'Image', imageAssetId } */
  uploadImage: (uri: string) => {
    const form = new FormData();
    // React Native's FormData takes { uri, name, type } for a file on the phone
    form.append('file', { uri, name: 'anh.jpg', type: 'image/jpeg' } as unknown as Blob);
    return api<MediaAsset>('/media/chat', { form });
  },
};

/** A string field of a message payload (product / order / image card). */
export const payloadText = (m: ChatMessage, key: string): string => {
  const v = m.payload?.[key];
  return typeof v === 'string' || typeof v === 'number' ? String(v) : '';
};

// ---------- Customer service chat (UC55) ----------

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
  mine: () => api<MySupportChat>('/support/chat'),
  send: (body: string) => api<SupportMessage>('/support/chat/messages', { body: { body } }),
  read: () => command('/support/chat/read', { method: 'POST' }),
};

// ---------- Notifications (M65) ----------

/** NotificationCategory of the backend (Engage/Notification.cs) */
export type NotificationCategory = 'Order' | 'Promotion' | 'Wallet' | 'Activity' | 'Gift';

export interface AppNotificationItem {
  id: string;
  category: NotificationCategory;
  title: string;
  body: string;
  link: string | null;
  isRead: boolean;
  createdAt: string;
}

export const notificationApi = {
  /** Several categories = any of them (one tab may group e.g. Activity + Wallet) */
  list: (page: number, categories?: NotificationCategory[]) =>
    api<PagedResult<AppNotificationItem>>(`/notifications?${qs({ page, pageSize: 20, category: categories?.join(',') })}`),
  read: (id: string) => api<number>(`/notifications/${id}/read`, { method: 'POST' }),
  readAll: () => command<number>('/notifications/read-all', { method: 'POST' }),
};

// ---------- News (UC17–UC19, UC36–UC38) ----------

export type PostKind = 'News' | 'ProductArticle' | 'Footer';

export interface PostCard {
  id: string;
  kind: PostKind;
  slug: string;
  title: string;
  coverUrl: string | null;
  summary: string | null;
  authorName: string | null;
  category: string | null;
  publishedAt: string | null;
  viewCount: number;
  commentCount: number;
  isFeatured: boolean;
  shopId: string | null;
  shopName: string | null;
}

export interface PostDetail {
  post: PostCard;
  contentHtml: string;
  tags: string[];
  products: ProductCard[];
  metaTitle: string | null;
  metaDescription: string | null;
  commentsEnabled: boolean;
}

export interface PostComment {
  id: string;
  userName: string;
  avatarUrl: string | null;
  body: string;
  createdAt: string;
}

export const postsApi = {
  list: (p: { kind?: PostKind; featured?: boolean; banner?: boolean; q?: string; tag?: string; category?: string; page?: number; pageSize?: number }) =>
    api<PagedResult<PostCard>>(`/posts?${qs(p)}`, { auth: false }),
  /** UC36: categories of the live posts, most used first */
  categories: (kind?: PostKind) => api<{ name: string; count: number }[]>(`/posts/categories${kind ? `?kind=${kind}` : ''}`, { auth: false }),
  footer: () => api<{ slug: string; title: string }[]>('/posts/footer', { auth: false }),
  detail: (slug: string) => api<PostDetail>(`/posts/${enc(slug)}`, { auth: false }),
  view: (id: string) => api<null>(`/posts/${id}/views`, { method: 'POST', auth: false }),
  comments: (id: string, page: number) => api<PagedResult<PostComment>>(`/posts/${id}/comments?page=${page}&pageSize=20`, { auth: false }),
  comment: (id: string, body: string) => command<PostComment>(`/posts/${id}/comments`, { body: { body } }),
};

// ---------- CMS pages, help center, site identity, visits (UC54–UC56) ----------

export interface CmsPage { slug: string; title: string; content: string; topic: string | null; kind: 'Page' | 'Help'; updatedAt: string }
export interface HelpItem { slug: string; title: string; topic: string | null; kind: 'Page' | 'Help' }

export interface SiteInfo {
  platformName: string;
  hotline: string;
  supportEmail: string;
  legalName: string;
  legalAddress: string;
  taxCode: string;
  businessLicense: string;
  social: { name: string; url: string }[];
  zaloOaId: string | null;
  /** UC56: office pin for the map (SITE.MAP_LATITUDE / _LONGITUDE); null = not configured */
  latitude?: number | null;
  longitude?: number | null;
}

export interface VisitStats { total: number; today: number; online: number; pageViewsToday: number }

export const contentApi = {
  page: (slug: string) => api<CmsPage>(`/cms/${enc(slug)}`, { auth: false }),
  help: (q: string) => api<HelpItem[]>(`/help${q ? `?q=${enc(q)}` : ''}`, { auth: false }),
  site: () => api<SiteInfo>('/site', { auth: false }),
  visits: () => api<VisitStats>('/site/visits', { auth: false }),
  recordVisit: (visitorId: string) => api<null>('/site/visits', { body: { visitorId }, auth: false }),
};

// ---------- Landing pages / campaigns (UC64) ----------

export interface CampaignVoucher {
  id: string;
  code: string;
  name: string;
  type: string;
  discountValue: number;
  discountPercentBp: number;
  maxDiscount: number | null;
  minOrder: number;
  endAt: string;
}

export interface FlashBoardItem {
  itemId: string;
  productId: string;
  skuId: string;
  name: string;
  imageUrl: string | null;
  flashPrice: number;
  basePrice: number;
  discountPercent: number;
  quota: number;
  sold: number;
  soldPercent: number;
  perUserLimit: number;
}

export interface FlashBoardSlot { id: string; startAt: string; endAt: string; running: boolean }

export interface FlashBoard {
  serverTime: string;
  slot: FlashBoardSlot | null;
  upcoming: FlashBoardSlot[];
  items: FlashBoardItem[];
}

export type CampaignBlockType = 'Banner' | 'Vouchers' | 'FlashSale' | 'Products' | 'Registered' | 'Text' | 'Image' | 'Cta';

export interface CampaignBlock {
  type: CampaignBlockType;
  title: string | null;
  body?: string | null;
  imageUrl: string | null;
  link: string | null;
  vouchers: CampaignVoucher[] | null;
  flashSale: FlashBoard | null;
  products: ProductCard[] | null;
  hasTextInImage?: boolean;
}

export interface CampaignPage {
  name: string;
  slug: string;
  startAt: string;
  endAt: string;
  serverTime: string;
  blocks: CampaignBlock[];
}

export const campaignApi = {
  // The server counts the view on this GET (UC64 lượt xem), like the web
  get: (slug: string) => api<CampaignPage>(`/campaigns/${enc(slug)}`, { auth: false }),
  claimVoucher: (voucherId: string) => command(`/account/vouchers/${voucherId}/claim`, { method: 'POST' }),
};
