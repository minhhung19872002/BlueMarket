// UC20–UC27: the shop's books — stock documents, cash vouchers, debts, XNT, staff revenue and order warnings.
import { apiCommand, apiRequest } from './http'
import { download } from './orders'
import type { PagedResult } from './seller'
import type { PartnerType } from './partners'

export type StockKind = 'Receipt' | 'SalesInvoice' | 'CustomerReturn' | 'SupplierReturn'
export type DocStatus = 'Pending' | 'Approved' | 'Cancelled'
export type CashKind = 'Receipt' | 'Payment'
export type CashMethod = 'Cash' | 'BankTransfer'
export type XntGrouping = 'Total' | 'Supplier' | 'Category' | 'Product'
export type Granularity = 'Day' | 'Week' | 'Month'

export const STOCK_KIND_LABELS: Record<StockKind, string> = {
  Receipt: 'Phiếu nhập hàng',
  SalesInvoice: 'Phiếu xuất bán',
  CustomerReturn: 'Khách trả hàng',
  SupplierReturn: 'Trả nhà cung cấp',
}

export const DOC_STATUS_LABELS: Record<DocStatus, string> = { Pending: 'Chờ duyệt', Approved: 'Đã duyệt', Cancelled: 'Đã huỷ' }
export const CASH_METHOD_LABELS: Record<CashMethod, string> = { Cash: 'Tiền mặt', BankTransfer: 'Chuyển khoản' }

export interface StockDocumentRow {
  id: string
  kind: StockKind
  number: string
  documentDate: string
  partnerId: string | null
  partnerName: string | null
  branchName: string | null
  total: number
  lineCount: number
  status: DocStatus
  isOnline: boolean
  orderCode: string | null
  createdByName: string | null
  createdAt: string
}

export interface StockLine {
  id: string
  skuId: string
  productId: string
  name: string
  skuCode: string | null
  variant: string | null
  barcode: string | null
  quantity: number
  unitPrice: number
  discountAmount: number
  vatRateBp: number
  vatAmount: number
  lineTotal: number
  unitCost: number
}

export interface StockDocument {
  id: string
  kind: StockKind
  number: string
  documentDate: string
  branchId: string | null
  branchName: string | null
  shelfId: string | null
  shelfName: string | null
  partnerId: string | null
  partnerName: string | null
  sourceDocumentId: string | null
  sourceNumber: string | null
  staffId: string | null
  staffName: string | null
  note: string | null
  status: DocStatus
  isOnline: boolean
  orderCode: string | null
  subtotal: number
  discountTotal: number
  vatTotal: number
  total: number
  lines: StockLine[]
  createdByName: string | null
  createdAt: string
  approvedByName: string | null
  approvedAt: string | null
}

export interface StockLineInput {
  skuId: string
  quantity: number
  unitPrice: number
  discountAmount: number
  vatRateBp: number
}

export interface StockDocumentInput {
  kind: StockKind
  documentDate?: string | null
  branchId?: string | null
  shelfId?: string | null
  partnerId?: string | null
  sourceDocumentId?: string | null
  staffId?: string | null
  note?: string | null
  lines: StockLineInput[]
}

export interface StockFilter {
  kind?: StockKind
  kinds?: StockKind[]
  status?: DocStatus
  q?: string
  from?: string
  to?: string
  online?: boolean
}

export interface SkuOption {
  skuId: string
  productId: string
  name: string
  variant: string | null
  skuCode: string | null
  barcode: string | null
  price: number
  stock: number
  available: number
  averageCost: number
}

export interface CashVoucher {
  id: string
  kind: CashKind
  number: string
  voucherDate: string
  partnerId: string | null
  partnerName: string | null
  personName: string | null
  reason: string
  amount: number
  method: CashMethod
  sourceRef: string | null
  attachmentUrl: string | null
  note: string | null
  status: DocStatus
  createdByName: string | null
  createdAt: string
  approvedByName: string | null
  approvedAt: string | null
  cancelledByName: string | null
  cancelledAt: string | null
  cancelReason: string | null
}

export interface CashVoucherInput {
  kind: CashKind
  voucherDate?: string | null
  partnerId?: string | null
  personName?: string | null
  reason: string
  amount: number
  method: CashMethod
  sourceRef?: string | null
  attachmentUrl?: string | null
  note?: string | null
}

export interface CashFilter {
  kind?: CashKind
  status?: DocStatus
  q?: string
  from?: string
  to?: string
  method?: CashMethod
}

