import { ImageManipulator, SaveFormat } from 'expo-image-manipulator';
import { api, command } from '@/lib/api';
import type { Cart, CheckoutRequest, OrderTab, PagedResult, PaymentMethod } from '@/lib/types';
import { t } from '@/i18n';

// Cart, checkout, orders, returns, reviews, vouchers and UC53 shapes the screens of M40–M74 need beyond lib/types.
// They mirror web/src/api/commerce.ts, aftercare.ts, gift.ts (backend DTOs serialise enums as strings).

const enc = encodeURIComponent;

/** One key per order-creating action: a retry with the same key never places twice. */
export const newIdempotencyKey = () => `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`;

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
  productIds?: string[];
}

export interface FullWalletVoucher {
  voucher: VoucherInfo;
  claimed: boolean;
  usedByMe: number;
  problem: string | null;
  shopSlug?: string | null;
  // UC62: the CRM tiers the voucher is kept for (empty = everyone)
  tierNames?: string[] | null;
}

/** UC62: the buyer's CRM tier, its benefits and the vouchers kept for it (null = not ranked yet) */
export interface MyCustomerTier {
  id: string;
  name: string;
  color: string;
  iconUrl: string | null;
  benefits: string | null;
  vouchers: FullWalletVoucher[];
}

export type WalletTab = 'Valid' | 'ExpiringSoon' | 'Used' | 'Expired';

/** "Giảm 20.000₫" / "Giảm 10% tối đa 50.000₫" / "Miễn phí vận chuyển" */
export function voucherValue(v: Pick<VoucherInfo, 'type' | 'discountValue' | 'discountPercentBp' | 'maxDiscount'>, price: (n: number) => string): string {
  if (v.type === 'FreeShipping') return v.discountValue > 0 ? t('orders.voucherValue.freeShipUpTo', { amount: price(v.discountValue) }) : t('orders.voucherValue.freeShip');
  if (v.type === 'Percent') {
    const pct = v.discountPercentBp / 100;
    return v.maxDiscount ? t('orders.voucherValue.percentMax', { pct, max: price(v.maxDiscount) }) : t('orders.voucherValue.percent', { pct });
  }
  if (v.type === 'CoinCashback') return t('orders.voucherValue.coinCashback', { pct: v.discountPercentBp / 100 });
  return t('orders.voucherValue.amount', { amount: price(v.discountValue) });
}

export const vouchersApi = {
  // UC35 trung tâm voucher: every running public voucher (platform + shops), searchable without accents
  hub: (q: string) => api<FullWalletVoucher[]>(`/vouchers?all=true${q ? `&q=${enc(q)}` : ''}`),
  claim: (voucherId: string) => command(`/account/vouchers/${voucherId}/claim`, { body: {} }),
  mine: (tab: WalletTab) => api<FullWalletVoucher[]>(`/account/vouchers?tab=${tab}`),
  customerTier: () => api<MyCustomerTier | null>('/account/customer-tier'),
};

// ---------- e-gift vouchers Công đoàn (spec 7.1) ----------

export interface GiftVoucherFull {
  id: string;
  code: string;
  batchName: string;
  description: string | null;
  faceValue: number;
  balance: number;
  validFrom: string;
  expiresAt: string;
  status: 'Active' | 'Used' | 'Revoked';
  multiUse: boolean;
  usable: boolean;
  shopCount: number;
  shopNames: string[];
}

export interface GiftTransaction {
  id: string;
  kind: 'Spend' | 'Refund';
  amount: number;
  orderCode: string | null;
  shopName: string | null;
  note: string;
  placedByOfficer: boolean;
  createdAt: string;
}

export const giftApi = {
  mine: () => api<{ usableBalance: number; usableCount: number; items: GiftVoucherFull[] }>('/account/gift-vouchers'),
  history: (id: string) => api<GiftTransaction[]>(`/account/gift-vouchers/${id}/history`),
  /** M62: one voucher of the caller with its usage history (404 for someone else's) */
  one: (id: string) => api<{ voucher: GiftVoucherFull; transactions: GiftTransaction[] }>(`/account/gift-vouchers/${id}`),
};

// ---------- cart ----------

export const cartApi = {
  /** Tick / untick every line, or every line of one shop */
  select: (selected: boolean, shopId: string | null = null) => api<Cart>('/cart/selection', { method: 'PUT', body: { shopId, selected } }),
  /** Switch a line to another variant of the same product */
  changeSku: (skuId: string, newSkuId: string) => api<Cart>(`/cart/items/${skuId}`, { method: 'PUT', body: { skuId: newSkuId } }),
  remove: (skuIds: string[]) => command<Cart>('/cart/items/remove', { body: { skuIds } }),
};

