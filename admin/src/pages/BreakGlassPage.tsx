import { useState } from 'react'
import { Alert, App, Button, Card, Form, Input, Modal, Popconfirm, Select, Space, Table, Tag, Typography } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import { BREAK_GLASS_STATUS_LABEL, breakGlassApi, type BreakGlassRow, type BreakGlassStatus } from '../api/oversight'
import { formatDateTime } from '../lib/datetime'
import { P, can } from '../permissions'

const STATUS_COLOR: Record<BreakGlassStatus, string> = { Pending: 'gold', Approved: 'red', Rejected: 'default', Revoked: 'default', Expired: 'default' }
const DURATIONS = [30, 60, 120, 240].map((m) => ({ value: m, label: m < 60 ? `${m} phút` : `${m / 60} giờ` }))

const errorText = (e: unknown, fallback: string) => (e instanceof ApiError ? e.message : fallback)

const baseColumns = [
  { title: 'Gửi lúc', dataIndex: 'requestedAt', width: 150, render: (v: string) => formatDateTime(v) },
  { title: 'Lý do', dataIndex: 'reason' },
  { title: 'Quyền tạm', dataIndex: 'permissions', render: (v: string[]) => v.map((p) => <Tag key={p}>{p}</Tag>) },
  { title: 'Thời hạn', dataIndex: 'minutes', width: 90, render: (v: number) => (v < 60 ? `${v} phút` : `${v / 60} giờ`) },
  {
    title: 'Trạng thái', dataIndex: 'status', width: 130,
    render: (s: BreakGlassStatus) => <Tag color={STATUS_COLOR[s]}>{BREAK_GLASS_STATUS_LABEL[s]}</Tag>,
  },
  { title: 'Hết hạn lúc', dataIndex: 'expiresAt', width: 150, render: (v: string) => formatDateTime(v) },
  { title: 'Số thao tác', dataIndex: 'useCount', width: 100, align: 'right' as const },
]

/** TECH_OPS: ask for temporary access with a reason and a duration; see one's own requests. */
const RequestCard = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<{ reason: string; permissions: string[]; minutes: number }>()
  const grantable = useQuery({ queryKey: ['break-glass-permissions'], queryFn: breakGlassApi.permissions })
  const mine = useQuery({ queryKey: ['break-glass-mine'], queryFn: breakGlassApi.mine })
  const ask = useMutation({
    mutationFn: breakGlassApi.request,
    onSuccess: (r) => {
      message.success(r.message)
      form.resetFields()
      void queryClient.invalidateQueries({ queryKey: ['break-glass-mine'] })
    },
    onError: (e) => message.error(errorText(e, 'Không gửi được yêu cầu.')),
  })
  return (
    <Card title="Yêu cầu truy cập khẩn cấp">
      <Alert type="warning" showIcon style={{ marginBottom: 16 }}
        message="Chỉ dùng khi buộc phải xem dữ liệu để xử lý sự cố. Cán bộ TLĐ duyệt; trong thời hạn được cấp, mọi thao tác đều được ghi nhật ký và báo cho TLĐ, hết hạn quyền tự thu hồi." />
      <Form form={form} layout="vertical" initialValues={{ minutes: 60 }} onFinish={(v) => ask.mutate(v)} style={{ maxWidth: 720 }}>
        <Form.Item name="reason" label="Lý do (sự cố gì, dữ liệu nào cần xem)" rules={[{ required: true, min: 10, message: 'Lý do cần ít nhất 10 ký tự.' }]}>
          <Input.TextArea rows={3} maxLength={1000} showCount />
        </Form.Item>
        <Form.Item name="permissions" label="Quyền cần cấp tạm" rules={[{ required: true, message: 'Chọn ít nhất một quyền.' }]}>
          <Select mode="multiple" loading={grantable.isPending}
            options={grantable.data?.map((p) => ({ value: p.code, label: `${p.name} (${p.code})` }))} />
        </Form.Item>
        <Form.Item name="minutes" label="Thời hạn">
          <Select style={{ width: 160 }} options={DURATIONS} />
        </Form.Item>
        <Button type="primary" htmlType="submit" loading={ask.isPending}>Gửi yêu cầu</Button>
      </Form>
      <Typography.Title level={5} style={{ marginTop: 24 }}>Yêu cầu của tôi</Typography.Title>
      <Table<BreakGlassRow> scroll={{ x: 'max-content' }} rowKey="id" size="small" loading={mine.isPending} dataSource={mine.data} pagination={false}
        columns={[...baseColumns, { title: 'Ghi chú TLĐ', dataIndex: 'decisionNote', render: (v: string | null) => v ?? '—' }]} />
    </Card>
  )
}

