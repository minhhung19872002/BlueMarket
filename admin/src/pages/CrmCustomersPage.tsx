import { useState } from 'react'
import {
  Alert, App, Button, Descriptions, Drawer, Form, Input, InputNumber, Modal, Select, Space, Statistic, Table, Tabs, Tag, Upload,
} from 'antd'
import { PlusOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import {
  CUSTOMER_SORT_LABEL, crmApi, type CustomerFilter, type CustomerImportResult, type CustomerInput, type CustomerRow, type CustomerSort,
} from '../api/crm'
import { membersApi } from '../api/members'
import { saveBlob } from '../api/platform'
import { formatDate, formatDateTime } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'
import { ORDER_STATUS } from '../lib/status'
import DataTable from '../components/DataTable'
import StatusTag from '../components/StatusTag'

// UC60 danh sách khách hàng: lọc theo hạng / trạng thái / đơn vị công đoàn / chi tiêu, hồ sơ 360°, lịch sử mua, voucher đã dùng, import

const errorText = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không thực hiện được.')
const colorOf = (c: string | null) => (c && c !== 'default' ? c : undefined)
const ACCOUNT_LABEL: Record<CustomerRow['accountStatus'], string> = {
  Active: 'Hoạt động', Locked: 'Đã khoá', Deleted: 'Đã xoá', PendingActivation: 'Chờ kích hoạt',
}
const SOURCE_LABEL = { Market: 'Tự đăng ký trên sàn', Manual: 'CRM thêm', Imported: 'Nhập từ Excel' } as const

const useLookups = () => {
  const statuses = useQuery({ queryKey: ['crm-statuses', 'all'], queryFn: () => crmApi.statuses({ page: 1, pageSize: 100 }), staleTime: 60_000 })
  const tiers = useQuery({ queryKey: ['crm-tiers', 'all'], queryFn: () => crmApi.tiers({ page: 1, pageSize: 100 }), staleTime: 60_000 })
  return {
    statusOptions: (statuses.data?.items ?? []).filter((s) => s.isActive).map((s) => ({ value: s.id, label: s.name })),
    tierOptions: (tiers.data?.items ?? []).map((t) => ({ value: t.id, label: t.name })),
  }
}

const CustomerDrawer = ({ userId, canManage, onClose }: { userId: string; canManage: boolean; onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const { statusOptions } = useLookups()
  const [ordersPage, setOrdersPage] = useState(1)
  const [vouchersPage, setVouchersPage] = useState(1)
  const detail = useQuery({ queryKey: ['crm-customer', userId], queryFn: () => crmApi.customer(userId) })
  const orders = useQuery({ queryKey: ['crm-customer-orders', userId, ordersPage], queryFn: () => crmApi.orders(userId, ordersPage) })
  const vouchers = useQuery({ queryKey: ['crm-customer-vouchers', userId, vouchersPage], queryFn: () => crmApi.vouchers(userId, vouchersPage) })
  const [form] = Form.useForm<{ statusId: string | null; note: string | null; tags: string[] }>()
  const save = useMutation({
    mutationFn: (v: { statusId: string | null; note: string | null; tags: string[] }) =>
      crmApi.updateCustomer(userId, { statusId: v.statusId ?? null, note: v.note || null, tags: v.tags ?? [] }),
    onSuccess: (r) => {
      void message.success(r.message)
      void queryClient.invalidateQueries({ queryKey: ['crm-customer', userId] })
      void queryClient.invalidateQueries({ queryKey: ['crm-customers'] })
    },
    onError: (e) => void message.error(errorText(e)),
  })
  const d = detail.data

  return (
    <Drawer open width={860} title={d ? `Khách hàng: ${d.fullName}` : 'Khách hàng'} onClose={onClose} data-testid="crm-customer-drawer">
      {detail.error && <Alert type="error" showIcon message={errorText(detail.error)} />}
      {d && (
        <Tabs items={[
          {
            key: 'profile', label: 'Hồ sơ 360°',
            children: (
              <>
                <Space size="large" wrap style={{ marginBottom: 16 }}>
                  <Statistic title="Chi tiêu (cửa sổ xếp hạng)" value={formatPrice(d.totalSpend)} />
                  <Statistic title="Tổng chi tiêu" value={formatPrice(d.lifetimeSpend)} />
                  <Statistic title="Đơn hoàn thành" value={formatNumber(d.lifetimeOrders)} />
                  <Statistic title="Đơn đã huỷ" value={formatNumber(d.cancelledOrders)} />
                  <Statistic title="Lượt dùng voucher" value={formatNumber(d.voucherUses)} />
                  <Statistic title="Tiết kiệm nhờ voucher" value={formatPrice(d.voucherSaved)} />
                </Space>
                <Descriptions bordered size="small" column={2}>
                  <Descriptions.Item label="Số điện thoại">{d.phone ?? '—'}</Descriptions.Item>
                  <Descriptions.Item label="Email">{d.email ?? '—'}</Descriptions.Item>
                  <Descriptions.Item label="Mã đoàn viên">{d.memberCode ?? '—'}</Descriptions.Item>
                  <Descriptions.Item label="Công đoàn cơ sở">{d.unionName ?? '—'}</Descriptions.Item>
                  <Descriptions.Item label="Ngày sinh">{d.dateOfBirth ? formatDate(d.dateOfBirth) : '—'}</Descriptions.Item>
                  <Descriptions.Item label="Cán bộ công đoàn">{d.isUnionOfficer ? 'Có' : 'Không'}</Descriptions.Item>
                  <Descriptions.Item label="Tài khoản">{ACCOUNT_LABEL[d.accountStatus]}</Descriptions.Item>
                  <Descriptions.Item label="Nguồn">{SOURCE_LABEL[d.source]}</Descriptions.Item>
                  <Descriptions.Item label="Tạo lúc">{formatDateTime(d.createdAt)}</Descriptions.Item>
                  <Descriptions.Item label="Đăng nhập gần nhất">{d.lastLoginAt ? formatDateTime(d.lastLoginAt) : '—'}</Descriptions.Item>
                  <Descriptions.Item label="Hạng">{d.tierName ? <Tag>{d.tierName}</Tag> : 'Chưa xếp hạng'}{d.tierSince && ` từ ${formatDate(d.tierSince)}`}</Descriptions.Item>
                  <Descriptions.Item label="Xếp hạng lúc">{d.rankedAt ? formatDateTime(d.rankedAt) : '—'}</Descriptions.Item>
                  <Descriptions.Item label="Phiếu quà tặng Công đoàn">{formatNumber(d.giftVouchers)} phiếu, còn {formatPrice(d.giftBalance)}</Descriptions.Item>
                  <Descriptions.Item label="Yêu thích / theo dõi shop">{formatNumber(d.wishlist)} / {formatNumber(d.followedShops)}</Descriptions.Item>
                </Descriptions>
                <Form form={form} layout="vertical" style={{ marginTop: 16 }} disabled={!canManage} onFinish={(v) => save.mutate(v)}
                  initialValues={{ statusId: d.statusId, note: d.note, tags: d.tags }} key={`${d.statusId}-${d.note}-${d.tags.join(',')}`}>
                  <Space wrap align="start">
                    <Form.Item name="statusId" label="Trạng thái CRM"><Select allowClear style={{ width: 220 }} options={statusOptions} placeholder="Chưa gán" /></Form.Item>
                    <Form.Item name="tags" label="Thẻ"><Select mode="tags" style={{ width: 360, maxWidth: '100%' }} tokenSeparators={[',']} /></Form.Item>
                  </Space>
                  <Form.Item name="note" label="Ghi chú"><Input.TextArea rows={3} maxLength={2000} /></Form.Item>
                  {canManage && <Button type="primary" htmlType="submit" loading={save.isPending}>Lưu</Button>}
                </Form>
              </>
            ),
          },
          {
            key: 'orders', label: 'Lịch sử mua hàng',
            children: (
              <Table scroll={{ x: 'max-content' }} rowKey="id" size="small" loading={orders.isFetching} dataSource={orders.data?.items}
                locale={{ emptyText: orders.error ? errorText(orders.error) : 'Chưa có đơn hàng' }}
                pagination={{ current: ordersPage, pageSize: 10, total: orders.data?.totalCount, onChange: setOrdersPage }}
                columns={[
                  { title: 'Mã đơn', dataIndex: 'code' },
                  { title: 'Shop', dataIndex: 'shopName' },
                  { title: 'Trạng thái', dataIndex: 'status', render: (v: string) => <StatusTag map={ORDER_STATUS} value={v} /> },
                  { title: 'Tổng tiền', dataIndex: 'grandTotal', align: 'right', render: (v: number) => formatPrice(v) },
                  { title: 'Đặt lúc', dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
                ]} />
            ),
          },
          {
            key: 'vouchers', label: 'Voucher đã dùng',
            children: (
              <Table scroll={{ x: 'max-content' }} rowKey={(r) => `${r.voucherId}-${r.usedAt}`} size="small" loading={vouchers.isFetching} dataSource={vouchers.data?.items}
                locale={{ emptyText: vouchers.error ? errorText(vouchers.error) : 'Chưa dùng voucher nào' }}
                pagination={{ current: vouchersPage, pageSize: 10, total: vouchers.data?.totalCount, onChange: setVouchersPage }}
                columns={[
                  { title: 'Mã voucher', dataIndex: 'code' },
                  { title: 'Tên', dataIndex: 'name' },
                  { title: 'Đơn hàng', dataIndex: 'orderCode', render: (v: string | null) => v ?? '—' },
                  { title: 'Giảm', dataIndex: 'amount', align: 'right', render: (v: number) => formatPrice(v) },
                  { title: 'Dùng lúc', dataIndex: 'usedAt', render: (v: string) => formatDateTime(v) },
                  { title: '', dataIndex: 'reverted', render: (v: boolean) => (v ? <Tag>Đã hoàn lại</Tag> : null) },
                ]} />
            ),
          },
        ]} />
      )}
    </Drawer>
  )
}

const CreateCustomerModal = ({ onClose }: { onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const { statusOptions } = useLookups()
  const [form] = Form.useForm<CustomerInput>()
  const [unionKeyword, setUnionKeyword] = useState('')
  const unions = useQuery({
    queryKey: ['union-options', unionKeyword],
    queryFn: () => membersApi.unions({ keyword: unionKeyword, isActive: true, page: 1, pageSize: 30 }),
  })
  const create = useMutation({
    mutationFn: (v: CustomerInput) => crmApi.createCustomer({ ...v, email: v.email || null, note: v.note || null, tags: v.tags ?? [] }),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-customers'] }); onClose() },
    onError: (e) => void message.error(errorText(e)),
  })
  return (
    <Modal open title="Thêm khách hàng" okText="Thêm" cancelText="Đóng" onCancel={onClose} onOk={() => form.submit()}
      okButtonProps={{ loading: create.isPending }} destroyOnClose>
      <Alert type="info" showIcon style={{ marginBottom: 12 }}
        message="Tạo tài khoản đoàn viên chờ kích hoạt: khách hàng tự kích hoạt bằng mã SMS gửi tới số điện thoại này." />
      <Form form={form} layout="vertical" onFinish={(v) => create.mutate(v)} data-testid="crm-customer-form">
        <Form.Item name="fullName" label="Họ tên" rules={[{ required: true, message: 'Vui lòng nhập họ tên.' }]}><Input maxLength={100} /></Form.Item>
        <Form.Item name="phone" label="Số điện thoại" rules={[{ required: true, message: 'Vui lòng nhập số điện thoại.' }, { pattern: /^(\+84|84|0)[35789]\d{8}$/, message: 'Số di động không hợp lệ.' }]}>
          <Input maxLength={15} />
        </Form.Item>
        <Form.Item name="email" label="Email" rules={[{ type: 'email', message: 'Email không hợp lệ.' }]}><Input maxLength={200} /></Form.Item>
        <Form.Item name="unionOrganizationId" label="Công đoàn cơ sở">
          <Select allowClear showSearch filterOption={false} onSearch={setUnionKeyword} loading={unions.isFetching}
            options={(unions.data?.items ?? []).map((u) => ({ value: u.id, label: u.name }))} />
        </Form.Item>
        <Form.Item name="statusId" label="Trạng thái CRM"><Select allowClear options={statusOptions} /></Form.Item>
        <Form.Item name="tags" label="Thẻ"><Select mode="tags" tokenSeparators={[',']} /></Form.Item>
        <Form.Item name="note" label="Ghi chú"><Input.TextArea rows={2} maxLength={2000} /></Form.Item>
      </Form>
    </Modal>
  )
}

const ImportModal = ({ onClose }: { onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [result, setResult] = useState<CustomerImportResult | null>(null)
  const run = useMutation({
    mutationFn: (file: File) => crmApi.importCustomers(file),
    onSuccess: (r) => { setResult(r.data); void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['crm-customers'] }) },
    onError: (e) => void message.error(errorText(e)),
  })
  const template = useMutation({
    mutationFn: async () => saveBlob(await crmApi.template(), 'mau-khach-hang.xlsx'),
    onError: (e) => void message.error(errorText(e)),
  })
  return (
    <Modal open title="Nhập khách hàng từ Excel" footer={<Button onClick={onClose}>Đóng</Button>} onCancel={onClose} width={720}>
      <Space direction="vertical" style={{ width: '100%' }}>
        <Space>
          <Button loading={template.isPending} onClick={() => template.mutate()}>Tải tệp mẫu</Button>
          <Upload accept=".xlsx" maxCount={1} showUploadList={false} beforeUpload={(f) => { run.mutate(f); return false }}>
            <Button type="primary" icon={<UploadOutlined aria-hidden />} loading={run.isPending}>Chọn tệp và nhập</Button>
          </Upload>
        </Space>
        {result && (
          <>
            <Alert type={result.errors.length ? 'warning' : 'success'} showIcon
              message={`${formatNumber(result.total)} dòng: thêm ${formatNumber(result.created)}, cập nhật ${formatNumber(result.updated)}, lỗi ${formatNumber(new Set(result.errors.map((e) => e.row)).size)}`} />
            {result.errors.length > 0 && (
              <Table scroll={{ x: 'max-content' }} rowKey={(e) => `${e.row}-${e.column}`} size="small" dataSource={result.errors} pagination={{ pageSize: 10 }}
                columns={[{ title: 'Dòng', dataIndex: 'row' }, { title: 'Cột', dataIndex: 'column' }, { title: 'Lỗi', dataIndex: 'message' }]} />
            )}
          </>
        )}
      </Space>
    </Modal>
  )
}

const CrmCustomersPage = ({ canManage }: { canManage: boolean }) => {
  const { message } = App.useApp()
  const { statusOptions, tierOptions } = useLookups()
  const [filter, setFilter] = useState<CustomerFilter>({ sort: 'Newest' })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [open, setOpen] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  const [importing, setImporting] = useState(false)
  const list = useQuery({ queryKey: ['crm-customers', filter, page, pageSize], queryFn: () => crmApi.customers({ ...filter, page, pageSize }) })
  const set = (changes: Partial<CustomerFilter>) => { setFilter((f) => ({ ...f, ...changes })); setPage(1) }
  const exportFile = useMutation({
    mutationFn: async () => saveBlob(await crmApi.exportCustomers(filter), 'khach-hang.xlsx'),
    onError: (e) => void message.error(errorText(e)),
  })

  return (
    <>
      <DataTable<CustomerRow>
        header={{
          title: 'Khách hàng', description: 'Đoàn viên mua hàng trên sàn: trạng thái, hạng, chi tiêu; mở một khách hàng để xem hồ sơ 360°',
          actions: (
            <Space>
              <Button loading={exportFile.isPending} onClick={() => exportFile.mutate()}>Xuất Excel</Button>
              {canManage && <Button onClick={() => setImporting(true)}>Nhập Excel</Button>}
              {canManage && <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setCreating(true)}>Thêm khách hàng</Button>}
            </Space>
          ),
        }}
        search={{ value: filter.q ?? '', onSearch: (v) => set({ q: v }), placeholder: 'Họ tên, số điện thoại, email, mã đoàn viên', width: 300, testId: 'crm-search' }}
        filters={(
          <Space wrap>
            <Select allowClear placeholder="Trạng thái" style={{ width: 160 }} value={filter.statusId} options={statusOptions}
              onChange={(v?: string) => set({ statusId: v })} />
            <Select allowClear placeholder="Hạng" style={{ width: 150 }} value={filter.tierId} options={tierOptions} onChange={(v?: string) => set({ tierId: v })} />
            <InputNumber placeholder="Chi tiêu từ" min={0} step={100000} style={{ width: 140 }} value={filter.minSpend}
              onChange={(v) => set({ minSpend: v ?? undefined })} />
            <InputNumber placeholder="đến" min={0} step={100000} style={{ width: 140 }} value={filter.maxSpend}
              onChange={(v) => set({ maxSpend: v ?? undefined })} />
            <Select style={{ width: 170 }} value={filter.sort} onChange={(v: CustomerSort) => set({ sort: v })}
              options={Object.entries(CUSTOMER_SORT_LABEL).map(([value, label]) => ({ value, label }))} />
          </Space>
        )}
        onReset={() => { setFilter({ sort: 'Newest' }); setPage(1) }}
        rowKey="userId" testId="crm-customers"
        loading={list.isPending} fetching={list.isFetching && !list.isPending} error={list.error} dataSource={list.data?.items}
        emptyText="Không có khách hàng phù hợp"
        paging={{ page, pageSize, total: list.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Họ tên', dataIndex: 'fullName', render: (v: string, r) => <a onClick={() => setOpen(r.userId)}>{v}</a> },
          { title: 'Số điện thoại', dataIndex: 'phoneMasked', render: (v: string | null) => v ?? '—' },
          { title: 'Công đoàn cơ sở', dataIndex: 'unionName', render: (v: string | null) => v ?? '—' },
          { title: 'Trạng thái', dataIndex: 'statusName', render: (v: string | null, r) => (v ? <Tag color={colorOf(r.statusColor)}>{v}</Tag> : '—') },
          { title: 'Hạng', dataIndex: 'tierName', render: (v: string | null, r) => (v ? <Tag color={colorOf(r.tierColor)}>{v}</Tag> : '—') },
          { title: 'Chi tiêu', dataIndex: 'totalSpend', align: 'right', render: (v: number) => formatPrice(v) },
          { title: 'Số đơn', dataIndex: 'orderCount', align: 'right', render: (v: number) => formatNumber(v) },
          { title: 'Mua gần nhất', dataIndex: 'lastOrderAt', render: (v: string | null) => (v ? formatDate(v) : '—') },
          { title: 'Tài khoản', dataIndex: 'accountStatus', render: (v: CustomerRow['accountStatus']) => ACCOUNT_LABEL[v] },
          { title: '', key: 'open', align: 'right', render: (_, r) => <Button size="small" onClick={() => setOpen(r.userId)}>Xem</Button> },
        ]}
      />
      {open && <CustomerDrawer userId={open} canManage={canManage} onClose={() => setOpen(null)} />}
      {creating && <CreateCustomerModal onClose={() => setCreating(false)} />}
      {importing && <ImportModal onClose={() => setImporting(false)} />}
    </>
  )
}

export default CrmCustomersPage