export interface CashStats {
  totalReceipts: number
  totalPayments: number
  net: number
  points: { period: string; receipts: number; payments: number }[]
  byMethod: { method: CashMethod; receipts: number; payments: number }[]
}

export type DebtSide = 'All' | 'Receivable' | 'Payable'

export interface DebtRow {
  id: string
  code: string
  name: string
  type: PartnerType
  phone: string | null
  debtLimit: number | null
  opening: number
  increase: number
  decrease: number
  closing: number
  overLimit: boolean
}

export interface DebtSummary {
  rows: PagedResult<DebtRow>
  totalOpening: number
  totalIncrease: number
  totalDecrease: number
  totalReceivable: number
  totalPayable: number
}

export interface DebtDetail {
  partnerId: string
  code: string
  name: string
  type: PartnerType
  debtLimit: number | null
  opening: number
  closing: number
  entries: { id: string; entryDate: string; number: string; description: string; sourceType: string; sourceId: string; increase: number; decrease: number; balance: number }[]
}

export interface DebtTop {
  partnerId: string
  code: string
  name: string
  amount: number
  debtLimit: number | null
}

export interface DebtStats {
  totalReceivable: number
  totalPayable: number
  totalOverdue: number
  dueDays: number
  topReceivable: DebtTop[]
  topPayable: DebtTop[]
  overdue: DebtTop[]
  overLimit: DebtTop[]
}

export interface XntRow {
  key: string
  name: string
  code: string | null
  openingQty: number
  openingValue: number
  inQty: number
  inValue: number
  outQty: number
  outValue: number
  closingQty: number
  closingValue: number
}

export interface XntReport {
  period: string
  grouping: XntGrouping
  rows: PagedResult<XntRow>
  totals: XntRow
}

export interface StaffRevenue {
  period: string
  rows: { staffId: string | null; name: string; invoices: number; revenue: number; returns: number; net: number; cost: number; grossProfit: number }[]
  seriesNames: string[]
  // values: one per seriesNames (top staff); total: the shop's net revenue in the period, every staff included.
  // doanh số = invoices (số phiếu bán) + units (bán − khách trả); doanh thu = total — same documents (Phase 17 item 22)
  series: { label: string; values: number[]; total: number; invoices: number; units: number }[]
}

export type OrderWarningKind = 'ConfirmOverdue' | 'ShipOverdue' | 'DeliveryOverdue' | 'Complaint' | 'CancelRequested'

export const WARNING_LABELS: Record<OrderWarningKind, string> = {
  ConfirmOverdue: 'Quá hạn xác nhận',
  ShipOverdue: 'Quá hạn gửi hàng',
  DeliveryOverdue: 'Quá hạn giao',
  Complaint: 'Bị khiếu nại / trả hàng',
  CancelRequested: 'Yêu cầu huỷ',
}

export interface OrderWarnings {
  counts: Record<OrderWarningKind, number>
  items: { kind: OrderWarningKind; orderId: string; code: string; status: string; since: string; detail: string }[]
  cancelHotspots: { productId: string; name: string; cancelled: number; orders: number; cancelRateBp: number }[]
  // Orders of the chosen kind (or all) — each order once, under its most urgent warning
  total: number
}

const shop = (shopId: string) => `/seller/shops/${shopId}`

const qs = (o: Record<string, string | number | boolean | string[] | undefined | null>) => {
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(o)) {
    if (Array.isArray(v)) v.forEach((x) => p.append(k, x))
    else if (v !== undefined && v !== null && v !== '') p.set(k, String(v))
  }
  return p.toString()
}