// ---------- checkout (full quote) ----------

export interface VoucherOption {
  id: string;
  code: string;
  name: string;
  type: VoucherType;
  discountValue: number;
  discountPercentBp: number;
  maxDiscount: number | null;
  minOrder: number;
  endAt: string;
  discount: number;
  usable: boolean;
  problem: string | null;
  selected: boolean;
}

export interface GiftOption {
  id: string;
  code: string;
  batchName: string;
  balance: number;
  expiresAt: string;
  selected: boolean;
  applies: boolean;
  reason: string | null;
}

export interface QuoteShop {
  shopId: string;
  shopName: string;
  lines: { skuId: string; productId: string; name: string; imageUrl: string | null; variant: string | null; unitPrice: number; quantity: number; lineTotal: number }[];
  shippingOptions: { code: string; name: string; fee: number; days: number; expectedDate: string }[];
  carrierCode: string | null;
  subtotal: number;
  shopDiscount: number;
  shippingFee: number;
  shippingDiscount: number;
  total: number;
  shopVoucher: VoucherOption | null;
  shopVoucherOptions: VoucherOption[];
  note: string | null;
  expectedShipDate?: string | null;
}

export interface FullQuote {
  address: { id: string; receiverName: string; phone: string; fullAddress: string } | null;
  shops: QuoteShop[];
  platformVouchers: VoucherOption[];
  freeshipVouchers: VoucherOption[];
  paymentMethods: { code: PaymentMethod; name: string; available: boolean; reason: string | null }[];
  paymentMethod: PaymentMethod;
  subtotal: number;
  shopDiscount: number;
  shippingFee: number;
  shippingDiscount: number;
  platformDiscount: number;
  coinUsed: number;
  grandTotal: number;
  problems: string[];
  canPlace: boolean;
  gift: { ownerId: string; ownerName: string; maskedPhone: string | null; vouchers: GiftOption[]; usable: number; covered: number; missing: number } | null;
  proxyFor: { userId: string; fullName: string; maskedPhone: string | null; memberCode: string | null; unionName: string | null } | null;
}

export interface PlacedResult {
  checkoutId: string;
  status: 'AwaitingPayment' | 'Placed' | 'Expired';
  paymentMethod: PaymentMethod;
  grandTotal: number;
  orders: { id: string; code: string; shopId: string; shopName: string; status: OrderStatus; grandTotal: number }[];
}

/** Q45: a receiver typed at checkout instead of an address-book id (wins over addressId) */
export type FullCheckoutRequest = CheckoutRequest & {
  receiver?: { receiverName: string; phone: string; provinceCode: string; wardCode: string; street: string } | null;
};

export const checkoutApi = {
  quote: (r: FullCheckoutRequest) => api<FullQuote>('/checkout/quote', { body: r }),
  place: (key: string, r: FullCheckoutRequest, expectedGrandTotal: number, giftTicket: string | null) =>
    api<PlacedResult>('/checkout', { body: { checkout: r, expectedGrandTotal, walletPin: null, giftTicket }, headers: { 'Idempotency-Key': key } }),
};

// ---------- orders ----------

export type OrderStatus =
  | 'PendingPayment' | 'PendingConfirmation' | 'ReadyToShip' | 'Shipping' | 'Delivered' | 'Completed' | 'Cancelled' | 'DeliveryFailed'
  | 'Returning' | 'Returned';

/** Same labels as the server (OrderStateMachine.Label), for DTOs that carry only the status; translated at call time */
export const orderStatusLabel = (status: OrderStatus | string): string => t(`orders.status.${status}`, { defaultValue: status });

export interface FullOrderItem {
  id: string;
  skuId: string;
  productId: string;
  name: string;
  variant: string | null;
  imageUrl: string | null;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
}

export interface FullOrderSummary {
  id: string;
  code: string;
  shopId: string;
  shopName: string;
  shopSlug: string;
  status: OrderStatus;
  statusLabel: string;
  paymentMethod: PaymentMethod;
  grandTotal: number;
  itemCount: number;
  firstItem: FullOrderItem | null;
  createdAt: string;
  /** UC53: set on a proxy order; placedForMe = the member it was placed for is looking (read-only for them, Q44) */
  proxy?: OrderProxy | null;
}

export interface OrderProxy { placedByName: string; forName: string; placedForMe: boolean }

/** "Placed for …" for the officer, "Placed by …" for the member */
export const proxyLabel = (p: OrderProxy | null | undefined) =>
  !p ? '' : p.placedForMe ? t('orders.proxy.placedBy', { name: p.placedByName }) : t('orders.proxy.placedFor', { name: p.forName });

