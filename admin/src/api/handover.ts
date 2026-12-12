import { apiCommand, apiRequest } from './http'
import { fetchFile } from './platform'

// Spec 11 xuất dữ liệu bàn giao (TLĐ): ZIP (AES-256, handover password) of CSV per table with encrypted columns decrypted,
// SCHEMA.md, the stored files (MinIO) and the database dump — Phase 17 item 42

export interface HandoverFile {
  name: string
  sizeBytes: number
  createdAt: string
  ready: boolean
}

export const handoverApi = {
  files: () => apiRequest<HandoverFile[]>('/admin/handover'),
  start: (password: string) => apiCommand('/admin/handover', { method: 'POST', body: JSON.stringify({ password }) }),
  download: (name: string) => fetchFile(`/admin/handover/${encodeURIComponent(name)}`),
}
