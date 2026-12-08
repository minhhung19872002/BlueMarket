// UC17–UC19 phía cửa hàng: bài tin tức, bài viết hàng hoá, bài chân trang của trang shop
import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './seller'

export type PostKind = 'News' | 'ProductArticle' | 'Footer'
export type PostStatus = 'Draft' | 'Published' | 'Scheduled'

export const POST_KIND_LABELS: Record<PostKind, string> = { News: 'Tin tức', ProductArticle: 'Bài viết hàng hoá', Footer: 'Chân trang' }
export const POST_STATUS_LABELS: Record<PostStatus, string> = { Draft: 'Nháp', Published: 'Xuất bản', Scheduled: 'Hẹn giờ' }

export interface PostRow {
  id: string
  kind: PostKind
  slug: string
  title: string
  status: PostStatus
  publishAt: string | null
  sortOrder: number
  viewCount: number
  commentCount: number
  createdAt: string
}

export interface PostInput {
  kind: PostKind
  title: string
  slug: string | null
  coverUrl: string | null
  summary: string | null
  contentHtml: string
  authorName: string | null
  category: string | null
  tags: string[]
  productIds: string[]
  status: PostStatus
  publishAt: string | null
  isFeatured: boolean
  isBanner: boolean
  sortOrder: number
  metaTitle: string | null
  metaDescription: string | null
  commentsEnabled: boolean
}

const q = (p: Record<string, string | number | undefined>) =>
  Object.entries(p).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join('&')

export const postsApi = {
  list: (shopId: string, p: { kind?: PostKind; status?: PostStatus; q?: string; page: number; pageSize: number }) =>
    apiRequest<PagedResult<PostRow>>(`/seller/shops/${shopId}/posts?${q(p)}`),
  get: (shopId: string, id: string) =>
    apiRequest<{ id: string; input: PostInput; viewCount: number; commentCount: number }>(`/seller/shops/${shopId}/posts/${id}`),
  save: (shopId: string, id: string | null, body: PostInput) =>
    apiCommand<string>(id ? `/seller/shops/${shopId}/posts/${id}` : `/seller/shops/${shopId}/posts`, { method: id ? 'PUT' : 'POST', body }),
  remove: (shopId: string, id: string) => apiCommand(`/seller/shops/${shopId}/posts/${id}`, { method: 'DELETE' }),
}
