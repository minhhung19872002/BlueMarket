import { apiCommand, apiRequest } from './http'
import type { PagedResult } from './admin'

export type AttributeInputType = 'SingleSelect' | 'MultiSelect' | 'Text' | 'Number'
export type ProductStatus = 'Draft' | 'PendingReview' | 'Active' | 'Hidden' | 'Banned' | 'Deleted'
export type ShopStatus = 'PendingReview' | 'Active' | 'Vacation' | 'Locked' | 'Rejected'

export interface CategoryNode {
  id: string
  parentId: string | null
  name: string
  iconUrl: string | null
  level: number
  sortOrder: number
  isActive: boolean
  // Shown to buyers (false also when a category above is hidden); sellers still list in it
  isVisible: boolean
  commissionRateBp: number
  isLeaf: boolean
  children: CategoryNode[]
}

export interface CategoryAttribute {
  id: string
  categoryId: string
  name: string
  inputType: AttributeInputType
  unit: string | null
  isRequired: boolean
  isFilterable: boolean
  options: string[]
  sortOrder: number
}

export interface Brand {
  id: string
  name: string
  slug: string
  logoUrl: string | null
  isVerified: boolean
}

export interface ReviewRow {
  id: string
  name: string
  imageUrl: string | null
  shopId: string
  shopName: string
  categoryPath: string[]
  minPrice: number
  maxPrice: number
  status: ProductStatus
  flags: string | null
  submittedAt: string | null
}

export interface ProductDetail {
  id: string
  name: string
  description: string
  status: ProductStatus
  categoryPath: string[]
  media: { type: 'Image' | 'Video'; url: string }[]
  tiers: { name: string; options: { value: string }[] }[]
  skus: { id: string; option1: string | null; option2: string | null; price: number; originalPrice: number; stock: number; isActive: boolean }[]
  flags: string | null
  banReason: string | null
  reviewNote: string | null
}

export interface ShopRow {
  id: string
  name: string
  type: 'Personal' | 'Business' | 'Mall'
  status: ShopStatus
  isPreferred: boolean
  ownerName: string
  ownerPhone: string | null
  productCount: number
  createdAt: string
  approvedAt: string | null
  taxCode: string | null
  provinceCode: string | null
}

export interface ShopAddressInput {
  contactName: string
  phone: string
  provinceCode: string
  wardCode: string
  street: string
}

export interface CreateShopInput {
  name: string
  type: 'Personal' | 'Business'
  description?: string
  ownerFullName: string
  ownerPhone?: string
  ownerEmail?: string
  legalName: string
  taxCode?: string
  warehouse: ShopAddressInput
}

export interface CreateShopResult {
  shopId: string
  ownerId: string
  newAccount: boolean
  temporaryPassword: string | null
  sentTo: string | null
}

export interface ShopLinkGroup {
  id: string
  name: string
  isActive: boolean
  shops: { id: string; name: string; slug: string; logoUrl: string | null; status: ShopStatus }[]
  createdAt: string
}

export interface LegalDocument {
  id: string
  type: string
  title: string
  number: string | null
  expiresOn: string | null
  status: 'Pending' | 'Approved' | 'Rejected'
  rejectReason: string | null
  reviewedAt: string | null
  uploadedAt: string
  fileUrl: string | null
}

export interface ShopBranch {
  id: string
  name: string
  contactName: string
  phone: string
  address: string
  isPickupDefault: boolean
  createdAt: string
}

export interface ShopStaffMember {
  userId: string
  fullName: string
  phoneMasked: string | null
  email: string | null
  role: string
  permissions: string[]
  isLocked: boolean
  joinedAt: string
}

export interface ShopDetail {
  id: string
  name: string
  description: string
  type: 'Personal' | 'Business' | 'Mall'
  status: ShopStatus
  isPreferred: boolean
  rejectReason: string | null
  lockReason: string | null
  ownerName: string
  ownerPhone: string | null
  kyc: {
    legalName: string
    taxCode: string | null
    idCardNumberMasked: string | null
    status: string
    idCardFrontUrl: string | null
    idCardBackUrl: string | null
    businessLicenseUrl: string | null
    /** UC08: a new legal name / tax code the shop asked for, waiting for review (Phase 17 item 5) */
    pendingLegalName: string | null
    pendingTaxCode: string | null
    identityChangeRequestedAt: string | null
  } | null
  warehouse: { contactName: string; phone: string; address: string } | null
  bankName: string | null
  bankAccountLast4: string | null
  createdAt: string
}

