import { api, command } from '@/lib/api';
import { t } from '@/i18n';
import type {
  PagedResult, ProductCard, ProductSort, SearchParams as WebSearchParams, SearchResult, ShippingEstimate, ShopHomeBlock, ShopPage, Suggestion,
} from '@web/types';

/** The web's search params + the app's flash-sale filter (only products on a running flash sale) */
export type SearchParams = WebSearchParams & { hasFlashSale?: boolean };

// Discovery screens (SPEC_MOBILE 4.3–4.5, M91): home blocks, flash sale, search, product extras, shop page, reviews, wishlist.
// Shapes mirror web/src/api (marketing.ts, aftercare.ts, posts.ts, commerce.ts, chat.ts, storefront.ts).

const enc = encodeURIComponent;

// ---------- home ----------

export interface PublicBanner {
  id: string;
  title: string;
  imageUrl: string;
  link: string;
  hasTextInImage?: boolean;
}

export interface HomeBanners {
  main: PublicBanner[];
  side: PublicBanner[];
  shortcuts: PublicBanner[];
  popup: PublicBanner | null;
  popupFrequencyHours: number;
  pinnedKeywords: string[];
}

export type PostKind = 'News' | 'Product' | 'Footer';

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

// ---------- flash sale ----------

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

export interface FlashBoardSlot {
  id: string;
  startAt: string;
  endAt: string;
  running: boolean;
}

export interface FlashBoard {
  serverTime: string;
  slot: FlashBoardSlot | null;
  upcoming: FlashBoardSlot[];
  items: FlashBoardItem[];
}

// ---------- vouchers ----------

export type VoucherType = 'Amount' | 'Percent' | 'FreeShipping' | 'CoinCashback';

export interface VoucherInfo {
  id: string;
  owner: 'Platform' | 'Shop';
  shopId: string | null;
  shopName: string | null;
  code: string;
  name: string;
  type: VoucherType;
  discountValue: number;
  discountPercentBp: number;
  maxDiscount: number | null;
  minOrder: number;
  startAt: string;
  endAt: string;
  totalQuota: number | null;
  usedCount: number;
  perUserLimit: number;
  state: string;
  productIds?: string[];
}

export interface PublicVoucher {
  voucher: VoucherInfo;
  claimed: boolean;
  usedByMe: number;
  problem: string | null;
  shopSlug?: string | null;
}

// ---------- product extras ----------

export interface OfferItem {
  productId: string;
  skuId: string | null;
  name: string;
  variant: string | null;
  imageUrl: string | null;
  price: number;
  basePrice: number;
}

export interface ProductDeals {
  serverTime: string;
  skus: { skuId: string; price: number; basePrice: number; label: string | null; endsAt: string | null }[];
  flash: { itemId: string; startAt: string; endAt: string; quota: number; sold: number; perUserLimit: number; platform: boolean } | null;
  offers: { promotionId: string; type: 'Combo' | 'AddOn' | 'Gift'; name: string; text: string; items: OfferItem[] | null }[];
}

export interface Review {
  id: string;
  reviewerName: string;
  rating: number;
  content: string;
  tags: string[];
  variant: string | null;
  media: { type: 'Image' | 'Video'; url: string }[];
  createdAt: string;
  edited: boolean;
  sellerReply: string | null;
  repliedAt: string | null;
  helpfulCount: number;
  helpfulByMe: boolean;
}

export interface ProductReviews {
  summary: {
    average: number; total: number; byStar: Record<string, number>; withMedia: number; withComment: number;
    variants: { variant: string; count: number }[] | null;
  };
  reviews: PagedResult<Review>;
}

export interface ShopReviews {
  summary: ProductReviews['summary'];
  reviews: PagedResult<{ review: Review; productId: string; productName: string }>;
}

export interface ReviewFilter {
  rating?: number;
  withMedia?: boolean;
}

// ---------- shop ----------

export interface ShopChatStats {
  responseRatePercent: number;
  responseTime: string;
  lastActiveAt: string | null;
  conversations: number;
}

export interface ShopOffer {
  id: string;
  type: string;
  name: string;
  text: string;
  endAt: string;
  productCount: number;
}

export interface Brand {
  id: string;
  name: string;
  slug: string;
  logoUrl: string | null;
  isVerified: boolean;
}

/** Query string for /search/products — arrays repeat the key (provinces=01&provinces=79), like the web's searchQueryString. */
export function searchQueryString(p: SearchParams): string {
  const parts: string[] = [];
  const set = (key: string, value: string | number | boolean | undefined | null) => {
    if (value !== undefined && value !== null && value !== '' && value !== false) parts.push(`${key}=${enc(String(value))}`);
  };
  set('q', p.q?.trim());
  set('categoryId', p.categoryId);
  set('shopId', p.shopId);
  p.provinces?.forEach((v) => set('provinces', v));
  p.brands?.forEach((v) => set('brands', v));
  set('minPrice', p.minPrice);
  set('maxPrice', p.maxPrice);
  set('minRating', p.minRating);
  set('voucher', p.voucher);
  set('vietnam', p.vietnam);
  set('hasFlashSale', p.hasFlashSale);
  set('sort', p.sort && p.sort !== 'Relevance' ? p.sort : undefined);
  set('page', p.page && p.page > 1 ? p.page : undefined);
  set('pageSize', p.pageSize);
  return parts.join('&');
}

const PAGE = 20;

