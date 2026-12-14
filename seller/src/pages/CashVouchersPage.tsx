import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import {
  Alert, App, Button, Card, Col, DatePicker, Drawer, Form, Input, InputNumber, Modal, Popconfirm, Row, Select, Space, Statistic, Table, Tabs, Tag, Tooltip as AntTooltip,
} from 'antd'
import { DeleteOutlined, PlusOutlined, PrinterOutlined } from '@ant-design/icons'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { ApiError } from '../api/http'
import { saveBlob } from '../api/productQr'
import { partnersApi } from '../api/partners'
import {
  CASH_METHOD_LABELS, DOC_STATUS_LABELS, cashApi, type CashFilter, type CashKind, type CashMethod, type CashVoucher, type CashVoucherInput, type DocStatus,
} from '../api/books'
import { addDaysIso, formatDate, vnTodayIso } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'
import { palette } from '../theme'

const PAGE_SIZES = ['10', '20', '50', '100']
const errorOf = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không thực hiện được.')
const STATUS_COLORS: Record<DocStatus, string> = { Pending: 'gold', Approved: 'green', Cancelled: 'default' }
const KIND_LABEL: Record<CashKind, string> = { Receipt: 'Phiếu thu', Payment: 'Phiếu chi' }

/** UC20 phiếu thu, UC21 phiếu chi: lists by kind, editor, approval (writes the partner's debt), print (mẫu 01-TT / 02-TT), statistics. */
const CashVouchersPage = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const tab = params.get('tab') ?? 'Receipt'
  const page = Number(params.get('page') ?? 1)
  const pageSize = Number(params.get('pageSize') ?? 20)
  const filter: CashFilter = {
    kind: tab === 'stats' ? undefined : (tab as CashKind),
    status: (params.get('status') as DocStatus | null) ?? undefined,
    q: params.get('q') ?? undefined,
    from: params.get('from') ?? undefined,
    to: params.get('to') ?? undefined,
    method: (params.get('method') as CashMethod | null) ?? undefined,
  }
  const [editing, setEditing] = useState<CashVoucher | 'new' | null>(null)
  const [cancelling, setCancelling] = useState<CashVoucher | null>(null)
  const [cancelReason, setCancelReason] = useState('')
  const setParam = (patch: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) if (v) next.set(k, v); else next.delete(k)
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }
  const key = ['cash-vouchers', shopId]
  const list = useQuery({
    queryKey: [...key, page, pageSize, filter], enabled: tab !== 'stats',
    queryFn: () => cashApi.list(shopId, filter, page, pageSize), placeholderData: keepPreviousData,
  })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: key })
  const done = (r: { message: string }) => { void message.success(r.message); refresh() }
  const approve = useMutation({ mutationFn: (id: string) => cashApi.approve(shopId, id), onSuccess: done, onError: (e) => void message.error(errorOf(e)) })
  const remove = useMutation({ mutationFn: (id: string) => cashApi.remove(shopId, id), onSuccess: done, onError: (e) => void message.error(errorOf(e)) })
  const cancel = useMutation({
    mutationFn: ({ id, reason }: { id: string; reason: string }) => cashApi.cancel(shopId, id, reason),
    onSuccess: (r) => { setCancelling(null); setCancelReason(''); done(r) },
    onError: (e) => void message.error(errorOf(e)),
  })
  const print = async (v: CashVoucher) => {
    try { saveBlob(await cashApi.print(shopId, v.id), `${v.number}.pdf`, true) } catch (e) { void message.error(errorOf(e)) }
  }

  const listView = (
    <>
      <Space wrap style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder="Số phiếu, lý do, đối tác" defaultValue={filter.q} style={{ width: 260 }}
          onSearch={(v) => setParam({ q: v.trim() || undefined })} />
        <Select allowClear placeholder="Trạng thái" style={{ width: 140 }} value={filter.status}
          options={(Object.keys(DOC_STATUS_LABELS) as DocStatus[]).map((s) => ({ value: s, label: DOC_STATUS_LABELS[s] }))}
          onChange={(v?: string) => setParam({ status: v })} />
        <Select allowClear placeholder="Hình thức" style={{ width: 150 }} value={filter.method}
          options={(Object.keys(CASH_METHOD_LABELS) as CashMethod[]).map((m) => ({ value: m, label: CASH_METHOD_LABELS[m] }))}
          onChange={(v?: string) => setParam({ method: v })} />
        <DatePicker.RangePicker format="DD/MM/YYYY" value={filter.from && filter.to ? [dayjs(filter.from), dayjs(filter.to)] : null}
          onChange={(v) => setParam({ from: v?.[0]?.format('YYYY-MM-DD'), to: v?.[1]?.format('YYYY-MM-DD') })} />
      </Space>
      {list.isError && <Alert type="error" showIcon message={errorOf(list.error)} style={{ marginBottom: 12 }} />}
      <Table<CashVoucher> rowKey="id" size="middle" loading={list.isLoading} dataSource={list.data?.items ?? []} scroll={{ x: 1000 }}
        pagination={{
          current: page, pageSize, total: list.data?.totalCount ?? 0, showSizeChanger: true, pageSizeOptions: PAGE_SIZES,
          showTotal: (t) => `${formatNumber(t)} phiếu`, onChange: (p, s) => setParam({ page: String(p), pageSize: String(s) }),
        }}
        columns={[
          { title: 'Số phiếu', dataIndex: 'number' },
          { title: 'Ngày', dataIndex: 'voucherDate', render: (v: string) => formatDate(v) },
          { title: 'Đối tác / người nộp', key: 'who', render: (_, r) => r.partnerName ?? r.personName ?? '—' },
          { title: 'Lý do', dataIndex: 'reason' },
          { title: 'Số tiền', dataIndex: 'amount', align: 'right', render: formatPrice },
          { title: 'Hình thức', dataIndex: 'method', render: (v: CashMethod) => CASH_METHOD_LABELS[v] },
          { title: 'Chứng từ gốc', dataIndex: 'sourceRef', render: (v: string | null) => v ?? '—' },
          {
            title: 'Trạng thái', dataIndex: 'status',
            render: (v: DocStatus, r) => {
              const tag = <Tag color={STATUS_COLORS[v]}>{DOC_STATUS_LABELS[v]}</Tag>
              return r.cancelReason ? <AntTooltip title={`Lý do huỷ: ${r.cancelReason}${r.cancelledByName ? ` — ${r.cancelledByName}` : ''}`}>{tag}</AntTooltip> : tag
            },
          },
          { title: 'Người lập / duyệt', key: 'by', render: (_, r) => [r.createdByName, r.approvedByName].filter(Boolean).join(' / ') || '—' },
          {
            title: 'Thao tác', key: 'actions', fixed: 'right',
            render: (_, r) => (
              <Space size={0}>
                <Button type="link" icon={<PrinterOutlined aria-hidden />} aria-label="In phiếu" onClick={() => void print(r)} />
                {r.status === 'Pending' && (
                  <>
                    <Button type="link" onClick={() => setEditing(r)}>Sửa</Button>
                    <Popconfirm title="Duyệt phiếu? Công nợ của đối tác sẽ được ghi nhận." onConfirm={() => approve.mutate(r.id)}>
                      <Button type="link">Duyệt</Button>
                    </Popconfirm>
                    <Popconfirm title="Xoá phiếu này?" onConfirm={() => remove.mutate(r.id)}>
                      <Button type="link" danger icon={<DeleteOutlined aria-hidden />} aria-label="Xoá phiếu" />
                    </Popconfirm>
                  </>
                )}
                {r.status === 'Approved' && (
                  <Button type="link" danger data-confirm="dialog" onClick={() => { setCancelReason(''); setCancelling(r) }}>Huỷ phiếu</Button>
                )}
              </Space>
            ),
          },
        ]} />
    </>
  )

  return (
    <Card title="Thu chi" extra={tab !== 'stats' && (
      <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing('new')} data-testid="cash-new">
        Lập {KIND_LABEL[tab as CashKind].toLowerCase()}
      </Button>
    )}>
      <Tabs activeKey={tab} onChange={(k) => setParam({ tab: k, status: undefined })}
        items={[
          { key: 'Receipt', label: 'Phiếu thu', children: tab === 'Receipt' && listView },
          { key: 'Payment', label: 'Phiếu chi', children: tab === 'Payment' && listView },
          { key: 'stats', label: 'Thống kê', children: tab === 'stats' && <CashStatsView shopId={shopId} /> },
        ]} />
      {editing && (
        <CashEditor shopId={shopId} kind={editing === 'new' ? (tab as CashKind) : editing.kind} voucher={editing === 'new' ? null : editing}
          onClose={() => setEditing(null)} onSaved={() => { setEditing(null); refresh() }} />
      )}
      {cancelling && (
        <Modal open title={`Huỷ ${KIND_LABEL[cancelling.kind].toLowerCase()} ${cancelling.number}`} okText="Huỷ phiếu" cancelText="Đóng"
          okButtonProps={{ danger: true, disabled: cancelReason.trim().length === 0, loading: cancel.isPending }}
          onOk={() => cancel.mutate({ id: cancelling.id, reason: cancelReason.trim() })} onCancel={() => setCancelling(null)}>
          <Alert type="warning" showIcon style={{ marginBottom: 12 }}
            message="Phiếu được giữ lại ở trạng thái Đã huỷ; công nợ của đối tác được ghi bút toán đảo vào ngày hôm nay." />
          <Input.TextArea rows={3} maxLength={300} showCount placeholder="Lý do huỷ (bắt buộc)" aria-label="Lý do huỷ phiếu"
            value={cancelReason} onChange={(e) => setCancelReason(e.target.value)} data-testid="cash-cancel-reason" />
        </Modal>
      )}
    </Card>
  )
}

