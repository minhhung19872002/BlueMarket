// Catalogue types are the web's own (web/src/types.ts, shared); the commerce shapes below mirror web/src/api/*.ts,
// whose files also carry the web's HTTP runtime and cannot be imported here.
export type {
  CategoryNode, CategoryPage, PagedResult, ProductCard, ProductPage, PublicSku, PublicTier, SearchResult, ShopSummary, Suggestion, TopCategoryProduct,
} from '@web/types';

export interface AuthUser {
  id: string;
  fullName: string;
  phone: string | null;
  email: string | null;
  avatarUrl: string | null;
  mustChangePassword: boolean;
}

export interface AuthResult {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: AuthUser;
}

export interface CartLine {
  skuId: string;
  productId: string;
  name: string;
  imageUrl: string | null;
  variant: string | null;
  price: number;
  originalPrice: number;
  quantity: number;
  available: number;
  isSelected: boolean;
  canBuy: boolean;
  problem: string | null;
}

export interface CartShop {
  shopId: string;
  shopName: string;
  shopSlug: string;
  lines: CartLine[];
}

export interface Cart {
  shops: CartShop[];
  lineCount: number;
  totalQuantity: number;
  selectedQuantity: number;
  selectedSubtotal: number;
}

export type PaymentMethod = 'Cod' | 'Simulated' | 'Wallet' | 'VnPay' | 'MoMo' | 'ZaloPay' | 'GiftVoucher';

export interface CheckoutRequest {
  addressId: string | null;
  shops: { shopId: string; carrierCode?: string | null; voucherCode?: string | null; note?: string | null }[];
  platformVoucherCode: string | null;
  freeshipVoucherCode: string | null;
  useCoins: boolean;
  paymentMethod: PaymentMethod;
  giftVoucherIds?: string[] | null;
  // UC53: the member a union officer buys for
  proxyForUserId?: string | null;
}

export interface CheckoutQuote {
  address: { id: string; receiverName: string; phone: string; fullAddress: string } | null;
  shops: {
    shopId: string;
    shopName: string;
    lines: { skuId: string; name: string; variant: string | null; quantity: number; unitPrice: number; imageUrl: string | null }[];
    // UC52 "thời gian dự kiến": the chosen carrier's expected delivery date
    shippingOptions: { code: string; name: string; fee: number; days: number; expectedDate: string }[];
    carrierCode: string | null;
    shippingFee: number;
    subtotal: number;
  }[];
  paymentMethods: { code: PaymentMethod; name: string; available: boolean; reason: string | null }[];
  paymentMethod: PaymentMethod;
  subtotal: number;
  shippingFee: number;
  shopDiscount: number;
  shippingDiscount: number;
  platformDiscount: number;
  grandTotal: number;
  problems: string[];
  canPlace: boolean;
  gift: { ownerName: string; maskedPhone: string | null; usable: number; covered: number; missing: number } | null;
  proxyFor?: { userId: string; fullName: string; maskedPhone: string | null; memberCode: string | null; unionName: string | null } | null;
}

export interface CheckoutResult {
  checkoutId: string;
  status: 'AwaitingPayment' | 'Placed' | 'Expired';
  grandTotal: number;
  orders: { id: string; code: string; shopName: string; grandTotal: number }[];
}

export interface Address {
  id: string;
  receiverName: string;
  phone: string;
  provinceName: string;
  wardName: string;
  street: string;
  isDefault: boolean;
}

// 'Processing' = PendingConfirm + AwaitingPickup (older shared tab, still accepted by the API and in links)
export type OrderTab = 'All' | 'AwaitingPayment' | 'Processing' | 'PendingConfirm' | 'AwaitingPickup' | 'Shipping' | 'Completed' | 'Cancelled' | 'Returns';

export interface OrderItem {
  id: string;
  productId: string;
  name: string;
  variant: string | null;
  imageUrl: string | null;
  unitPrice: number;
  quantity: number;
}

export interface OrderSummary {
  id: string;
  code: string;
  shopName: string;
  status: string;
  statusLabel: string;
  grandTotal: number;
  itemCount: number;
  firstItem: OrderItem | null;
  createdAt: string;
}

export interface OrderDetail extends OrderSummary {
  items: OrderItem[];
  shippingFee: number;
  address: { receiverName: string; phone: string; fullAddress: string };
  history: { toLabel: string; reason: string | null; occurredAt: string }[];
  actions: { cancel: boolean; requestCancel: boolean; confirmReceived: boolean; buyAgain: boolean };
}

export interface AppNotification {
  id: string;
  category: string;
  title: string;
  body: string;
  link: string | null;
  isRead: boolean;
  createdAt: string;
}

export interface MyGiftVoucher {
  id: string;
  code: string;
  batchName: string;
  faceValue: number;
  balance: number;
  expiresAt: string;
  status: 'Active' | 'Used' | 'Revoked';
  usable: boolean;
}

export interface MyGiftVouchers {
  usableBalance: number;
  usableCount: number;
  items: MyGiftVoucher[];
}

export interface WalletVoucher {
  voucher: { id: string; code: string; name: string; shopName: string | null; minOrder: number; endAt: string };
  claimed: boolean;
  problem: string | null;
}

// UC53: mua hộ, nhận hộ (union officers)
export interface UnionOfficerInfo { isOfficer: boolean; unionName: string | null; memberCount: number }
export interface UnionMember {
  userId: string; fullName: string; maskedPhone: string | null; memberCode: string | null; unionName: string | null; giftBalance: number; giftCount: number;
}
export interface UnionMemberAddress {
  id: string; receiverName: string; maskedPhone: string | null; street: string; wardName: string | null; provinceName: string | null; isDefault: boolean;
}
