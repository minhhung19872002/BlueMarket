import { useState } from 'react'
import { App, Button, Form, Input, InputNumber, Modal, Popconfirm, Select, Space, Switch, Tag } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import { CRM_COLORS, crmApi, type CustomerStatus, type CustomerStatusInput, type CustomerTier, type CustomerTierInput } from '../api/crm'
import { formatNumber, formatPrice } from '../lib/money'
import DataTable from '../components/DataTable'

// UC61 trạng thái khách hàng, UC62 hạng khách hàng

const errorText = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không thực hiện được.')
const COLOR_OPTIONS = CRM_COLORS.map((c) => ({ value: c, label: <Tag color={c === 'default' ? undefined : c}>{c}</Tag> }))
const ACTIVE_OPTIONS = [{ value: 'true', label: 'Đang dùng' }, { value: 'false', label: 'Ngừng dùng' }]

const StatusForm = ({ row, onClose }: { row: CustomerStatus | null; onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<CustomerStatusInput>()
  const save = useMutation({
    mutationFn: (v: CustomerStatusInput) => crmApi.saveStatus(row?.id ?? null, v),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-statuses'] }); onClose() },
    onError: (e) => void message.error(errorText(e)),
  })
  return (
    <Modal open title={row ? 'Sửa trạng thái khách hàng' : 'Thêm trạng thái khách hàng'} okText="Lưu" cancelText="Đóng" onCancel={onClose}
      onOk={() => form.submit()} okButtonProps={{ loading: save.isPending }} destroyOnClose>
      <Form form={form} layout="vertical" onFinish={(v) => save.mutate(v)} data-testid="crm-status-form"
        initialValues={row ?? { code: '', name: '', color: 'blue', description: null, sortOrder: 0, isActive: true }}>
        <Form.Item name="code" label="Mã" rules={[{ required: true, message: 'Vui lòng nhập mã.' }, { pattern: /^[A-Za-z0-9_-]+$/, message: 'Chữ không dấu, số, - hoặc _.' }]}>
          <Input disabled={!!row} maxLength={30} />
        </Form.Item>
        <Form.Item name="name" label="Tên" rules={[{ required: true, message: 'Vui lòng nhập tên.' }]}><Input maxLength={100} /></Form.Item>
        <Form.Item name="color" label="Màu"><Select options={COLOR_OPTIONS} /></Form.Item>
        <Form.Item name="description" label="Mô tả"><Input.TextArea rows={2} maxLength={500} /></Form.Item>
        <Space>
          <Form.Item name="sortOrder" label="Thứ tự"><InputNumber /></Form.Item>
          <Form.Item name="isActive" label="Đang dùng" valuePropName="checked"><Switch /></Form.Item>
        </Space>
      </Form>
    </Modal>
  )
}

/** UC61: Mới, Tiềm năng, Thân thiết, Ngừng hoạt động… — CRM gán cho từng khách hàng. */
export const CustomerStatusesPage = ({ canManage }: { canManage: boolean }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [q, setQ] = useState('')
  const [active, setActive] = useState<string | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [editing, setEditing] = useState<CustomerStatus | null | undefined>(undefined)
  const list = useQuery({
    queryKey: ['crm-statuses', q, active, page, pageSize],
    queryFn: () => crmApi.statuses({ q, isActive: active === undefined ? undefined : active === 'true', page, pageSize }),
  })
  const remove = useMutation({
    mutationFn: (id: string) => crmApi.deleteStatus(id),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-statuses'] }) },
    onError: (e) => void message.error(errorText(e)),
  })
  return (
    <>
      <DataTable<CustomerStatus>
        header={{
          title: 'Trạng thái khách hàng',
          // UC61 (Phase 17 item 29, Q57): a status classifies; it grants or blocks nothing by itself
          description: 'Thuộc tính phân loại khách hàng: dùng để lọc danh sách, xuất Excel và chọn tập khách hàng cho chiến dịch — không tự khoá hay mở quyền gì',
          actions: canManage && <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing(null)}>Thêm trạng thái</Button>,
        }}
        search={{ value: q, onSearch: (v) => { setQ(v); setPage(1) }, placeholder: 'Tên hoặc mã', width: 240 }}
        filters={<Select allowClear placeholder="Tình trạng" style={{ width: 150 }} value={active} options={ACTIVE_OPTIONS}
          onChange={(v?: string) => { setActive(v); setPage(1) }} />}
        onReset={() => { setQ(''); setActive(undefined); setPage(1) }}
        rowKey="id" testId="crm-statuses"
        loading={list.isPending} fetching={list.isFetching && !list.isPending} error={list.error} dataSource={list.data?.items}
        emptyText="Chưa có trạng thái"
        paging={{ page, pageSize, total: list.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Mã', dataIndex: 'code' },
          { title: 'Tên', dataIndex: 'name', render: (v: string, r) => <Tag color={r.color === 'default' ? undefined : r.color}>{v}</Tag> },
          { title: 'Mô tả', dataIndex: 'description', render: (v: string | null) => v ?? '—' },
          { title: 'Số khách hàng', dataIndex: 'customerCount', align: 'right', render: (v: number) => formatNumber(v) },
          { title: 'Thứ tự', dataIndex: 'sortOrder', align: 'right' },
          { title: 'Đang dùng', dataIndex: 'isActive', render: (v: boolean) => (v ? 'Có' : 'Không') },
          ...(canManage ? [{
            title: '', key: 'actions', align: 'right' as const,
            render: (_: unknown, r: CustomerStatus) => (
              <Space>
                {/* UC61 / UC62 Xem chi tiết + Sửa: one form shows every field */}
                <Button size="small" onClick={() => setEditing(r)}>Xem / sửa</Button>
                <Popconfirm title={`Xoá trạng thái "${r.name}"?`} okText="Xoá" cancelText="Không" onConfirm={() => remove.mutateAsync(r.id).catch(() => undefined)}>
                  <Button size="small" danger>Xoá</Button>
                </Popconfirm>
              </Space>
            ),
          }] : []),
        ]}
      />
      {editing !== undefined && <StatusForm row={editing} onClose={() => setEditing(undefined)} />}
    </>
  )
}