export interface ShipmentInfo {
  trackingNo: string;
  carrierName: string | null;
  statusLabel: string;
  expectedDeliveryAt: string;
  events: { label: string; location: string | null; description: string; occurredAt: string }[];
}

export interface FullOrderDetail extends FullOrderSummary {
  carrierName: string | null;
  address: { receiverName: string; phone: string; fullAddress: string };
  buyerNote: string | null;
  items: FullOrderItem[];
  subtotal: number;
  shopDiscount: number;
  platformDiscount: number;
  shippingFee: number;
  shippingDiscount: number;
  coinUsed: number;
  paymentStatus: 'Unpaid' | 'Paid' | 'Refunded';
  cancelReason: string | null;
  history: { toLabel: string; reason: string | null; occurredAt: string }[];
  shipment: ShipmentInfo | null;
  cancelRequest: { reason: string; status: 'Pending' | 'Approved' | 'Rejected' | 'AutoApproved'; dueAt: string; rejectReason: string | null } | null;
  actions: { pay: boolean; cancel: boolean; requestCancel: boolean; confirmReceived: boolean; buyAgain: boolean; review: boolean; return: boolean };
  autoCompleteAt: string | null;
  cancelsWith: string[] | null;
  /** What the e-gift vouchers Công đoàn actually paid, and what went back to them */
  giftVoucherPaid?: number;
  giftVoucherRefunded?: number;
}

/** GET /orders/counts (tab badges); `processing` = pendingConfirm + awaitingPickup, kept for older builds */
export interface OrderCounts {
  all: number; awaitingPayment: number; processing: number; shipping: number; completed: number; cancelled: number; returns: number;
  pendingConfirm: number; awaitingPickup: number;
}

/** Fallback when GET /orders/cancel-reasons cannot be reached (same list as the server; sent back verbatim as data, so not translated) */
export const CANCEL_REASONS = [
  'Muốn thay đổi địa chỉ giao hàng',
  'Muốn thay đổi sản phẩm (kích cỡ, màu sắc, số lượng…)',
  'Tìm thấy giá rẻ hơn ở chỗ khác',
  'Đổi ý, không muốn mua nữa',
  'Thủ tục thanh toán rắc rối',
  'Lý do khác',
];

/** Payment method label, translated at call time */
export const paymentLabel = (m: PaymentMethod | string): string => t(`orders.payment.${m}`, { defaultValue: m });

export const ordersApi = {
  list: (tab: OrderTab, page: number, pageSize = 10) => api<PagedResult<FullOrderSummary>>(`/orders?tab=${tab}&page=${page}&pageSize=${pageSize}`),
  get: (code: string) => api<FullOrderDetail>(`/orders/${enc(code)}`),
  counts: () => api<OrderCounts>('/orders/counts'),
  cancelReasons: () => api<string[]>('/orders/cancel-reasons'),
  cancel: (code: string, reason: string) => command(`/orders/${enc(code)}/cancel`, { body: { reason } }),
  requestCancel: (code: string, reason: string) => command(`/orders/${enc(code)}/cancel-request`, { body: { reason } }),
  received: (code: string) => command(`/orders/${enc(code)}/received`, { body: {} }),
  buyAgain: (code: string) => command<{ added: number; skipped: string[] }>(`/orders/${enc(code)}/buy-again`, { body: {} }),
};

// ---------- returns (UC47, UC49) ----------

export type ReturnType = 'RefundOnly' | 'ReturnAndRefund';
export type ReturnReason = 'MissingItem' | 'WrongItem' | 'Damaged' | 'NotAsDescribed' | 'Counterfeit' | 'Other';

export const RETURN_REASONS: ReturnReason[] = ['MissingItem', 'WrongItem', 'Damaged', 'NotAsDescribed', 'Counterfeit', 'Other'];
export const returnReasonLabel = (r: ReturnReason | string): string => t(`orders.returnReason.${r}`, { defaultValue: r });

export interface Returnable {
  canReturn: boolean;
  reason: string | null;
  deadline: string | null;
  lines: { orderItemId: string; name: string; variant: string | null; imageUrl: string | null; quantity: number; returnable: number; unitRefundEstimate: number }[];
}