const CashStatsView = ({ shopId }: { shopId: string }) => {
  const [from, setFrom] = useState(addDaysIso(vnTodayIso(), -29))
  const [to, setTo] = useState(vnTodayIso())
  const stats = useQuery({ queryKey: ['cash-stats', shopId, from, to], queryFn: () => cashApi.stats(shopId, from, to) })
  const s = stats.data
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={[dayjs(from), dayjs(to)]}
        onChange={(v) => { if (v?.[0] && v[1]) { setFrom(v[0].format('YYYY-MM-DD')); setTo(v[1].format('YYYY-MM-DD')) } }} />
      {stats.isError && <Alert type="error" showIcon message={errorOf(stats.error)} />}
      {s && (
        <>
          <Row gutter={12}>
            <Col xs={24} md={8}><Card size="small"><Statistic title="Tổng thu" value={formatPrice(s.totalReceipts)} /></Card></Col>
            <Col xs={24} md={8}><Card size="small"><Statistic title="Tổng chi" value={formatPrice(s.totalPayments)} /></Card></Col>
            <Col xs={24} md={8}><Card size="small"><Statistic title="Chênh lệch" value={formatPrice(s.net)} /></Card></Col>
          </Row>
          <Card size="small" title="Thu chi theo thời gian">
            <ResponsiveContainer width="100%" height={260}>
              <BarChart data={s.points.map((p) => ({ label: p.period, Thu: p.receipts, Chi: p.payments }))}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey="label" />
                <YAxis tickFormatter={(v: number) => formatNumber(v)} width={90} />
                <Tooltip formatter={(v: number) => formatPrice(v)} />
                <Legend />
                <Bar dataKey="Thu" fill={palette.primary} />
                <Bar dataKey="Chi" fill={palette.secondary} />
              </BarChart>
            </ResponsiveContainer>
          </Card>
          <Table scroll={{ x: 'max-content' }} rowKey="method" size="small" pagination={false} dataSource={s.byMethod}
            columns={[
              { title: 'Hình thức', dataIndex: 'method', render: (v: CashMethod) => CASH_METHOD_LABELS[v] },
              { title: 'Thu', dataIndex: 'receipts', align: 'right', render: formatPrice },
              { title: 'Chi', dataIndex: 'payments', align: 'right', render: formatPrice },
            ]} />
        </>
      )}
    </Space>
  )
}