const TierForm = ({ row, onClose }: { row: CustomerTier | null; onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<CustomerTierInput>()
  const save = useMutation({
    mutationFn: (v: CustomerTierInput) => crmApi.saveTier(row?.id ?? null, { ...v, iconUrl: v.iconUrl || null }),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-tiers'] }); onClose() },
    onError: (e) => void message.error(errorText(e)),
  })
  return (
    <Modal open title={row ? 'Sửa hạng khách hàng' : 'Thêm hạng khách hàng'} okText="Lưu" cancelText="Đóng" onCancel={onClose}
      onOk={() => form.submit()} okButtonProps={{ loading: save.isPending }} destroyOnClose>
      <Form form={form} layout="vertical" onFinish={(v) => save.mutate(v)} data-testid="crm-tier-form"
        initialValues={row ?? { code: '', name: '', minSpend: 0, minOrders: 1, benefits: null, iconUrl: null, color: 'gold', sortOrder: 0, isActive: true }}>
        <Form.Item name="code" label="Mã" rules={[{ required: true, message: 'Vui lòng nhập mã.' }, { pattern: /^[A-Za-z0-9_-]+$/, message: 'Chữ không dấu, số, - hoặc _.' }]}>
          <Input disabled={!!row} maxLength={30} />
        </Form.Item>
        <Form.Item name="name" label="Tên hạng" rules={[{ required: true, message: 'Vui lòng nhập tên hạng.' }]}><Input maxLength={100} /></Form.Item>
        <Space wrap>
          <Form.Item name="minSpend" label="Chi tiêu tối thiểu (đ)" rules={[{ required: true, message: 'Nhập số tiền.' }]}>
            <InputNumber min={0} step={100000} style={{ width: 200 }} />
          </Form.Item>
          <Form.Item name="minOrders" label="Số đơn hoàn thành tối thiểu" rules={[{ required: true, message: 'Nhập số đơn.' }]}>
            <InputNumber min={0} style={{ width: 200 }} />
          </Form.Item>
        </Space>
        <Form.Item name="benefits" label="Quyền lợi"><Input.TextArea rows={3} maxLength={2000} /></Form.Item>
        <Form.Item name="iconUrl" label="Biểu tượng (đường dẫn ảnh)"><Input placeholder="https://…" maxLength={500} /></Form.Item>
        <Space>
          <Form.Item name="color" label="Màu"><Select style={{ width: 160 }} options={COLOR_OPTIONS} /></Form.Item>
          <Form.Item name="sortOrder" label="Thứ tự"><InputNumber /></Form.Item>
          <Form.Item name="isActive" label="Đang dùng" valuePropName="checked"><Switch /></Form.Item>
        </Space>
      </Form>
    </Modal>
  )
}

/** UC62: hạng theo chi tiêu và số đơn hoàn thành trong cửa sổ MEMBER.WINDOW_DAYS ngày; việc nền xếp hạng lại mỗi đêm. */
export const CustomerTiersPage = ({ canManage }: { canManage: boolean }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [editing, setEditing] = useState<CustomerTier | null | undefined>(undefined)
  const list = useQuery({ queryKey: ['crm-tiers', q, page, pageSize], queryFn: () => crmApi.tiers({ q, page, pageSize }) })
  const remove = useMutation({
    mutationFn: (id: string) => crmApi.deleteTier(id),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-tiers'] }) },
    onError: (e) => void message.error(errorText(e)),
  })
  const rank = useMutation({
    mutationFn: () => crmApi.rank(),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-tiers'] }) },
    onError: (e) => void message.error(errorText(e)),
  })
  return (
    <>
      <DataTable<CustomerTier>
        header={{
          title: 'Hạng khách hàng',
          description: 'Khách hàng đạt cả chi tiêu và số đơn tối thiểu thì vào hạng; hạng cao nhất đạt được sẽ áp dụng. Xếp hạng lại tự động mỗi đêm',
          actions: canManage && (
            <Space>
              <Button loading={rank.isPending} onClick={() => rank.mutate()}>Xếp hạng ngay</Button>
              <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing(null)}>Thêm hạng</Button>
            </Space>
          ),
        }}
        search={{ value: q, onSearch: (v) => { setQ(v); setPage(1) }, placeholder: 'Tên hoặc mã hạng', width: 240 }}
        onReset={() => { setQ(''); setPage(1) }}
        rowKey="id" testId="crm-tiers"
        loading={list.isPending} fetching={list.isFetching && !list.isPending} error={list.error} dataSource={list.data?.items}
        emptyText="Chưa có hạng"
        paging={{ page, pageSize, total: list.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          {
            title: 'Hạng', dataIndex: 'name',
            render: (v: string, r) => (
              <Space>
                {r.iconUrl && <img src={r.iconUrl} alt="" width={20} height={20} />}
                <Tag color={r.color === 'default' ? undefined : r.color}>{v}</Tag>
              </Space>
            ),
          },
          { title: 'Mã', dataIndex: 'code' },
          { title: 'Chi tiêu tối thiểu', dataIndex: 'minSpend', align: 'right', render: (v: number) => formatPrice(v) },
          { title: 'Đơn tối thiểu', dataIndex: 'minOrders', align: 'right' },
          { title: 'Quyền lợi', dataIndex: 'benefits', render: (v: string | null) => v ?? '—' },
          { title: 'Số khách hàng', dataIndex: 'customerCount', align: 'right', render: (v: number) => formatNumber(v) },
          { title: 'Voucher theo hạng', dataIndex: 'voucherCount', align: 'right', render: (v: number) => formatNumber(v ?? 0) },
          { title: 'Đang dùng', dataIndex: 'isActive', render: (v: boolean) => (v ? 'Có' : 'Không') },
          ...(canManage ? [{
            title: '', key: 'actions', align: 'right' as const,
            render: (_: unknown, r: CustomerTier) => (
              <Space>
                {/* UC61 / UC62 Xem chi tiết + Sửa: one form shows every field */}
                <Button size="small" onClick={() => setEditing(r)}>Xem / sửa</Button>
                <Popconfirm title={`Xoá hạng "${r.name}"? Khách hàng của hạng này sẽ được xếp lại.`} okText="Xoá" cancelText="Không"
                  onConfirm={() => remove.mutateAsync(r.id).catch(() => undefined)}>
                  <Button size="small" danger>Xoá</Button>
                </Popconfirm>
              </Space>
            ),
          }] : []),
        ]}
      />
      {editing !== undefined && <TierForm row={editing} onClose={() => setEditing(undefined)} />}
    </>
  )
}
