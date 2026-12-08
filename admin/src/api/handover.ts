import { apiCommand, apiRequest } from './http'
import { fetchFile } from './platform'

// Spec 11 xuất dữ liệu bàn giao (TLĐ): ZIP of CSV per table + SCHEMA.md + database dump

export interface HandoverFile {
  name: string
  sizeBytes: number
  createdAt: string
  ready: boolean
}

export const handoverApi = {
  files: () => apiRequest<HandoverFile[]>('/admin/handover'),
  start: () => apiCommand('/admin/handover', { method: 'POST' }),
  download: (name: string) => fetchFile(`/admin/handover/${encodeURIComponent(name)}`),
}