const CashEditor = ({ shopId, kind, voucher, onClose, onSaved }: {
  shopId: string; kind: CashKind; voucher: CashVoucher | null; onClose: () => void; onSaved: () => void
}) => {
  const { message } = App.useApp()
  const [form] = Form.useForm()
  const [saving, setSaving] = useState(false)
  const [q, setQ] = useState('')
  const partners = useQuery({
    queryKey: ['partners-pick', shopId, q], queryFn: () => partnersApi.list(shopId, { keyword: q || undefined, isActive: true }, 1, 20),
    placeholderData: keepPreviousData,
  })
  const save = async () => {
    const v = await form.validateFields()
    const body: CashVoucherInput = {
      kind, voucherDate: (v.voucherDate as dayjs.Dayjs).format('YYYY-MM-DD'), partnerId: v.partnerId ?? null, personName: v.personName ?? null,
      reason: v.reason, amount: v.amount, method: v.method, sourceRef: v.sourceRef ?? null, attachmentUrl: v.attachmentUrl ?? null, note: v.note ?? null,
    }
    setSaving(true)
    try {
      const r = voucher ? await cashApi.update(shopId, voucher.id, body) : await cashApi.create(shopId, body)
      void message.success(r.message)
      onSaved()
    } catch (e) {
      void message.error(errorOf(e))
    } finally {
      setSaving(false)
    }
  }
  return (
    <Drawer open width={560} onClose={onClose} title={voucher ? `Sửa ${voucher.number}` : `Lập ${KIND_LABEL[kind].toLowerCase()}`}
      extra={<Button type="primary" loading={saving} onClick={() => void save()} data-testid="cash-save">Lưu phiếu</Button>}>
      <Form form={form} layout="vertical" initialValues={voucher ? {
        ...voucher, voucherDate: dayjs(voucher.voucherDate), partnerId: voucher.partnerId ?? undefined,
      } : { voucherDate: dayjs(), method: 'Cash' }}>
        <Form.Item name="voucherDate" label="Ngày"><DatePicker format="DD/MM/YYYY" allowClear={false} /></Form.Item>
        <Form.Item name="partnerId" label="Đối tác (khách hàng / nhà cung cấp)" extra="Chọn đối tác để phiếu được ghi vào công nợ khi duyệt.">
          <Select showSearch allowClear filterOption={false} onSearch={setQ}
            options={[
              ...(voucher?.partnerId && !partners.data?.items.some((p) => p.id === voucher.partnerId)
                ? [{ value: voucher.partnerId, label: voucher.partnerName ?? '' }] : []),
              ...(partners.data?.items ?? []).map((p) => ({ value: p.id, label: `${p.code} · ${p.name}` })),
            ]} />
        </Form.Item>
        <Form.Item name="personName" label={kind === 'Receipt' ? 'Người nộp tiền' : 'Người nhận tiền'}><Input maxLength={150} /></Form.Item>
        <Form.Item name="reason" label="Lý do" rules={[{ required: true, message: 'Vui lòng nhập lý do.' }]}><Input maxLength={300} /></Form.Item>
        <Form.Item name="amount" label="Số tiền" rules={[{ required: true, message: 'Vui lòng nhập số tiền.' }]}>
          <InputNumber<number> min={1} step={1000} style={{ width: '100%' }} addonAfter="₫"
            formatter={(v) => `${v ?? ''}`.replace(/\B(?=(\d{3})+(?!\d))/g, '.')} parser={(v) => Number((v ?? '').replace(/\./g, ''))} />
        </Form.Item>
        <Form.Item name="method" label="Hình thức">
          <Select options={(Object.keys(CASH_METHOD_LABELS) as CashMethod[]).map((m) => ({ value: m, label: CASH_METHOD_LABELS[m] }))} />
        </Form.Item>
        <Form.Item name="sourceRef" label="Chứng từ gốc" extra="Mã đơn hàng hoặc số phiếu nhập / xuất."><Input maxLength={50} /></Form.Item>
        <Form.Item name="attachmentUrl" label="Đính kèm (đường dẫn)"><Input maxLength={1000} /></Form.Item>
        <Form.Item name="note" label="Ghi chú"><Input.TextArea rows={2} maxLength={500} /></Form.Item>
      </Form>
    </Drawer>
  )
}

export default CashVouchersPage
