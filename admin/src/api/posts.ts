import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './admin'

// UC17–UC19 (platform side): tin tức, bài viết hàng hoá, bài viết chân trang; UC36 comment moderation

export type PostKind = 'News' | 'ProductArticle' | 'Footer'
export type PostStatus = 'Draft' | 'Published' | 'Scheduled'

export interface PostRow {
  id: string
  kind: PostKind
  slug: string
  title: string
  status: PostStatus
  publishAt: string | null
  isFeatured: boolean
  isBanner: boolean
  sortOrder: number
  viewCount: number
  commentCount: number
  shopId: string | null
  shopName: string | null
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

export interface CommentRow {
  id: string
  postId: string
  postTitle: string
  userName: string
  body: string
  flagged: boolean
  isHidden: boolean
  createdAt: string
}

const q = (p: Record<string, string | number | boolean | undefined>) =>
  Object.entries(p).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`).join('&')

export const postsApi = {
  list: (p: { kind?: PostKind; status?: PostStatus; q?: string; shopPosts?: boolean; page: number; pageSize: number }) =>
    apiRequest<PagedResult<PostRow>>(`/admin/posts?${q(p)}`),
  get: (id: string) => apiRequest<{ id: string; input: PostInput; viewCount: number; commentCount: number }>(`/admin/posts/${id}`),
  save: (id: string | null, body: PostInput) =>
    apiCommand<string>(id ? `/admin/posts/${id}` : '/admin/posts', { method: id ? 'PUT' : 'POST', body }),
  remove: (id: string) => apiCommand(`/admin/posts/${id}`, { method: 'DELETE' }),
  comments: (p: { postId?: string; flaggedOnly?: boolean; page: number; pageSize: number }) =>
    apiRequest<PagedResult<CommentRow>>(`/admin/posts/comments?${q(p)}`),
  moderate: (id: string, body: { hidden?: boolean; delete?: boolean }) => apiCommand(`/admin/posts/comments/${id}`, { method: 'POST', body }),
}
