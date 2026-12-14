import { useState } from 'react'
import { App, Button, DatePicker, Drawer, Form, Input, InputNumber, Modal, Select, Space, Switch, Table, Tag } from 'antd'
import { CopyOutlined, DeleteOutlined, EditOutlined, PlayCircleOutlined, PlusOutlined, StopOutlined, TeamOutlined } from '@ant-design/icons'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import {
  VOUCHER_STATE_FILTER, promoApi, type PlatformVoucher, type VoucherAudience, type VoucherChannel, type VoucherStateFilter, type VoucherType,
} from '../api/promo'
import { crmApi } from '../api/crm'
import { membersApi } from '../api/members'
import { catalogApi } from '../api/catalog'
import CategoryPicker from '../components/CategoryPicker'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'
import { SCHEDULE_STATE } from '../lib/status'
import DataTable from '../components/DataTable'
import RowActions from '../components/RowActions'
import StatusTag from '../components/StatusTag'

const vnd = formatPrice

const TYPES: { value: VoucherType; label: string }[] = [
  { value: 'Amount', label: 'Giảm tiền' },
  { value: 'Percent', label: 'Giảm % (có trần)' },
  { value: 'FreeShipping', label: 'Miễn phí vận chuyển' },
  { value: 'CoinCashback', label: 'Hoàn xu (% có trần)' },
]

// Platform vouchers cannot target one shop's followers; member tiers are the tier vouchers of spec VIII (L136)
const AUDIENCES: { value: VoucherAudience; label: string }[] = [
  { value: 'Everyone', label: 'Mọi người dùng' },
  { value: 'NewBuyer', label: 'Chỉ khách mới' },
  { value: 'RepeatBuyer', label: 'Khách mua lại (đã có đơn hoàn thành)' },
  { value: 'MemberGold', label: 'Thành viên Vàng trở lên' },
  { value: 'MemberDiamond', label: 'Thành viên Kim cương' },
]

const CHANNELS: { value: VoucherChannel; label: string }[] = [
  { value: 'All', label: 'Website và ứng dụng' },
  { value: 'Web', label: 'Chỉ website' },
  { value: 'App', label: 'Chỉ ứng dụng di động' },
]

/** Products the voucher is limited to (searched among the products on sale). */
const ProductPicker = ({ value, onChange }: { value?: string[]; onChange?: (ids: string[]) => void }) => {
  const [search, setSearch] = useState('')
  const found = useQuery({
    queryKey: ['voucher-products', search],
    queryFn: () => catalogApi.reviewQueue({ status: 'Active', q: search || undefined, page: 1, pageSize: 20 }),
  })
  const [names, setNames] = useState<Record<string, string>>({})
  const options = (found.data?.items ?? []).map((p) => ({ value: p.id, label: `${p.name} — ${p.shopName}` }))
  return (
    <Select
      mode="multiple"
      value={value ?? []}
      onChange={(ids: string[]) => {
        setNames((n) => ({ ...n, ...Object.fromEntries(options.filter((o) => ids.includes(o.value)).map((o) => [o.value, o.label])) }))
        onChange?.(ids)
      }}
      options={[...options, ...(value ?? []).filter((id) => !options.some((o) => o.value === id)).map((id) => ({ value: id, label: names[id] ?? id }))]}
      showSearch
      filterOption={false}
      onSearch={setSearch}
      loading={found.isFetching}
      allowClear
      placeholder="Mọi sản phẩm"
      data-testid="voucher-products"
    />
  )
}

const describe = (v: PlatformVoucher) =>
  v.type === 'Amount' ? `Giảm ${vnd(v.discountValue)}`
    : v.type === 'FreeShipping' ? `Freeship tối đa ${vnd(v.maxDiscount ?? 0)}`
    : `${v.type === 'Percent' ? 'Giảm' : 'Hoàn xu'} ${v.discountPercentBp / 100}% tối đa ${vnd(v.maxDiscount ?? 0)}`

interface FormValues {
  code: string
  name: string
  type: VoucherType
  discountValue?: number
  percent?: number
  maxDiscount?: number
  minOrder: number
  period: [Dayjs, Dayjs]
  totalQuota?: number
  perUserLimit: number
  isPublic: boolean
  audience: VoucherAudience
  channel: VoucherChannel
  categoryIds: string[]
  productIds: string[]
  xtraOnly: boolean
  targetUnionIds: string[]
  targetProvinceCodes: string[]
  targetTierIds: string[]
}