export const stockApi = {
  list: (shopId: string, f: StockFilter, page: number, pageSize: number) =>
    apiRequest<PagedResult<StockDocumentRow>>(`${shop(shopId)}/stock-documents?${qs({ ...f, page, pageSize })}`),
  get: (shopId: string, id: string) => apiRequest<StockDocument>(`${shop(shopId)}/stock-documents/${id}`),
  skus: (shopId: string, q: string) => apiRequest<SkuOption[]>(`${shop(shopId)}/stock-documents/skus?${qs({ q })}`),
  // Who can be the seller on a sales invoice: the owner and the staff (UC27 doanh thu nhân viên)
  sellers: (shopId: string) => apiRequest<{ userId: string; name: string }[]>(`${shop(shopId)}/stock-documents/sellers`),
  create: (shopId: string, body: StockDocumentInput) => apiCommand<string>(`${shop(shopId)}/stock-documents`, { method: 'POST', body }),
  update: (shopId: string, id: string, body: StockDocumentInput) => apiCommand<string>(`${shop(shopId)}/stock-documents/${id}`, { method: 'PUT', body }),
  remove: (shopId: string, id: string) => apiCommand(`${shop(shopId)}/stock-documents/${id}`, { method: 'DELETE' }),
  approve: (shopId: string, id: string) => apiCommand(`${shop(shopId)}/stock-documents/${id}/approve`, { method: 'POST', body: {} }),
  cancel: (shopId: string, id: string) => apiCommand(`${shop(shopId)}/stock-documents/${id}/cancel`, { method: 'POST', body: {} }),
  print: (shopId: string, id: string) => download(`${shop(shopId)}/stock-documents/${id}/print`),
  labels: (shopId: string, id: string) => download(`${shop(shopId)}/stock-documents/${id}/labels`),
  exportSheet: (shopId: string, f: StockFilter) => download(`${shop(shopId)}/stock-documents/export?${qs({ ...f })}`),
}

export const cashApi = {
  list: (shopId: string, f: CashFilter, page: number, pageSize: number) =>
    apiRequest<PagedResult<CashVoucher>>(`${shop(shopId)}/cash-vouchers?${qs({ ...f, page, pageSize })}`),
  stats: (shopId: string, from: string, to: string) => apiRequest<CashStats>(`${shop(shopId)}/cash-vouchers/stats?${qs({ from, to })}`),
  create: (shopId: string, body: CashVoucherInput) => apiCommand<string>(`${shop(shopId)}/cash-vouchers`, { method: 'POST', body }),
  update: (shopId: string, id: string, body: CashVoucherInput) => apiCommand<string>(`${shop(shopId)}/cash-vouchers/${id}`, { method: 'PUT', body }),
  remove: (shopId: string, id: string) => apiCommand(`${shop(shopId)}/cash-vouchers/${id}`, { method: 'DELETE' }),
  approve: (shopId: string, id: string) => apiCommand(`${shop(shopId)}/cash-vouchers/${id}/approve`, { method: 'POST', body: {} }),
  /** Huỷ phiếu đã duyệt (CASH.CANCEL): reversing debt entry, the voucher stays as "Đã huỷ". */
  cancel: (shopId: string, id: string, reason: string) =>
    apiCommand(`${shop(shopId)}/cash-vouchers/${id}/cancel`, { method: 'POST', body: { reason } }),
  print: (shopId: string, id: string) => download(`${shop(shopId)}/cash-vouchers/${id}/print`),
}

export const booksApi = {
  debts: (shopId: string, from: string, to: string, q: string | undefined, side: DebtSide, page: number, pageSize: number) =>
    apiRequest<DebtSummary>(`${shop(shopId)}/books/debts?${qs({ from, to, q, side, page, pageSize })}`),
  debtDetail: (shopId: string, partnerId: string, from: string, to: string) =>
    apiRequest<DebtDetail>(`${shop(shopId)}/books/debts/${partnerId}?${qs({ from, to })}`),
  debtStats: (shopId: string) => apiRequest<DebtStats>(`${shop(shopId)}/books/debts/stats`),
  exportDebts: (shopId: string, from: string, to: string, q: string | undefined, side: DebtSide) =>
    download(`${shop(shopId)}/books/debts/export?${qs({ from, to, q, side })}`),
  xnt: (shopId: string, from: string, to: string, grouping: XntGrouping, q: string | undefined, page: number, pageSize: number) =>
    apiRequest<XntReport>(`${shop(shopId)}/books/xnt?${qs({ from, to, grouping, q, page, pageSize })}`),
  exportXnt: (shopId: string, from: string, to: string, grouping: XntGrouping, q: string | undefined, format: 'Xlsx' | 'Pdf') =>
    download(`${shop(shopId)}/books/xnt/export?${qs({ from, to, grouping, q, format })}`),
  staffRevenue: (shopId: string, from: string, to: string, granularity: Granularity) =>
    apiRequest<StaffRevenue>(`${shop(shopId)}/books/staff-revenue?${qs({ from, to, granularity })}`),
  warnings: (shopId: string, kind: OrderWarningKind | undefined, page: number, pageSize: number) =>
    apiRequest<OrderWarnings>(`${shop(shopId)}/books/order-warnings?${qs({ kind, page, pageSize })}`),
}
