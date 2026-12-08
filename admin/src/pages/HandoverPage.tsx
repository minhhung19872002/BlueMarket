import { Alert, App, Button, Typography } from 'antd'
import { CloudDownloadOutlined, DatabaseOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import { handoverApi, type HandoverFile } from '../api/handover'
import { saveBlob } from '../api/platform'
import { formatDateTime } from '../lib/datetime'
import { formatNumber } from '../lib/money'
import DataTable from '../components/DataTable'
import StatusTag from '../components/StatusTag'
import type { StatusMap } from '../lib/status'

// Spec 11 xuất dữ liệu bàn giao (HSMT 3.1): TLĐ exports every business table when the contract ends

const STATE: StatusMap = {
  ready: { label: 'Sẵn sàng', tone: 'success' },
  running: { label: 'Đang tạo', tone: 'processing' },
}

const size = (bytes: number) => (bytes >= 1024 * 1024 ? `${formatNumber(Math.round(bytes / 1024 / 1024))} MB` : `${formatNumber(Math.ceil(bytes / 1024))} KB`)

const HandoverPage = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const files = useQuery({
    queryKey: ['handover-files'],
    queryFn: handoverApi.files,
    refetchInterval: (q) => (q.state.data?.some((f) => !f.ready) ? 3000 : false),
  })
  const running = files.data?.some((f) => !f.ready) ?? false
  const start = useMutation({
    mutationFn: handoverApi.start,
    onSuccess: (r) => { void message.success(r.message); setTimeout(() => void queryClient.invalidateQueries({ queryKey: ['handover-files'] }), 1500) },
    onError: (e) => void message.error(e instanceof ApiError ? e.message : 'Không bắt đầu được.'),
  })
  const download = useMutation({
    mutationFn: async (name: string) => saveBlob(await handoverApi.download(name), name),
    onError: (e) => void message.error(e instanceof ApiError ? e.message : 'Không tải được tệp.'),
  })

  return (
    <DataTable<HandoverFile>
      header={{
        title: 'Xuất dữ liệu bàn giao',
        description: 'Toàn bộ dữ liệu nghiệp vụ ở định dạng đọc được khi kết thúc hợp đồng',
        actions: (
          <Button type="primary" icon={<DatabaseOutlined aria-hidden />} disabled={running} loading={start.isPending} onClick={() => start.mutate()} data-testid="handover-start">
            Tạo gói bàn giao
          </Button>
        ),
      }}
      toolbar={(
        <Alert
          type="info"
          showIcon
          message={(
            <Typography.Text>
              Gói ZIP gồm: dữ liệu từng bảng dạng CSV (UTF-8, dòng đầu là tên cột), tệp <b>SCHEMA.md</b> mô tả cấu trúc và số dòng từng bảng,
              và bản sao lưu đầy đủ <b>database.dump</b> (khôi phục bằng pg_restore). Không xuất mật khẩu, khoá bí mật, mã OTP. Mỗi lần tạo và tải đều được ghi nhật ký.
            </Typography.Text>
          )}
        />
      )}
      rowKey="name" testId="handover-files" emptyText="Chưa có gói bàn giao nào"
      loading={files.isPending} error={files.error} dataSource={files.data}
      columns={[
        { title: 'Tệp', dataIndex: 'name', render: (v: string) => <span className="cell-main">{v}</span> },
        { title: 'Tạo lúc', dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
        { title: 'Dung lượng', dataIndex: 'sizeBytes', align: 'right', render: (v: number) => size(v) },
        { title: 'Trạng thái', dataIndex: 'ready', render: (v: boolean) => <StatusTag map={STATE} value={v ? 'ready' : 'running'} /> },
        {
          title: '', key: 'actions', align: 'right',
          render: (_, f) => f.ready && (
            <Button size="small" icon={<CloudDownloadOutlined aria-hidden />} loading={download.isPending && download.variables === f.name} onClick={() => download.mutate(f.name)}>
              Tải về
            </Button>
          ),
        },
      ]}
    />
  )
}

export default HandoverPage
