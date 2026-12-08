import { apiCommand, apiRequest } from './http';
import type { PagedResult, ProductCard } from '../types';

// Bản tin on the market: UC36 tin tức, UC37 bài viết nổi bật, UC38 bài viết banner, UC19 chân trang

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

const qs = (p: Record<string, string | number | boolean | undefined>) =>
  Object.entries(p).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join('&');

export const postsApi = {
  list: (p: { kind?: PostKind; featured?: boolean; banner?: boolean; q?: string; shopId?: string; page?: number; pageSize?: number }) =>
    apiRequest<PagedResult<PostCard>>(`/posts?${qs(p)}`, { auth: false }),
  footer: () => apiRequest<{ slug: string; title: string }[]>('/posts/footer', { auth: false }),
  detail: (slug: string) => apiRequest<PostDetail>(`/posts/${encodeURIComponent(slug)}`, { auth: false }),
  view: (id: string) => apiRequest<null>(`/posts/${id}/views`, { method: 'POST', auth: false }),
  comments: (id: string, page: number) => apiRequest<PagedResult<PostComment>>(`/posts/${id}/comments?page=${page}&pageSize=20`, { auth: false }),
  comment: (id: string, body: string) => apiCommand<PostComment>(`/posts/${id}/comments`, { method: 'POST', body: { body } }),
};