/** UC58 đối tượng: đơn vị công đoàn (tìm theo tên). */
const UnionPicker = ({ value, onChange }: { value?: string[]; onChange?: (ids: string[]) => void }) => {
  const [keyword, setKeyword] = useState('')
  const [names, setNames] = useState<Record<string, string>>({})
  const found = useQuery({ queryKey: ['voucher-unions', keyword], queryFn: () => membersApi.unions({ keyword, isActive: true, page: 1, pageSize: 30 }) })
  const options = (found.data?.items ?? []).map((u) => ({ value: u.id, label: u.name }))
  return (
    <Select mode="multiple" allowClear showSearch filterOption={false} onSearch={setKeyword} loading={found.isFetching} placeholder="Mọi đơn vị"
      value={value ?? []} data-testid="voucher-unions"
      onChange={(ids: string[]) => {
        setNames((n) => ({ ...n, ...Object.fromEntries(options.filter((o) => ids.includes(o.value)).map((o) => [o.value, o.label])) }))
        onChange?.(ids)
      }}
      options={[...options, ...(value ?? []).filter((id) => !options.some((o) => o.value === id)).map((id) => ({ value: id, label: names[id] ?? id }))]} />
  )
}

/** UC58 Xem chi tiết người dùng đã sử dụng voucher. */
const VoucherUsages = ({ voucher, onClose }: { voucher: PlatformVoucher; onClose: () => void }) => {
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const list = useQuery({ queryKey: ['voucher-usages', voucher.id, q, page], queryFn: () => promoApi.usages(voucher.id, q, page) })
  return (
    <Drawer open width={760} title={`Người dùng đã sử dụng ${voucher.code}`} onClose={onClose}>
      <Input.Search allowClear placeholder="Họ tên hoặc số điện thoại" style={{ width: 280, marginBottom: 12 }} onSearch={(v) => { setQ(v); setPage(1) }} />
      <Table scroll={{ x: 'max-content' }} rowKey="id" size="small" loading={list.isFetching} dataSource={list.data?.items}
        locale={{ emptyText: list.error ? 'Không tải được danh sách.' : 'Chưa có ai dùng mã này' }}
        pagination={{ current: page, pageSize: 10, total: list.data?.totalCount, onChange: setPage }}
        columns={[
          { title: 'Người dùng', dataIndex: 'fullName' },
          { title: 'Số điện thoại', dataIndex: 'phoneMasked', render: (v: string | null) => v ?? '—' },
          { title: 'Đơn hàng', dataIndex: 'orderCode', render: (v: string | null) => v ?? '—' },
          { title: 'Giảm', dataIndex: 'amount', align: 'right', render: (v: number) => formatPrice(v) },
          { title: 'Dùng lúc', dataIndex: 'usedAt', render: (v: string) => formatDateTime(v) },
          { title: '', dataIndex: 'reverted', render: (v: boolean) => (v ? <Tag>Đã hoàn lượt</Tag> : null) },
        ]} />
    </Drawer>
  )
}

const EMPTY_FORM: Partial<FormValues> = {
  code: '', name: '', type: 'Amount', minOrder: 0, perUserLimit: 1, isPublic: true, audience: 'Everyone', channel: 'All', categoryIds: [],
  productIds: [], xtraOnly: false, targetUnionIds: [], targetProvinceCodes: [], targetTierIds: [],
  discountValue: undefined, percent: undefined, maxDiscount: undefined, totalQuota: undefined,
}

const toForm = (v: PlatformVoucher): FormValues => ({
  code: v.code, name: v.name, type: v.type, discountValue: v.discountValue || undefined,
  percent: v.discountPercentBp ? v.discountPercentBp / 100 : undefined, maxDiscount: v.maxDiscount ?? undefined, minOrder: v.minOrder,
  period: [dayjs(v.startAt), dayjs(v.endAt)], totalQuota: v.totalQuota ?? undefined, perUserLimit: v.perUserLimit, isPublic: v.isPublic,
  audience: v.audience as VoucherAudience, channel: v.channel, categoryIds: v.categoryIds, productIds: v.productIds, xtraOnly: v.xtraOnly,
  targetUnionIds: v.targetUnionIds ?? [], targetProvinceCodes: v.targetProvinceCodes ?? [], targetTierIds: v.targetTierIds ?? [],
})

