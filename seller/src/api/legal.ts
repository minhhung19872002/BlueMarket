// UC07 / UC08: the shop's legal papers (GPKD, ATTP…) — each one reviewed by the operator.
import { apiCommand, apiRequest } from './http'

export type LegalDocumentType = 'BusinessLicense' | 'FoodSafety' | 'Trademark' | 'Distribution' | 'ProductQuality' | 'Other'
export type LegalDocumentStatus = 'Pending' | 'Approved' | 'Rejected'

export const LEGAL_TYPE_LABELS: Record<LegalDocumentType, string> = {
  BusinessLicense: 'Giấy chứng nhận đăng ký kinh doanh',
  FoodSafety: 'Giấy chứng nhận đủ điều kiện ATTP',
  Trademark: 'Giấy chứng nhận nhãn hiệu',
  Distribution: 'Uỷ quyền / hợp đồng phân phối',
  ProductQuality: 'Công bố chất lượng sản phẩm',
  Other: 'Giấy tờ khác',
}

export interface LegalDocument {
  id: string
  type: LegalDocumentType
  title: string
  number: string | null
  expiresOn: string | null
  status: LegalDocumentStatus
  rejectReason: string | null
  reviewedAt: string | null
  uploadedAt: string
  fileUrl: string | null
}

export interface LegalDocumentInput {
  type: LegalDocumentType
  title: string
  number?: string | null
  expiresOn?: string | null
  assetId: string
}

/** UC08: the legal name / tax code, and a change the shop asked for that waits for the operator (Phase 17 item 5). */
export interface LegalIdentity {
  legalName: string
  taxCode: string | null
  pendingLegalName: string | null
  pendingTaxCode: string | null
  requestedAt: string | null
  rejectReason: string | null
}

const base = (shopId: string) => `/seller/shops/${shopId}/legal-documents`

export const legalApi = {
  list: (shopId: string) => apiRequest<LegalDocument[]>(base(shopId)),
  add: (shopId: string, body: LegalDocumentInput) => apiCommand<string>(base(shopId), { method: 'POST', body }),
  replace: (shopId: string, id: string, body: LegalDocumentInput) => apiCommand<string>(`${base(shopId)}/${id}`, { method: 'PUT', body }),
  remove: (shopId: string, id: string) => apiCommand(`${base(shopId)}/${id}`, { method: 'DELETE' }),
  identity: (shopId: string) => apiRequest<LegalIdentity>(`/seller/shops/${shopId}/legal-identity`),
  requestIdentityChange: (shopId: string, body: { legalName: string; taxCode: string | null }) =>
    apiCommand(`/seller/shops/${shopId}/legal-identity`, { method: 'PUT', body }),
}
