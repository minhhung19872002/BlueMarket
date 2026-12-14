import { useState } from 'react'
import { App, Button, DatePicker, Drawer, Form, Input, InputNumber, Modal, Popconfirm, Select, Space, Table, Tag, Tooltip } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import { ApiError } from '../api/http'
import { FLASH_STATE_LABEL, flashApi, type FlashItemInput, type FlashProgramRow, type FlashProgramState, type PlatformSku } from '../api/flash'
import { marketingApi, type FlashItem } from '../api/marketing'
import { formatDateTime, vnDayHour } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'
import { SCHEDULE_STATE } from '../lib/status'
import DataTable from '../components/DataTable'
import StatusTag from '../components/StatusTag'

// UC59 chương trình Flash Sale (CRM)

const HOURS = [0, 9, 12, 15, 21].map((h) => ({ value: h, label: `${String(h).padStart(2, '0')}:00` }))
const errorText = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không thực hiện được.')
const ITEM_STATUS: Record<FlashItem['status'], { label: string; color?: string }> = {
  Pending: { label: 'Chờ duyệt', color: 'gold' }, Approved: { label: 'Đã duyệt', color: 'green' }, Rejected: { label: 'Từ chối', color: 'red' },
}

type Line = FlashItemInput & { label: string; price: number }

/** Products of any shop with their flash price, quantity and per-buyer limit. */
const AddItems = ({ programId, onDone }: { programId: string; onDone: () => void }) => {
  const { message } = App.useApp()
  const [q, setQ] = useState('')
  const [lines, setLines] = useState<Line[]>([])
  const found = useQuery({ queryKey: ['platform-skus', q], queryFn: () => flashApi.skus(q) })
  const add = useMutation({
    mutationFn: () => flashApi.addItems(programId, lines.map(({ skuId, flashPrice, quota, perUserLimit }) => ({ skuId, flashPrice, quota, perUserLimit }))),
    onSuccess: (r) => { void message.success(r.message); setLines([]); onDone() },
    onError: (e) => void message.error(errorText(e)),
  })
  const pick = (s: PlatformSku) => setLines((l) => (l.some((x) => x.skuId === s.skuId) ? l : [...l, {
    skuId: s.skuId, label: `${s.productName}${s.variant ? ` - ${s.variant}` : ''} (${s.shopName})`, price: s.price,
    flashPrice: Math.round((s.price * 0.8) / 1000) * 1000, quota: Math.max(1, Math.min(100, s.available)), perUserLimit: 1,
  }]))
  const set = (skuId: string, change: Partial<Line>) => setLines((l) => l.map((x) => (x.skuId === skuId ? { ...x, ...change } : x)))
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Select showSearch filterOption={false} onSearch={setQ} loading={found.isFetching} style={{ width: '100%' }} value={null}
        placeholder="Tìm sản phẩm đang bán (tên, mã SKU)" data-testid="flash-sku-search"
        options={(found.data ?? []).map((s) => ({ value: s.skuId, label: `${s.productName}${s.variant ? ` - ${s.variant}` : ''} · ${s.shopName} · ${formatPrice(s.price)} · còn ${formatNumber(s.available)}` }))}
        onChange={(id: string) => { const s = found.data?.find((x) => x.skuId === id); if (s) pick(s) }} />
      {lines.length > 0 && (
        <>
          <Table scroll={{ x: 'max-content' }} rowKey="skuId" size="small" pagination={false} dataSource={lines}
            columns={[
              { title: 'Sản phẩm', dataIndex: 'label' },
              { title: 'Giá bán', dataIndex: 'price', align: 'right', render: (v: number) => formatPrice(v) },
              { title: 'Giá Flash', render: (_, l) => <InputNumber min={1000} step={1000} value={l.flashPrice} onChange={(v) => set(l.skuId, { flashPrice: v ?? 0 })} /> },
              { title: 'Số suất', render: (_, l) => <InputNumber min={1} max={100000} value={l.quota} onChange={(v) => set(l.skuId, { quota: v ?? 1 })} /> },
              { title: 'Tối đa / người', render: (_, l) => <InputNumber min={1} max={100} value={l.perUserLimit} onChange={(v) => set(l.skuId, { perUserLimit: v ?? 1 })} /> },
              { title: '', render: (_, l) => <Button size="small" onClick={() => setLines((x) => x.filter((i) => i.skuId !== l.skuId))}>Bỏ</Button> },
            ]} />
          <Button type="primary" loading={add.isPending} onClick={() => add.mutate()}>Thêm {lines.length} sản phẩm vào Flash Sale</Button>
        </>
      )}
    </Space>
  )
}