/** Voucher của sàn — sàn chịu phần giảm (spec 3.6). */
const VouchersPage = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [state, setState] = useState<VoucherStateFilter | undefined>()
  const [typeFilter, setTypeFilter] = useState<VoucherType | undefined>()
  const [open, setOpen] = useState(false)
  const [editing, setEditing] = useState<PlatformVoucher | null>(null)
  const [usagesOf, setUsagesOf] = useState<PlatformVoucher | null>(null)
  const [form] = Form.useForm<FormValues>()
  const list = useQuery({
    queryKey: ['admin-vouchers', q, page, state, typeFilter],
    queryFn: () => promoApi.vouchers(q, page, 20, state, typeFilter),
    placeholderData: keepPreviousData,
  })
  const provinces = useQuery({ queryKey: ['provinces'], queryFn: promoApi.provinces, staleTime: 3_600_000 })
  const tiers = useQuery({ queryKey: ['crm-tiers', 'all'], queryFn: () => crmApi.tiers({ page: 1, pageSize: 100 }), staleTime: 60_000 })
  const openForm = (v: PlatformVoucher | null) => {
    setEditing(v)
    form.setFieldsValue(v ? toForm(v) : { ...EMPTY_FORM, period: [dayjs(), dayjs().add(30, 'day')] })
    setOpen(true)
  }
  const copyCode = (c: string) => navigator.clipboard.writeText(c).then(() => message.success(`Đã sao chép ${c}`), () => message.error('Không sao chép được.'))

  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['admin-vouchers'] })
  const save = useMutation({
    mutationFn: (body: Parameters<typeof promoApi.createVoucher>[0]) => (editing ? promoApi.updateVoucher(editing.id, body) : promoApi.createVoucher(body)),
    onSuccess: (r) => {
      message.success(r.message)
      setOpen(false)
      form.resetFields()
      refresh()
    },
    onError: (e) => message.error(e instanceof ApiError ? e.message : 'Không lưu được voucher.'),
  })
  const stop = useMutation({
    mutationFn: promoApi.stopVoucher,
    onSuccess: (r) => {
      message.success(r.message)
      refresh()
    },
    onError: (e) => message.error(e instanceof ApiError ? e.message : 'Không dừng được voucher.'),
  })
  const resume = useMutation({
    mutationFn: promoApi.resumeVoucher,
    onSuccess: (r) => { message.success(r.message); refresh() },
    onError: (e) => message.error(e instanceof ApiError ? e.message : 'Không bật lại được voucher.'),
  })
  const remove = useMutation({
    mutationFn: promoApi.deleteVoucher,
    onSuccess: (r) => { message.success(r.message); refresh() },
    onError: (e) => message.error(e instanceof ApiError ? e.message : 'Không xoá được voucher.'),
  })

  const submit = (v: FormValues) =>
    save.mutate({
      code: v.code.trim().toUpperCase(),
      name: v.name.trim(),
      type: v.type,
      discountValue: v.type === 'Amount' ? v.discountValue ?? 0 : 0,
      discountPercentBp: v.type === 'Percent' || v.type === 'CoinCashback' ? Math.round((v.percent ?? 0) * 100) : 0,
      maxDiscount: v.type === 'Amount' ? null : v.maxDiscount ?? null,
      minOrder: v.minOrder ?? 0,
      audience: v.audience,
      categoryIds: v.categoryIds ?? [],
      productIds: v.productIds ?? [],
      startAt: v.period[0].toISOString(),
      endAt: v.period[1].toISOString(),
      totalQuota: v.totalQuota ?? null,
      perUserLimit: v.perUserLimit,
      isPublic: v.isPublic,
      channel: v.channel,
      xtraOnly: v.xtraOnly,
      targetUnionIds: v.targetUnionIds ?? [],
      targetProvinceCodes: v.targetProvinceCodes ?? [],
      targetTierIds: v.targetTierIds ?? [],
    })

  return (
    <>
      <DataTable<PlatformVoucher>
        header={{
          title: 'Voucher của sàn',
          description: 'Mã giảm giá do sàn phát hành và chịu chi phí; áp theo hạng thành viên, kênh, ngành hàng, sản phẩm',
          actions: <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => openForm(null)}>Tạo voucher</Button>,
        }}
        search={{ value: q, onSearch: (v) => { setQ(v); setPage(1) }, placeholder: 'Tìm mã / tên', width: 260 }}
        filters={(
          <Space>
            <Select allowClear placeholder="Trạng thái" style={{ width: 150 }} value={state} data-testid="voucher-state-filter"
              options={Object.entries(VOUCHER_STATE_FILTER).map(([value, label]) => ({ value, label }))}
              onChange={(v?: VoucherStateFilter) => { setState(v); setPage(1) }} />
            <Select allowClear placeholder="Loại" style={{ width: 180 }} value={typeFilter} options={TYPES}
              onChange={(v?: VoucherType) => { setTypeFilter(v); setPage(1) }} />
          </Space>
        )}
        onReset={() => { setQ(''); setState(undefined); setTypeFilter(undefined); setPage(1) }}
        rowKey="id"
        loading={list.isPending}
        fetching={list.isFetching && !list.isPending}
        error={list.error}
        dataSource={list.data?.items ?? []}
        emptyText="Chưa có voucher nào"
        paging={{ page, pageSize: 20, total: list.data?.totalCount, onChange: setPage }}
        columns={[
          { title: 'Mã', dataIndex: 'code', render: (c: string, v) => <><span className="cell-main">{c}</span><span className="cell-sub">{v.name}</span></> },
          { title: 'Ưu đãi', render: (_, v) => <><span>{describe(v)}</span><span className="cell-sub">Đơn từ {vnd(v.minOrder)}</span></> },
          { title: 'Thời gian', render: (_, v) => <><span className="cell-nowrap">{formatDateTime(v.startAt)}</span><span className="cell-sub">đến {formatDateTime(v.endAt)}</span></> },
          { title: 'Đã dùng', align: 'right', render: (_, v) => <span className="cell-nowrap">{formatNumber(v.usedCount)}{v.totalQuota ? ` / ${formatNumber(v.totalQuota)}` : ''}</span> },
          { title: 'Trạng thái', dataIndex: 'state', render: (s: string) => <StatusTag map={SCHEDULE_STATE} value={s} /> },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, v) => (
              <RowActions name={v.code}
                primary={<Button size="small" icon={<CopyOutlined aria-hidden />} onClick={() => copyCode(v.code)}>Sao chép mã</Button>}
                items={[
                  { key: 'edit', icon: <EditOutlined aria-hidden />, label: 'Xem / sửa', onClick: () => openForm(v) },
                  { key: 'usages', icon: <TeamOutlined aria-hidden />, label: 'Người đã dùng', onClick: () => setUsagesOf(v) },
                  {
                    key: 'resume', icon: <PlayCircleOutlined aria-hidden />, label: 'Bật lại', hidden: v.isActive,
                    onClick: () => resume.mutateAsync(v.id).catch(() => undefined),
                  },
                  {
                    key: 'delete', icon: <DeleteOutlined aria-hidden />, label: 'Xoá voucher', danger: true, hidden: v.usedCount > 0,
                    confirm: { title: `Xoá voucher ${v.code}?`, content: 'Mã bị gỡ khỏi kho voucher của người dùng đã lưu.', okText: 'Xoá' },
                    onClick: () => remove.mutateAsync(v.id).catch(() => undefined),
                  },
                  {
                    key: 'stop', icon: <StopOutlined aria-hidden />, label: 'Dừng voucher', danger: true, hidden: !(v.isActive && v.state !== 'Đã kết thúc'),
                    confirm: { title: `Dừng voucher ${v.code}?`, content: 'Người dùng không áp được mã này nữa; đơn đã dùng mã không bị ảnh hưởng.', okText: 'Dừng' },
                    onClick: () => stop.mutateAsync(v.id).catch(() => undefined),
                  },
                ]} />
            ),
          },
        ]}
      />
      {usagesOf && <VoucherUsages voucher={usagesOf} onClose={() => setUsagesOf(null)} />}
      <Modal title={editing ? `Sửa voucher ${editing.code}` : 'Tạo voucher của sàn'} open={open} onCancel={() => setOpen(false)} onOk={() => form.submit()} okText="Lưu" confirmLoading={save.isPending} destroyOnClose>
        <Form<FormValues> form={form} layout="vertical" onFinish={submit}
          initialValues={{ ...EMPTY_FORM, period: [dayjs(), dayjs().add(30, 'day')] }}>
          {editing && editing.usedCount > 0 && (
            <p className="cell-sub">Mã đã có {formatNumber(editing.usedCount)} lượt dùng: không sửa được loại, giá trị giảm, mức tối đa và đơn tối thiểu.</p>
          )}
          <Form.Item name="code" label="Mã" rules={[{ required: true, message: 'Vui lòng nhập mã.' }, { pattern: /^[A-Za-z0-9]{3,20}$/, message: '3–20 chữ cái hoặc số.' }]}>
            <Input disabled={!!editing} />
          </Form.Item>
          <Form.Item name="name" label="Tên" rules={[{ required: true, message: 'Vui lòng nhập tên.' }]}><Input maxLength={100} /></Form.Item>
          <Form.Item name="type" label="Loại"><Select options={TYPES} /></Form.Item>
          <Form.Item noStyle shouldUpdate={(a, b) => a.type !== b.type}>
            {({ getFieldValue }) => {
              const type = getFieldValue('type') as VoucherType
              return (
                <Space>
                  {type === 'Amount' && <Form.Item name="discountValue" label="Số tiền giảm (₫)" rules={[{ required: true, message: 'Bắt buộc.' }]}><InputNumber min={1000} step={1000} /></Form.Item>}
                  {(type === 'Percent' || type === 'CoinCashback') && <Form.Item name="percent" label="%" rules={[{ required: true, message: 'Bắt buộc.' }]}><InputNumber min={1} max={100} /></Form.Item>}
                  {type !== 'Amount' && <Form.Item name="maxDiscount" label={type === 'CoinCashback' ? 'Tối đa (xu)' : 'Tối đa (₫)'} rules={[{ required: true, message: 'Bắt buộc.' }]}><InputNumber min={1000} step={1000} /></Form.Item>}
                </Space>
              )
            }}
          </Form.Item>
          <Form.Item name="minOrder" label="Đơn tối thiểu (₫)"><InputNumber min={0} step={1000} style={{ width: '100%' }} /></Form.Item>
          <Form.Item name="period" label="Thời gian" rules={[{ required: true, message: 'Chọn thời gian.' }]}>
            <DatePicker.RangePicker showTime format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
          </Form.Item>
          <Space>
            <Form.Item name="totalQuota" label="Tổng lượt"><InputNumber min={1} placeholder="Không giới hạn" /></Form.Item>
            <Form.Item name="perUserLimit" label="Lượt mỗi người"><InputNumber min={1} max={100} /></Form.Item>
          </Space>
          <Space size="large">
            <Form.Item name="isPublic" label="Công khai" valuePropName="checked"><Switch /></Form.Item>
            <Form.Item name="xtraOnly" label="Chỉ shop tham gia Freeship+ / Voucher Plus" valuePropName="checked"
              tooltip="Miễn phí vận chuyển → chỉ shop Freeship+; loại khác → chỉ shop Voucher Plus">
              <Switch data-testid="voucher-xtra" />
            </Form.Item>
          </Space>
          <Space style={{ display: 'flex' }} align="start">
            <Form.Item name="audience" label="Đối tượng"><Select options={AUDIENCES} style={{ width: 220 }} data-testid="voucher-audience" /></Form.Item>
            <Form.Item name="channel" label="Kênh"><Select options={CHANNELS} style={{ width: 220 }} data-testid="voucher-channel" /></Form.Item>
          </Space>
          <Form.Item name="categoryIds" label="Ngành hàng áp dụng" tooltip="Để trống: mọi ngành hàng">
            <CategoryPicker leavesOnly />
          </Form.Item>
          <Form.Item name="productIds" label="Sản phẩm áp dụng" tooltip="Để trống: mọi sản phẩm (trong các ngành đã chọn)">
            <ProductPicker />
          </Form.Item>
          <Form.Item name="targetUnionIds" label="Đơn vị công đoàn" tooltip="Để trống: mọi đơn vị. Chọn LĐLĐ tỉnh / ngành là gồm cả các công đoàn cơ sở trực thuộc">
            <UnionPicker />
          </Form.Item>
          <Form.Item name="targetProvinceCodes" label="Tỉnh, thành phố của đoàn viên" tooltip="Để trống: mọi tỉnh">
            <Select mode="multiple" allowClear placeholder="Mọi tỉnh" optionFilterProp="label" data-testid="voucher-provinces"
              options={(provinces.data ?? []).map((p) => ({ value: p.code, label: p.name }))} />
          </Form.Item>
          <Form.Item name="targetTierIds" label="Hạng khách hàng (CRM)" tooltip="Để trống: mọi hạng">
            <Select mode="multiple" allowClear placeholder="Mọi hạng" options={(tiers.data?.items ?? []).map((t) => ({ value: t.id, label: t.name }))} />
          </Form.Item>
        </Form>
      </Modal>
    </>
  )
}

export default VouchersPage
