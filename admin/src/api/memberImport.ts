// SPEC 8: import tài khoản đoàn viên (300.000 dòng) — chạy nền, theo dõi tiến độ, tải file lỗi
import { ApiError, apiRequest, refreshSession } from './http'
import type { PagedResult } from './admin'
import { fetchFile } from './platform'
import { useAuthStore } from '../stores/auth'

export type ImportJobStatus = 'Queued' | 'Running' | 'Completed' | 'Failed'

export interface ImportJob {
  id: string
  fileName: string
  status: ImportJobStatus
  total: number
  processed: number
  succeeded: number
  failed: number
  percent: number
  error: string | null
  sendInvites: boolean
  createdAt: string
  startedAt: string | null
  finishedAt: string | null
}

async function start(file: File, sendInvites: boolean, retried = false): Promise<{ data: string; message: string }> {
  const form = new FormData()
  form.append('file', file)
  form.append('sendInvites', String(sendInvites))
  const token = useAuthStore.getState().accessToken
  const res = await fetch('/api/admin/members/import', { method: 'POST', body: form, credentials: 'include', headers: token ? { Authorization: `Bearer ${token}` } : {} })
  if (res.status === 401 && !retried && (await refreshSession())) return start(file, sendInvites, true)
  const body = (await res.json().catch(() => null)) as { success: boolean; data: string; message: string } | null
  if (!res.ok || !body?.success) throw new ApiError(res.status, body?.message ?? 'Không tải lên được tệp.')
  return { data: body.data, message: body.message }
}

export const memberImportApi = {
  start,
  jobs: (page: number, pageSize: number) => apiRequest<PagedResult<ImportJob>>(`/admin/members/import?page=${page}&pageSize=${pageSize}`),
  template: () => fetchFile('/admin/members/import/template'),
  errors: (id: string) => fetchFile(`/admin/members/import/${id}/errors`),
}