const ProgramDrawer = ({ id, onClose }: { id: string; onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const program = useQuery({ queryKey: ['flash-program', id], queryFn: () => flashApi.program(id) })
  const [name, setName] = useState<string | null>(null)
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['flash-program', id] })
    void queryClient.invalidateQueries({ queryKey: ['flash-programs'] })
  }
  const run = useMutation({
    mutationFn: (action: () => Promise<{ message: string }>) => action(),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const p = program.data
  const open = p && p.status === 'Open' && p.state !== 'Đã kết thúc'
  return (
    <Drawer open width={980} title={p ? p.name ?? `Flash Sale ${formatDateTime(p.startAt)}` : 'Flash Sale'} onClose={onClose}>
      {p && (
        <Space direction="vertical" style={{ width: '100%' }} size="middle">
          <Space wrap>
            <span>{formatDateTime(p.startAt)} – {formatDateTime(p.endAt)}</span>
            <StatusTag map={SCHEDULE_STATE} value={p.state} />
          </Space>
          <Space>
            <Input style={{ width: 360, maxWidth: '100%' }} value={name ?? p.name ?? ''} maxLength={200} placeholder="Tên chương trình" onChange={(e) => setName(e.target.value)} />
            <Button disabled={name === null} loading={run.isPending} onClick={() => run.mutate(() => flashApi.rename(id, name ?? ''))}>Lưu tên</Button>
          </Space>
          <Table scroll={{ x: 'max-content' }} rowKey="id" size="small" dataSource={p.items} pagination={{ pageSize: 20 }}
            columns={[
              { title: 'Sản phẩm', render: (_, i: FlashItem) => `${i.productName}${i.variant ? ` - ${i.variant}` : ''}` },
              { title: 'Giá bán', dataIndex: 'basePrice', align: 'right', render: (v: number) => formatPrice(v) },
              { title: 'Giá Flash', dataIndex: 'flashPrice', align: 'right', render: (v: number) => formatPrice(v) },
              { title: 'Đã bán / suất', align: 'right', render: (_, i: FlashItem) => `${formatNumber(i.sold)} / ${formatNumber(i.quota)}` },
              { title: 'Tối đa / người', dataIndex: 'perUserLimit', align: 'right' },
              { title: 'Trạng thái', dataIndex: 'status', render: (s: FlashItem['status'], i) => <Tag color={ITEM_STATUS[s].color} title={i.rejectReason ?? undefined}>{ITEM_STATUS[s].label}</Tag> },
              {
                title: '', key: 'actions', align: 'right',
                render: (_, i: FlashItem) => (
                  <Space>
                    {i.status === 'Pending' && <Button size="small" onClick={() => run.mutate(() => marketingApi.approve(i.id))}>Duyệt</Button>}
                    {i.sold === 0 && (
                      <Popconfirm title="Gỡ sản phẩm khỏi Flash Sale?" okText="Gỡ" cancelText="Không" onConfirm={() => run.mutateAsync(() => flashApi.removeItem(id, i.id)).catch(() => undefined)}>
                        <Button size="small" danger>Gỡ</Button>
                      </Popconfirm>
                    )}
                  </Space>
                ),
              },
            ]} />
          {open && <AddItems programId={id} onDone={refresh} />}
        </Space>
      )}
    </Drawer>
  )
}

const FlashProgramsPage = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [q, setQ] = useState('')
  const [state, setState] = useState<FlashProgramState | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [opened, setOpened] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  const [copying, setCopying] = useState<FlashProgramRow | null>(null)
  const [form] = Form.useForm<{ name: string; date: Dayjs; hour: number; minDiscount: number; minRating: number }>()
  const [copyForm] = Form.useForm<{ date: Dayjs; hour: number }>()
  const [moving, setMoving] = useState<FlashProgramRow | null>(null)
  const [moveForm] = Form.useForm<{ date: Dayjs; hour: number }>()
  const list = useQuery({ queryKey: ['flash-programs', q, state, page, pageSize], queryFn: () => flashApi.programs({ q, state, page, pageSize }) })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['flash-programs'] })
  const run = useMutation({
    mutationFn: (action: () => Promise<{ message: string }>) => action(),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const create = useMutation({
    mutationFn: (v: { name: string; date: Dayjs; hour: number; minDiscount: number; minRating: number }) => flashApi.create({
      name: v.name, date: v.date.format('YYYY-MM-DD'), hour: v.hour, minDiscountBp: Math.round((v.minDiscount ?? 0) * 100), minRating: v.minRating ?? 0, categoryIds: [],
    }),
    onSuccess: (r) => { void message.success(r.message); setCreating(false); refresh(); setOpened(r.data) },
    onError: (e) => void message.error(errorText(e)),
  })
  const move = useMutation({
    mutationFn: (v: { date: Dayjs; hour: number }) => flashApi.reschedule(moving!.id, v.date.format('YYYY-MM-DD'), v.hour),
    onSuccess: (r) => { void message.success(r.message); setMoving(null); refresh() },
    onError: (e) => void message.error(errorText(e)),
  })
  const copy = useMutation({
    mutationFn: (v: { date: Dayjs; hour: number }) => flashApi.copy(copying!.id, v.date.format('YYYY-MM-DD'), v.hour),
    onSuccess: (r) => { void message.success(r.message); setCopying(null); refresh(); setOpened(r.data) },
    onError: (e) => void message.error(errorText(e)),
  })

  return (
    <>
      <DataTable<FlashProgramRow>
        header={{
          title: 'Chương trình Flash Sale',
          description: 'Khung giờ giá sốc trên sàn: sản phẩm, giá Flash, số suất và giới hạn mỗi người; đồng hồ đếm ngược và thanh "đã bán" hiện ở trang chủ',
          actions: <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setCreating(true)}>Tạo chương trình</Button>,
        }}
        search={{ value: q, onSearch: (v) => { setQ(v); setPage(1) }, placeholder: 'Tên chương trình', width: 260 }}
        filters={<Select allowClear placeholder="Trạng thái" style={{ width: 160 }} value={state}
          options={Object.entries(FLASH_STATE_LABEL).map(([value, label]) => ({ value, label }))}
          onChange={(v?: FlashProgramState) => { setState(v); setPage(1) }} />}
        onReset={() => { setQ(''); setState(undefined); setPage(1) }}
        rowKey="id" testId="flash-programs"
        loading={list.isPending} fetching={list.isFetching && !list.isPending} error={list.error} dataSource={list.data?.items}
        emptyText="Chưa có chương trình Flash Sale"
        paging={{ page, pageSize, total: list.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Chương trình', dataIndex: 'name', render: (v: string | null, r) => <a onClick={() => setOpened(r.id)}>{v ?? 'Chưa đặt tên'}</a> },
          { title: 'Khung giờ', render: (_, r) => <><span className="cell-nowrap">{formatDateTime(r.startAt)}</span><span className="cell-sub">đến {formatDateTime(r.endAt)}</span></> },
          { title: 'Sản phẩm', align: 'right', render: (_, r) => <>{formatNumber(r.items)}{r.pending > 0 && <span className="cell-sub">{formatNumber(r.pending)} chờ duyệt</span>}</> },
          { title: 'Đã bán / suất', align: 'right', render: (_, r) => `${formatNumber(r.sold)} / ${formatNumber(r.quota)}` },
          { title: 'Trạng thái', dataIndex: 'state', render: (s: string) => <StatusTag map={SCHEDULE_STATE} value={s} /> },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, r) => (
              <Space>
                <Button size="small" onClick={() => setOpened(r.id)}>Chi tiết</Button>
                {r.status === 'Open' && r.state !== 'Đã kết thúc' && (r.state === 'Sắp diễn ra'
                  ? <Button size="small" data-testid="flash-move" onClick={() => {
                    setMoving(r)
                    // The slot's Vietnam day and hour, not the browser's (a UTC browser read 12:00 as 05)
                    const slot = vnDayHour(r.startAt)
                    moveForm.setFieldsValue({ date: dayjs(slot.day), hour: slot.hour })
                  }}>Đổi khung giờ</Button>
                  : <Tooltip title="Flash Sale đang diễn ra — người mua đã thấy và mua theo giá Flash, không đổi được khung giờ. Có thể huỷ chương trình.">
                    <Button size="small" disabled data-testid="flash-move">Đổi khung giờ</Button>
                  </Tooltip>)}
                <Button size="small" onClick={() => { setCopying(r); copyForm.resetFields() }}>Sao chép</Button>
                {r.status === 'Open' ? (
                  <Popconfirm title="Huỷ Flash Sale này? Giá Flash ngừng áp dụng ngay." okText="Huỷ chương trình" cancelText="Không"
                    onConfirm={() => run.mutateAsync(() => flashApi.setStatus(r.id, false)).catch(() => undefined)}>
                    <Button size="small">Huỷ</Button>
                  </Popconfirm>
                ) : <Button size="small" onClick={() => run.mutate(() => flashApi.setStatus(r.id, true))}>Mở lại</Button>}
                {r.sold === 0 && (
                  <Popconfirm title="Xoá chương trình Flash Sale?" okText="Xoá" cancelText="Không" onConfirm={() => run.mutateAsync(() => flashApi.remove(r.id)).catch(() => undefined)}>
                    <Button size="small" danger>Xoá</Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />
      {opened && <ProgramDrawer id={opened} onClose={() => setOpened(null)} />}
      <Modal open={creating} title="Tạo chương trình Flash Sale" okText="Tạo" cancelText="Đóng" onCancel={() => setCreating(false)} onOk={() => form.submit()}
        okButtonProps={{ loading: create.isPending }} destroyOnClose>
        <Form form={form} layout="vertical" onFinish={(v) => create.mutate(v)} initialValues={{ hour: 12, minDiscount: 0, minRating: 0 }}>
          <Form.Item name="name" label="Tên chương trình" rules={[{ required: true, message: 'Vui lòng nhập tên.' }]}><Input maxLength={200} /></Form.Item>
          <Space>
            <Form.Item name="date" label="Ngày" rules={[{ required: true, message: 'Chọn ngày.' }]}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="hour" label="Giờ bắt đầu"><Select style={{ width: 120 }} options={HOURS} /></Form.Item>
          </Space>
          <Space>
            <Form.Item name="minDiscount" label="Shop đăng ký: giảm tối thiểu (%)"><InputNumber min={0} max={90} /></Form.Item>
            <Form.Item name="minRating" label="Đánh giá tối thiểu"><InputNumber min={0} max={5} step={0.5} /></Form.Item>
          </Space>
        </Form>
      </Modal>
      <Modal open={!!moving} title={`Đổi khung giờ ${moving?.name ?? 'Flash Sale'}`} okText="Lưu" cancelText="Đóng" onCancel={() => setMoving(null)}
        onOk={() => moveForm.submit()} okButtonProps={{ loading: move.isPending }}>
        <p className="cell-sub">Chỉ đổi được trước giờ bắt đầu; độ dài khung giữ nguyên, giá Flash của sản phẩm đi theo khung mới.</p>
        <Form form={moveForm} layout="vertical" onFinish={(v) => move.mutate(v)}>
          <Space>
            <Form.Item name="date" label="Ngày" rules={[{ required: true, message: 'Chọn ngày.' }]}><DatePicker format="DD/MM/YYYY" data-testid="flash-move-date" /></Form.Item>
            <Form.Item name="hour" label="Giờ bắt đầu"><Select style={{ width: 120 }} options={HOURS} data-testid="flash-move-hour" /></Form.Item>
          </Space>
        </Form>
      </Modal>
      <Modal open={!!copying} title={`Sao chép ${copying?.name ?? 'Flash Sale'}`} okText="Sao chép" cancelText="Đóng" onCancel={() => setCopying(null)}
        onOk={() => copyForm.submit()} okButtonProps={{ loading: copy.isPending }}>
        <p className="cell-sub">Sản phẩm được chép sang khung mới ở trạng thái chờ duyệt (giá và tồn kho có thể đã đổi).</p>
        <Form form={copyForm} layout="vertical" onFinish={(v) => copy.mutate(v)} initialValues={{ hour: 12 }}>
          <Space>
            <Form.Item name="date" label="Ngày" rules={[{ required: true, message: 'Chọn ngày.' }]}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="hour" label="Giờ bắt đầu"><Select style={{ width: 120 }} options={HOURS} /></Form.Item>
          </Space>
        </Form>
      </Modal>
    </>
  )
}

export default FlashProgramsPage
