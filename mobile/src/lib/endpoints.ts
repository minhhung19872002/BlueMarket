import { api, command } from './api';
import { withCaptcha } from './captcha';
import type {
  Address, AppNotification, AuthResult, Cart, CategoryNode, CategoryPage, CheckoutQuote, CheckoutRequest, CheckoutResult, MyGiftVouchers, OrderDetail,
  OrderSummary, OrderTab, PagedResult, ProductCard, ProductPage, SearchResult, TopCategoryProduct, UnionMember, UnionMemberAddress, UnionOfficerInfo,
  WalletVoucher,
} from './types';

const enc = encodeURIComponent;

// The buyer's endpoints, same as web/src/api (UC28–UC56)
export const catalog = {
  categories: () => api<CategoryNode[]>('/categories', { auth: false }),
  category: (slug: string) => api<CategoryPage>(`/categories/by-slug/${enc(slug)}`, { auth: false }),
  search: (p: { q?: string; categoryId?: string; sort?: string; page?: number }) => {
    const qs = Object.entries({ ...p, pageSize: 20 }).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => `${k}=${enc(String(v))}`).join('&');
    return api<SearchResult>(`/search/products?${qs}`, { auth: false });
  },
  hotKeywords: () => api<string[]>('/search/hot-keywords', { auth: false }),
  featured: () => api<ProductCard[]>('/home/featured?take=12', { auth: false }),
  topCategories: () => api<TopCategoryProduct[]>('/home/top-categories', { auth: false }),
  recommendations: (page: number) => api<PagedResult<ProductCard>>(`/home/recommendations?page=${page}&pageSize=20`),
  product: (id: string) => api<ProductPage>(`/products/${id}`),
  related: (id: string) => api<ProductCard[]>(`/products/${id}/related`, { auth: false }),
  /** UC29 tìm kiếm theo ảnh: the photo goes to the image search service through the API */
  searchByImage: (uri: string, mimeType: string) => {
    const form = new FormData();
    // React Native's FormData takes { uri, name, type } for a file on the phone
    form.append('image', { uri, name: mimeType === 'image/png' ? 'anh.png' : 'anh.jpg', type: mimeType } as unknown as Blob);
    return api<ProductCard[]>('/search/image', { form, auth: false });
  },
};

export const auth = {
  login: (identifier: string, password: string, device: string) =>
    withCaptcha((captchaToken) => api<AuthResult>('/auth/login', { body: { identifier, password, device, captchaToken }, auth: false })),
  sendOtp: (target: string, purpose: 'Login' | 'Activate' | 'Register' | 'ResetPassword') =>
    withCaptcha((captchaToken) => api<{ expiresInSeconds: number; resendAfterSeconds: number }>('/auth/otp/send', { body: { target, purpose, captchaToken }, auth: false })),
  loginOtp: (phone: string, code: string, device: string) => api<AuthResult>('/auth/login-otp', { body: { phone, code, device }, auth: false }),
  logout: (refreshToken: string | null) => command('/auth/logout', { body: { refreshToken }, auth: false }),
  registerDevice: (platform: 'android' | 'ios', token: string) => command('/notifications/devices', { body: { platform, token } }),
  unregisterDevice: (token: string) => command('/notifications/devices/remove', { body: { token } }),
};

export const cart = {
  get: () => api<Cart>('/cart'),
  add: (skuId: string, quantity: number) => command<Cart>('/cart/items', { body: { skuId, quantity } }),
  update: (skuId: string, change: { quantity?: number; selected?: boolean }) => api<Cart>(`/cart/items/${skuId}`, { method: 'PUT', body: change }),
  remove: (skuIds: string[]) => command<Cart>('/cart/items/remove', { body: { skuIds } }),
};

export const checkout = {
  quote: (r: CheckoutRequest) => api<CheckoutQuote>('/checkout/quote', { body: r }),
  place: (key: string, checkoutRequest: CheckoutRequest, expectedGrandTotal: number, giftTicket: string | null) =>
    api<CheckoutResult>('/checkout', { body: { checkout: checkoutRequest, expectedGrandTotal, walletPin: null, giftTicket }, headers: { 'Idempotency-Key': key } }),
  // forMemberId: UC53, the code goes to the member being bought for (their consent to use their vouchers)
  giftOtp: (forMemberId: string | null = null) =>
    command<{ maskedPhone: string; expiresInSeconds: number }>('/account/gift-vouchers/otp', { body: { forMemberId } }),
  giftVerify: (code: string, forMemberId: string | null = null) =>
    api<{ ticket: string }>('/account/gift-vouchers/otp/verify', { body: { forMemberId, code } }),
};

// UC53: a union officer finds a member of their organisation to buy for
export const union = {
  me: () => api<UnionOfficerInfo>('/union/me'),
  members: (keyword: string, page: number) =>
    api<PagedResult<UnionMember>>(`/union/members?page=${page}&pageSize=20${keyword ? `&keyword=${enc(keyword)}` : ''}`),
  addresses: (memberId: string) => api<UnionMemberAddress[]>(`/union/members/${memberId}/addresses`),
};

export const account = {
  addresses: () => api<Address[]>('/account/addresses'),
  giftVouchers: () => api<MyGiftVouchers>('/account/gift-vouchers'),
  vouchers: () => api<WalletVoucher[]>('/account/vouchers?tab=Valid'),
  wishlist: () => api<PagedResult<ProductCard>>('/account/wishlist?page=1&pageSize=40'),
};

export const orders = {
  list: (tab: OrderTab, page: number) => api<PagedResult<OrderSummary>>(`/orders?tab=${tab}&page=${page}&pageSize=10`),
  get: (code: string) => api<OrderDetail>(`/orders/${enc(code)}`),
  cancel: (code: string, reason: string) => command(`/orders/${enc(code)}/cancel`, { body: { reason } }),
  received: (code: string) => command(`/orders/${enc(code)}/received`, { body: {} }),
  buyAgain: (code: string) => command<{ added: number; skipped: string[] }>(`/orders/${enc(code)}/buy-again`, { body: {} }),
};

export const notifications = {
  list: (page: number) => api<PagedResult<AppNotification>>(`/notifications?page=${page}&pageSize=20`),
  unread: () => api<{ total: number }>('/notifications/unread'),
  read: (id: string) => api<number>(`/notifications/${id}/read`, { method: 'POST' }),
};
