import { useState } from 'react'
import { Alert, App, Button, Checkbox, Progress, Space, Typography, Upload } from 'antd'
import { DownloadOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import { memberImportApi, type ImportJob, type ImportJobStatus } from '../api/memberImport'
import { saveBlob } from '../api/platform'
import { formatDateTime } from '../lib/datetime'
import { formatNumber } from '../lib/money'
import DataTable from '../components/DataTable'
import StatusTag from '../components/StatusTag'
import type { StatusMap } from '../lib/status'

// SPEC 8 Import tài khoản đoàn viên: tệp mẫu, tải lên (.csv / .xlsx), chạy nền theo lô, tiến độ realtime, tải file lỗi

const JOB_STATUS: StatusMap = {
  Queued: { label: 'Chờ chạy', tone: 'default' },
  Running: { label: 'Đang chạy', tone: 'processing' },
  Completed: { label: 'Hoàn tất', tone: 'success' },
  Failed: { label: 'Thất bại', tone: 'error' },
}

const errorText = (e: unknown, fallback: string) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : fallback)
const active = (s: ImportJobStatus) => s === 'Queued' || s === 'Running'

const MemberImportPage = () => {
  const { message, modal } = App.useApp()
  const queryClient = useQueryClient()
  const [file, setFile] = useState<File | null>(null)
  const [sendInvites, setSendInvites] = useState(false)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)
  const jobs = useQuery({
    queryKey: ['member-import-jobs', page, pageSize],
    queryFn: () => memberImportApi.jobs(page, pageSize),
    // Progress bar: poll every 2 seconds while a job runs
    refetchInterval: (q) => (q.state.data?.items.some((j) => active(j.status)) ? 2000 : false),
  })
  const running = jobs.data?.items.some((j) => active(j.status)) ?? false
  const start = useMutation({
    mutationFn: () => memberImportApi.start(file!, sendInvites),
    onSuccess: (r) => { void message.success(r.message); setFile(null); setPage(1); void queryClient.invalidateQueries({ queryKey: ['member-import-jobs'] }) },
    onError: (e) => void message.error(errorText(e, 'Không tải lên được tệp.')),
  })
  const download = useMutation({
    mutationFn: async (a: { kind: 'template' } | { kind: 'errors'; id: string }) =>
      a.kind === 'template' ? saveBlob(await memberImportApi.template(), 'mau-import-doan-vien.xlsx') : saveBlob(await memberImportApi.errors(a.id), 'loi-import-doan-vien.csv'),
    onError: (e) => void message.error(errorText(e, 'Không tải được tệp.')),
  })
  const submit = () => {
    if (!sendInvites) { start.mutate(); return }
    // SMS invitations count against the SMS package: confirm first
    modal.confirm({
      title: 'Gửi SMS mời kích hoạt?',
      content: 'Mỗi tài khoản tạo thành công nhận 1 tin nhắn, tính vào hạn mức SMS của gói (xem Giám sát SMS).',
      okText: 'Import và gửi SMS', cancelText: 'Không',
      onOk: () => start.mutateAsync(),
    })
  }

  return (
    <DataTable<ImportJob>
      header={{
        title: 'Import tài khoản đoàn viên',
        description: 'Tạo hàng loạt tài khoản đoàn viên ở trạng thái Chờ kích hoạt (đoàn viên kích hoạt bằng OTP); tối đa 400.000 dòng mỗi tệp',
        actions: <Button icon={<DownloadOutlined aria-hidden />} loading={download.isPending} onClick={() => download.mutate({ kind: 'template' })}>Tải tệp mẫu</Button>,
      }}
      toolbar={(
        <Space direction="vertical" style={{ width: '100%' }}>
          <Alert type="info" showIcon message="Tệp lớn nên lưu dạng CSV (mã hoá UTF-8) với cùng dòng tiêu đề như tệp mẫu. Hệ thống kiểm tra trùng số điện thoại, email, CCCD, mã đoàn viên trong tệp và với dữ liệu đã có; dòng lỗi được bỏ qua và tải về được kèm lý do." />
          <Space wrap>
            <Upload accept=".csv,.xlsx" maxCount={1} beforeUpload={(f) => { setFile(f); return false }} onRemove={() => setFile(null)}
              fileList={file ? [{ uid: '1', name: file.name, status: 'done' }] : []}>
              <Button icon={<UploadOutlined aria-hidden />}>Chọn tệp (.csv, .xlsx)</Button>
            </Upload>
            <Checkbox checked={sendInvites} onChange={(e) => setSendInvites(e.target.checked)}>Gửi SMS mời kích hoạt</Checkbox>
            <Button type="primary" disabled={!file || running} loading={start.isPending} onClick={submit} data-testid="member-import-start">Bắt đầu import</Button>
            {running && <Typography.Text type="secondary">Đang có lượt import chạy…</Typography.Text>}
          </Space>
        </Space>
      )}
      rowKey="id" testId="member-import-jobs" emptyText="Chưa có lượt import nào"
      loading={jobs.isPending} error={jobs.error} dataSource={jobs.data?.items}
      paging={{ page, pageSize, total: jobs.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
      columns={[
        { title: 'Tệp', dataIndex: 'fileName', render: (v: string, j) => <><span className="cell-main">{v}</span><span className="cell-sub">{formatDateTime(j.createdAt)}</span></> },
        { title: 'Trạng thái', dataIndex: 'status', render: (s: ImportJobStatus, j) => <><StatusTag map={JOB_STATUS} value={s} />{j.error && <span className="cell-sub">{j.error}</span>}</> },
        { title: 'Tiến độ', width: 220, render: (_, j) => <Progress percent={j.percent} size="small" status={j.status === 'Failed' ? 'exception' : active(j.status) ? 'active' : undefined} /> },
        { title: 'Tổng dòng', dataIndex: 'total', align: 'right', render: (v: number) => formatNumber(v) },
        { title: 'Thành công', dataIndex: 'succeeded', align: 'right', render: (v: number) => formatNumber(v) },
        { title: 'Lỗi', dataIndex: 'failed', align: 'right', render: (v: number) => formatNumber(v) },
        { title: 'SMS mời', dataIndex: 'sendInvites', render: (v: boolean) => (v ? 'Có' : 'Không') },
        {
          title: '', key: 'actions', align: 'right',
          render: (_, j) => j.failed > 0 && !active(j.status) && (
            <Button size="small" icon={<DownloadOutlined aria-hidden />} onClick={() => download.mutate({ kind: 'errors', id: j.id })}>Tải file lỗi</Button>
          ),
        },
      ]}
    />
  )
}

export default MemberImportPage