export interface ReturnInfo {
  id: string;
  code: string;
  orderCode: string;
  shopId: string;
  shopName: string;
  type: ReturnType;
  reason: ReturnReason;
  description: string;
  status: string;
  statusLabel: string;
  requestedAmount: number;
  offeredAmount: number | null;
  refundAmount: number | null;
  shopNote: string | null;
  respondBy: string | null;
  createdAt: string;
  items: { orderItemId: string; name: string; variant: string | null; imageUrl: string | null; quantity: number; refundAmount: number }[];
  evidence: { party: 'Buyer' | 'Shop' | 'Admin'; type: 'Image' | 'Video'; url: string; note: string | null }[];
  history: { label: string; by: string; note: string | null; occurredAt: string }[];
  returnTrackingNo: string | null;
  refundDestination: string;
}

export const returnsApi = {
  returnable: (code: string) => api<Returnable>(`/orders/${enc(code)}/returnable`),
  create: (code: string, body: { type: ReturnType; reason: ReturnReason; description: string; lines: { orderItemId: string; quantity: number }[]; evidenceAssetIds: string[] }) =>
    command<ReturnInfo>(`/orders/${enc(code)}/returns`, { body }),
  mine: (page: number) => api<PagedResult<ReturnInfo>>(`/returns?page=${page}&pageSize=20`),
  get: (code: string) => api<ReturnInfo>(`/returns/${enc(code)}`),
  act: (code: string, operation: 'cancel' | 'accept-offer' | 'dispute', reason: string | null = null) =>
    command<ReturnInfo>(`/returns/${enc(code)}/${operation}`, { body: { reason } }),
};

// ---------- reviews (UC47) ----------

/** Quick review tags: `tag` is stored on the review as data (Vietnamese, as the server expects), `label` is the translation key */
export const REVIEW_CHIPS = [
  { tag: 'Chất lượng tốt', label: 'orders.review.chips.quality' },
  { tag: 'Giao nhanh', label: 'orders.review.chips.fastDelivery' },
  { tag: 'Đóng gói đẹp', label: 'orders.review.chips.packaging' },
  { tag: 'Đúng mô tả', label: 'orders.review.chips.asDescribed' },
];

export interface ReviewableItem {
  orderItemId: string;
  name: string;
  variant: string | null;
  imageUrl: string | null;
  quantity: number;
  review: { id: string; rating: number; content: string; tags: string[]; media: { type: 'Image' | 'Video'; url: string }[]; createdAt: string } | null;
  canReview: boolean;
  canEdit: boolean;
  deadline: string | null;
}

export const reviewsApi = {
  reviewable: (code: string) => api<ReviewableItem[]>(`/orders/${enc(code)}/reviews`),
  write: (code: string, orderItemId: string, input: { rating: number; content: string; tags: string[]; anonymous: boolean; mediaAssetIds: string[] }) =>
    command<string>(`/orders/${enc(code)}/items/${orderItemId}/review`, { body: input }),
};

// ---------- UC53 ----------

export interface ProxyOrder {
  id: string;
  code: string;
  memberName: string;
  memberPhoneMasked: string | null;
  shopName: string;
  grandTotal: number;
  status: OrderStatus;
  paymentMethod: PaymentMethod;
  createdAt: string;
}

export const unionOrdersApi = {
  // keyword: member name or order code; statuses: any of them (filtered on the server)
  list: (keyword: string, page: number, pageSize = 20, statuses: OrderStatus[] | null = null) =>
    api<PagedResult<ProxyOrder>>(`/union/orders?page=${page}&pageSize=${pageSize}${keyword ? `&keyword=${enc(keyword)}` : ''}${
      (statuses ?? []).map((s) => `&status=${s}`).join('')}`),
};

// ---------- media (review photos, return evidence) ----------

export type MediaPurpose = 'review' | 'evidence';
export interface MediaAsset { id: string; kind: string; url: string | null; thumbnailUrl: string | null }
export interface PickedMedia { uri: string; type: 'image' | 'video'; mimeType: string; width?: number }

/** Photos are shrunk to 1280 px JPEG before leaving the phone (3G); videos go as they are (server limit 30 s). */
export async function uploadMedia(purpose: MediaPurpose, m: PickedMedia): Promise<MediaAsset> {
  let uri = m.uri;
  let type = m.mimeType;
  if (m.type === 'image') {
    const ctx = ImageManipulator.manipulate(m.uri);
    const image = await (m.width && m.width <= 1280 ? ctx : ctx.resize({ width: 1280 })).renderAsync();
    uri = (await image.saveAsync({ compress: 0.7, format: SaveFormat.JPEG })).uri;
    type = 'image/jpeg';
  }
  const form = new FormData();
  // React Native's FormData takes { uri, name, type } for a file on the phone
  form.append('file', { uri, name: type === 'image/jpeg' ? 'anh.jpg' : 'video.mp4', type } as unknown as Blob);
  return api<MediaAsset>(`/media/${purpose}`, { form });
}
