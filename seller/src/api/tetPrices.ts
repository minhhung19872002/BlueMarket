// UC09 "giá ưu đãi Chợ Tết": a price per variant, in force during the programme period the platform sets.
import { apiCommand, apiRequest } from './http'

export interface TetPriceSku {
  skuId: string
  option1: string | null
  option2: string | null
  sellerSku: string | null
  price: number
  originalPrice: number
  tetPrice: number | null
}

export interface TetPrices {
  from: string
  to: string
  skus: TetPriceSku[]
}

const url = (shopId: string, productId: string) => `/seller/shops/${shopId}/products/${productId}/tet-prices`

export const tetPriceApi = {
  get: (shopId: string, productId: string) => apiRequest<TetPrices>(url(shopId, productId)),
  // tetPrice null / 0 removes the variant's Chợ Tết price
  save: (shopId: string, productId: string, skus: { skuId: string; tetPrice: number | null }[]) =>
    apiCommand<TetPrices>(url(shopId, productId), { method: 'PUT', body: { skus } }),
}