export const discovery = {
  // home
  banners: () => api<HomeBanners>('/home/banners', { auth: false }),
  featuredPosts: () => api<PagedResult<PostCard>>('/posts?featured=true&page=1&pageSize=6', { auth: false }),
  /** UC38: bài viết banner (same list as the web's /tin-tuc slider) */
  bannerPosts: () => api<PagedResult<PostCard>>('/posts?banner=true&page=1&pageSize=6', { auth: false }),
  platformVouchers: () => api<PublicVoucher[]>('/vouchers'),
  shopVouchers: (shopId: string) => api<PublicVoucher[]>(`/vouchers?shopId=${shopId}`),
  /** M30: vouchers that can apply to this product — the platform's and its shop's, scope (category / product) checked by the server */
  productVouchers: (productId: string) => api<PublicVoucher[]>(`/vouchers?productId=${productId}`),
  claimVoucher: (voucherId: string) => command(`/account/vouchers/${voucherId}/claim`, { method: 'POST' }),

  // flash sale (UC59): no slot = the running one (or the next)
  flashSale: (slotId?: string) => api<FlashBoard>(`/flash-sale${slotId ? `?slotId=${slotId}` : ''}`, { auth: false }),

  // search (UC28, UC29)
  search: (p: SearchParams) => api<SearchResult>(`/search/products?${searchQueryString({ pageSize: PAGE, ...p })}`),
  suggest: (q: string) => api<Suggestion>(`/search/suggest?q=${enc(q)}`, { auth: false }),
  brands: () => api<Brand[]>('/brands', { auth: false }),
  history: () => api<string[]>('/account/search-history?take=10'),
  recordHistory: (keyword: string) => command('/account/search-history', { body: { keywords: [keyword] } }),
  clearHistory: (keyword?: string) => command(`/account/search-history${keyword ? `?keyword=${enc(keyword)}` : ''}`, { method: 'DELETE' }),

  // product page extras (UC31–UC33)
  deals: (id: string) => api<ProductDeals>(`/products/${id}/deals`, { auth: false }),
  shipping: (id: string) => api<ShippingEstimate>(`/products/${id}/shipping`),
  shopProducts: (id: string) => api<ProductCard[]>(`/products/${id}/shop-products`, { auth: false }),
  recordView: (id: string) => api<null>(`/products/${id}/views?source=Direct`, { method: 'POST' }),
  reviews: (productId: string, f: ReviewFilter, page: number, pageSize = 10) => {
    const qs = [`page=${page}`, `pageSize=${pageSize}`];
    if (f.rating) qs.push(`rating=${f.rating}`);
    if (f.withMedia) qs.push('withMedia=true');
    return api<ProductReviews>(`/products/${productId}/reviews?${qs.join('&')}`, { auth: false });
  },

  // wishlist (UC50)
  wishlist: (page: number) => api<PagedResult<ProductCard>>(`/account/wishlist?page=${page}&pageSize=${PAGE}`),
  wishlistIds: () => api<string[]>('/account/wishlist/ids'),
  like: (productId: string, on: boolean) => command<number>(`/account/wishlist/${productId}`, { method: on ? 'POST' : 'DELETE' }),

  // shop page (UC34) — the API looks a shop up by slug only
  shop: (slug: string) => api<ShopPage>(`/shops/${enc(slug)}`),
  shopHome: (shopId: string) => api<ShopHomeBlock[]>(`/shops/${shopId}/home`),
  shopOffers: (shopId: string) => api<ShopOffer[]>(`/shops/${shopId}/offers`, { auth: false }),
  shopChatStats: (shopId: string) => api<ShopChatStats>(`/shops/${shopId}/chat-stats`, { auth: false }),
  shopCategoryProducts: (shopId: string, categoryId: string, page: number, sort: ProductSort = 'Relevance') =>
    api<PagedResult<ProductCard>>(`/shops/${shopId}/categories/${categoryId}/products?page=${page}&pageSize=${PAGE}&sort=${sort}`),
  /** UC34: reviews of all the shop's products (the shop's own summary, star filter) */
  shopReviews: (shopId: string, f: ReviewFilter, page: number, pageSize = 10) => {
    const qs = [`page=${page}`, `pageSize=${pageSize}`];
    if (f.rating) qs.push(`rating=${f.rating}`);
    if (f.withMedia) qs.push('withMedia=true');
    return api<ShopReviews>(`/shops/${shopId}/reviews?${qs.join('&')}`, { auth: false });
  },
  follow: (shopId: string, on: boolean) => command<number>(`/shops/${shopId}/follow`, { method: on ? 'POST' : 'DELETE' }),
};

/** Next page number for useInfiniteQuery over a PagedResult */
export const nextPage = <T,>(last: PagedResult<T>) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined);

/** "Giảm 20.000₫" / "Giảm 10%" / "Miễn phí vận chuyển" */
export function voucherValue(v: VoucherInfo, price: (n: number) => string): string {
  const percent = v.discountPercentBp / 100;
  if (v.type === 'FreeShipping') return t('discovery.voucher.freeShipping');
  if (v.type === 'Percent') {
    return v.maxDiscount ? t('discovery.voucher.percentMax', { percent, max: price(v.maxDiscount) }) : t('discovery.voucher.percent', { percent });
  }
  if (v.type === 'CoinCashback') return t('discovery.voucher.coinCashback', { percent });
  return t('discovery.voucher.amount', { amount: price(v.discountValue) });
}