/** TLĐ: approve, reject (with a reason) or revoke early. */
const ApproveCard = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<BreakGlassStatus | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [noteFor, setNoteFor] = useState<{ row: BreakGlassRow; kind: 'reject' | 'revoke' } | null>(null)
  const [note, setNote] = useState('')
  const list = useQuery({ queryKey: ['break-glass', status, page, pageSize], queryFn: () => breakGlassApi.list({ status, page, pageSize }) })
  const done = (r: { message: string }) => {
    message.success(r.message)
    setNoteFor(null)
    setNote('')
    void queryClient.invalidateQueries({ queryKey: ['break-glass'] })
  }
  const approve = useMutation({ mutationFn: (id: string) => breakGlassApi.approve(id), onSuccess: done,
    onError: (e) => message.error(errorText(e, 'Không duyệt được.')) })
  const decide = useMutation({
    mutationFn: ({ id, kind, text }: { id: string; kind: 'reject' | 'revoke'; text: string }) =>
      kind === 'reject' ? breakGlassApi.reject(id, text) : breakGlassApi.revoke(id, text),
    onSuccess: done,
    onError: (e) => message.error(errorText(e, 'Không thực hiện được.')),
  })

  return (
    <Card title="Duyệt truy cập khẩn cấp" extra={(
      <Select allowClear placeholder="Trạng thái" style={{ width: 180 }} value={status} onChange={(v) => { setStatus(v); setPage(1) }}
        options={Object.entries(BREAK_GLASS_STATUS_LABEL).map(([value, label]) => ({ value, label }))} />
    )}>
      {list.isError && <Alert type="error" showIcon message={errorText(list.error, 'Không tải được danh sách.')} />}
      <Table<BreakGlassRow> scroll={{ x: 'max-content' }}
        rowKey="id" size="small" loading={list.isPending} dataSource={list.data?.items}
        pagination={{ current: page, pageSize, total: list.data?.totalCount, showSizeChanger: true, onChange: (p, s) => { setPage(p); setPageSize(s) } }}
        columns={[
          { title: 'Người yêu cầu', dataIndex: 'userName', render: (v: string | null) => v ?? '—' },
          ...baseColumns,
          { title: 'Người duyệt', render: (_, r) => (r.decidedByName ? `${r.decidedByName} · ${r.decidedAt ? formatDateTime(r.decidedAt) : ''}` : '—') },
          {
            title: 'Thao tác', width: 200,
            render: (_, r) => (
              <Space>
                {r.status === 'Pending' && (
                  <Popconfirm title={`Cấp quyền tạm ${r.minutes} phút cho ${r.userName ?? 'người này'}?`} okText="Duyệt" cancelText="Không"
                    onConfirm={() => approve.mutate(r.id)}>
                    <Button size="small" type="primary">Duyệt</Button>
                  </Popconfirm>
                )}
                {r.status === 'Pending' && <Button size="small" data-confirm="dialog" onClick={() => setNoteFor({ row: r, kind: 'reject' })}>Từ chối</Button>}
                {r.status === 'Approved' && <Button size="small" danger data-confirm="dialog" onClick={() => setNoteFor({ row: r, kind: 'revoke' })}>Thu hồi</Button>}
              </Space>
            ),
          },
        ]}
      />
      <Modal open={noteFor !== null} title={noteFor?.kind === 'reject' ? 'Từ chối yêu cầu' : 'Thu hồi quyền tạm'}
        okText={noteFor?.kind === 'reject' ? 'Từ chối' : 'Thu hồi'} cancelText="Đóng" confirmLoading={decide.isPending}
        okButtonProps={{ disabled: note.trim().length === 0 }}
        onOk={() => noteFor && decide.mutate({ id: noteFor.row.id, kind: noteFor.kind, text: note.trim() })}
        onCancel={() => { setNoteFor(null); setNote('') }}>
        <Input.TextArea rows={3} maxLength={500} placeholder="Lý do" value={note} onChange={(e) => setNote(e.target.value)} />
      </Modal>
    </Card>
  )
}

/** HSMT 3.1 break-glass: the operator's technical staff reach TLĐ's data only with TLĐ's approval, for at most 4 hours. */
const BreakGlassPage = ({ permissions }: { permissions: readonly string[] }) => (
  <Space direction="vertical" size="middle" style={{ width: '100%' }}>
    <Typography.Title level={3} style={{ margin: 0 }}>Truy cập khẩn cấp</Typography.Title>
    {can(permissions, P.BreakGlassApprove) && <ApproveCard />}
    {can(permissions, P.BreakGlassRequest) && <RequestCard />}
  </Space>
)

export default BreakGlassPage