const q = (params: Record<string, string | number | boolean | undefined>) =>
  new URLSearchParams(Object.entries(params).filter(([, v]) => v !== undefined && v !== '').map(([k, v]) => [k, String(v)])).toString()

export const catalogApi = {
  categories: () => apiRequest<CategoryNode[]>('/admin/categories'),
  saveCategory: (body: { id?: string; parentId: string | null; name: string; iconUrl?: string | null; sortOrder: number; commissionRateBp: number; isActive: boolean; isVisible: boolean }) =>
    apiCommand<string>('/admin/categories', { method: 'POST', body }),
  attributes: (categoryId: string) => apiRequest<CategoryAttribute[]>(`/categories/${categoryId}/attributes`),
  saveAttribute: (body: Omit<CategoryAttribute, 'id'> & { id?: string }) => apiCommand<string>('/admin/categories/attributes', { method: 'POST', body }),
  deleteAttribute: (id: string) => apiCommand(`/admin/categories/attributes/${id}`, { method: 'DELETE' }),

  brands: (search: string) => apiRequest<Brand[]>(`/brands?q=${encodeURIComponent(search)}`),
  saveBrand: (body: { id?: string; name: string; logoUrl: string | null; isVerified: boolean }) =>
    apiCommand<string>('/admin/brands', { method: 'POST', body }),

  reviewQueue: (p: { status: ProductStatus; q?: string; flaggedOnly?: boolean; page: number; pageSize: number }) =>
    apiRequest<PagedResult<ReviewRow>>(`/admin/products?${q(p)}`),
  product: (id: string) => apiRequest<ProductDetail>(`/admin/products/${id}`),
  moderate: (id: string, action: 'approve' | 'reject' | 'ban' | 'unban', reason?: string) =>
    apiCommand<string>(`/admin/products/${id}/${action}`, { method: 'POST', body: reason === undefined ? undefined : { reason } }),

  shops: (p: { status?: ShopStatus; q?: string; provinceCode?: string; page: number; pageSize: number }) =>
    apiRequest<PagedResult<ShopRow>>(`/admin/shops?${q(p)}`),
  shopLinks: (p: { q?: string; page: number; pageSize: number }) => apiRequest<PagedResult<ShopLinkGroup>>(`/admin/shop-links?${q(p)}`),
  saveShopLink: (id: string | undefined, body: { name: string; isActive: boolean; shopIds: string[] }) =>
    apiCommand<string>(id ? `/admin/shop-links/${id}` : '/admin/shop-links', { method: id ? 'PUT' : 'POST', body }),
  deleteShopLink: (id: string) => apiCommand(`/admin/shop-links/${id}`, { method: 'DELETE' }),
  createShop: (body: CreateShopInput) => apiCommand<CreateShopResult>('/admin/shops', { method: 'POST', body }),
  shopBranches: (id: string) => apiRequest<ShopBranch[]>(`/admin/shops/${id}/branches`),
  addShopBranch: (id: string, body: { name: string; address: ShopAddressInput }) =>
    apiCommand<string>(`/admin/shops/${id}/branches`, { method: 'POST', body }),
  shopLegalDocuments: (id: string) => apiRequest<LegalDocument[]>(`/admin/shops/${id}/legal-documents`),
  reviewLegalIdentity: (shopId: string, approve: boolean, reason?: string) =>
    apiCommand(`/admin/shops/${shopId}/legal-identity/review`, { method: 'POST', body: { approve, reason } }),
  reviewLegalDocument: (shopId: string, documentId: string, approve: boolean, reason?: string) =>
    apiCommand(`/admin/shops/${shopId}/legal-documents/${documentId}/review`, { method: 'POST', body: { approve, reason } }),
  shopStaff: (id: string) => apiRequest<ShopStaffMember[]>(`/admin/shops/${id}/staff`),
  shop: (id: string) => apiRequest<ShopDetail>(`/admin/shops/${id}`),
  // UC04 "Sửa" / "Xoá"
  updateShop: (id: string, body: { name: string; description?: string; legalName: string; taxCode?: string }) =>
    apiCommand(`/admin/shops/${id}`, { method: 'PUT', body }),
  deleteShop: (id: string) => apiCommand(`/admin/shops/${id}`, { method: 'DELETE' }),
  moderateShop: (id: string, action: 'approve' | 'reject' | 'lock' | 'unlock', reason?: string) =>
    apiCommand<string>(`/admin/shops/${id}/${action}`, { method: 'POST', body: reason === undefined ? undefined : { reason } }),
  setLabels: (id: string, isMall: boolean, isPreferred: boolean) =>
    apiCommand(`/admin/shops/${id}/labels`, { method: 'PUT', body: { isMall, isPreferred } }),
}
