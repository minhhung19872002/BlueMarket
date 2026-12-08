import { apiCommand, apiRequest } from './http'

// UC30: sản phẩm nổi bật on the market's home page

export interface FeaturedRow {
  id: string
  productId: string
  productName: string
  shopName: string | null
  imageUrl: string | null
  minPrice: number
  productStatus: string
  sortOrder: number
  startAt: string | null
  endAt: string | null
  showing: boolean
}

export const featuredApi = {
  list: () => apiRequest<FeaturedRow[]>('/admin/featured-products'),
  add: (body: { productIds: string[]; startAt?: string | null; endAt?: string | null }) =>
    apiCommand<number>('/admin/featured-products', { method: 'POST', body }),
  update: (id: string, body: { sortOrder: number; startAt: string | null; endAt: string | null }) =>
    apiCommand(`/admin/featured-products/${id}`, { method: 'PUT', body }),
  remove: (id: string) => apiCommand(`/admin/featured-products/${id}`, { method: 'DELETE' }),
}
