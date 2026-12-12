import { useState } from 'react'
import { Alert, App, Button, Form, Input, Modal, Typography } from 'antd'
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
  // Phase 17 item 42: every file of the package is encrypted with this password (never stored, handed over by protocol)
  const [asking, setAsking] = useState(false)
  const [form] = Form.useForm<{ password: string; confirm: string }>()
  const start = useMutation({
    mutationFn: (password: string) => handoverApi.start(password),
    onSuccess: (r) => {
      void message.success(r.message)
      setAsking(false)
      form.resetFields()
      setTimeout(() => void queryClient.invalidateQueries({ queryKey: ['handover-files'] }), 1500)
    },
    onError: (e) => void message.error(e instanceof ApiError ? e.message : 'Không bắt đầu được.'),
  })
  const download = useMutation({
    mutationFn: async (name: string) => saveBlob(await handoverApi.download(name), name),
    onError: (e) => void message.error(e instanceof ApiError ? e.message : 'Không tải được tệp.'),
  })

  return (
    <>
    <DataTable<HandoverFile>
      header={{
        title: 'Xuất dữ liệu bàn giao',
        description: 'Toàn bộ dữ liệu nghiệp vụ ở định dạng đọc được khi kết thúc hợp đồng',
        actions: (
          <Button type="primary" icon={<DatabaseOutlined aria-hidden />} disabled={running} loading={start.isPending} onClick={() => setAsking(true)} data-testid="handover-start">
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
              Gói ZIP được <b>mã hoá AES-256 bằng mật khẩu bàn giao</b> (mở bằng 7-Zip / WinRAR), gồm: dữ liệu từng bảng dạng CSV (UTF-8, dòng đầu là tên cột;
              CCCD, ngày sinh, số tài khoản đã giải mã), tệp <b>SCHEMA.md</b> mô tả cấu trúc và số dòng từng bảng, toàn bộ tệp lưu trữ (ảnh, hồ sơ pháp lý) trong
              thư mục <b>media/</b>, và bản sao lưu đầy đủ <b>database.dump</b> (khôi phục bằng pg_restore). Không xuất mật khẩu, khoá bí mật, mã OTP.
              Hệ thống không lưu mật khẩu bàn giao: giao mật khẩu theo biên bản, tách khỏi tệp. Mỗi lần tạo và tải đều được ghi nhật ký.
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
        <Modal title="Mật khẩu bàn giao" open={asking} okText="Tạo gói" cancelText="Huỷ" confirmLoading={start.isPending}
          onCancel={() => setAsking(false)} onOk={() => void form.validateFields().then((v) => start.mutate(v.password))} destroyOnClose>
          <Typography.Paragraph type="secondary">
            Mọi tệp trong gói được mã hoá bằng mật khẩu này. Hệ thống không lưu lại — ghi vào biên bản bàn giao; mất mật khẩu thì phải tạo gói mới.
          </Typography.Paragraph>
          <Form form={form} layout="vertical" preserve={false}>
            <Form.Item name="password" label="Mật khẩu" rules={[
              { required: true, message: 'Vui lòng nhập mật khẩu.' },
              { min: 12, message: 'Tối thiểu 12 ký tự.' },
              { pattern: /(?=.*\p{L})(?=.*\d)/u, message: 'Cần có cả chữ và số.' },
            ]}>
              <Input.Password autoComplete="new-password" data-testid="handover-password" />
            </Form.Item>
            <Form.Item name="confirm" label="Nhập lại mật khẩu" dependencies={['password']} rules={[
              { required: true, message: 'Vui lòng nhập lại mật khẩu.' },
              ({ getFieldValue }) => ({ validator: (_, v) => (v === getFieldValue('password') ? Promise.resolve() : Promise.reject(new Error('Hai mật khẩu không khớp.'))) }),
            ]}>
              <Input.Password autoComplete="new-password" data-testid="handover-password-confirm" />
            </Form.Item>
          </Form>
        </Modal>
    </>
  )
}

export default HandoverPage
