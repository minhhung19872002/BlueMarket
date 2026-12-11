import { useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import {
  Alert, App, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Popconfirm, Select, Space, Table, Tag, Typography,
} from 'antd'
import { BarcodeOutlined, DeleteOutlined, DownloadOutlined, PlusOutlined, PrinterOutlined } from '@ant-design/icons'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { ApiError } from '../api/http'
import { saveBlob } from '../api/productQr'
import { partnersApi } from '../api/partners'
import { logisticsApi } from '../api/logistics'
import { masterDataApi } from '../api/masterData'
import {
  DOC_STATUS_LABELS, STOCK_KIND_LABELS, stockApi, type DocStatus, type SkuOption, type StockDocumentInput, type StockDocumentRow, type StockFilter,
  type StockKind,
} from '../api/books'
import { formatDate, formatDateTime } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'

const PAGE_SIZES = ['10', '20', '50', '100']
const errorOf = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không thực hiện được.')
const STATUS_COLORS: Record<DocStatus, string> = { Pending: 'gold', Approved: 'green', Cancelled: 'default' }
const supplierSide = (k: StockKind) => k === 'Receipt' || k === 'SupplierReturn'
// UC25: a return comes from an approved document — khách trả from a phiếu xuất bán, trả NCC from a phiếu nhập (Phase 17 item 16)
const sourceKindOf = (k: StockKind): StockKind | null => (k === 'CustomerReturn' ? 'SalesInvoice' : k === 'SupplierReturn' ? 'Receipt' : null)

interface Props {
  shopId: string
  kinds: StockKind[]
  title: string
}

/** UC23 nhập hàng / UC24 xuất bán / UC25 trả hàng: list with filters in the URL, editor, approval, printouts, Excel. */
const StockDocumentsPage = ({ shopId, kinds, title }: Props) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const page = Number(params.get('page') ?? 1)
  const pageSize = Number(params.get('pageSize') ?? 20)
  const kindParam = params.get('kind') as StockKind | null
  const filter: StockFilter = {
    kind: kinds.length === 1 ? kinds[0] : kindParam ?? undefined,
    // Two kinds on one page (returns): the server filters both when none is picked, so paging and the total match
    kinds: kinds.length > 1 && !kindParam ? kinds : undefined,
    status: (params.get('status') as DocStatus | null) ?? undefined,
    q: params.get('q') ?? undefined,
    from: params.get('from') ?? undefined,
    to: params.get('to') ?? undefined,
    online: params.get('online') ? params.get('online') === 'true' : undefined,
  }
  const [editing, setEditing] = useState<string | 'new' | null>(null)
  const [viewing, setViewing] = useState<string | null>(null)

  const setParam = (patch: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) if (v) next.set(k, v); else next.delete(k)
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }

  const key = ['stock-documents', shopId]
  const list = useQuery({
    queryKey: [...key, kinds, page, pageSize, filter],
    queryFn: () => stockApi.list(shopId, filter, page, pageSize),
    placeholderData: keepPreviousData,
  })
  const rows = list.data?.items ?? []
  const refresh = () => void queryClient.invalidateQueries({ queryKey: key })
  const file = async (load: () => Promise<Blob>, name: string, open = false) => {
    try { saveBlob(await load(), name, open) } catch (e) { void message.error(errorOf(e)) }
  }

  return (
    <Card title={title} extra={
      <Space wrap>
        <Button icon={<DownloadOutlined aria-hidden />} onClick={() => void file(() => stockApi.exportSheet(shopId, filter), 'phieu-kho.xlsx')}
          data-testid="stock-export">Kết xuất Excel</Button>
        <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing('new')} data-testid="stock-new">Lập phiếu</Button>
      </Space>
    }>
      <Space wrap style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder="Số phiếu, đối tác, mã đơn" defaultValue={filter.q} style={{ width: 260 }}
          onSearch={(v) => setParam({ q: v.trim() || undefined })} />
        {kinds.length > 1 && (
          <Select allowClear placeholder="Loại phiếu" style={{ width: 180 }} value={kindParam ?? undefined}
            options={kinds.map((k) => ({ value: k, label: STOCK_KIND_LABELS[k] }))} onChange={(v?: string) => setParam({ kind: v })} />
        )}
        <Select allowClear placeholder="Trạng thái" style={{ width: 140 }} value={filter.status}
          options={(Object.keys(DOC_STATUS_LABELS) as DocStatus[]).map((s) => ({ value: s, label: DOC_STATUS_LABELS[s] }))}
          onChange={(v?: string) => setParam({ status: v })} />
        <DatePicker.RangePicker format="DD/MM/YYYY" value={filter.from && filter.to ? [dayjs(filter.from), dayjs(filter.to)] : null}
          onChange={(v) => setParam({ from: v?.[0]?.format('YYYY-MM-DD'), to: v?.[1]?.format('YYYY-MM-DD') })} />
        {kinds.includes('SalesInvoice') && (
          <Select allowClear placeholder="Nguồn" style={{ width: 160 }} value={params.get('online') ?? undefined}
            options={[{ value: 'false', label: 'Bán tại cửa hàng' }, { value: 'true', label: 'Đơn trên sàn' }]}
            onChange={(v?: string) => setParam({ online: v })} />
        )}
      </Space>
      {list.isError && <Alert type="error" showIcon message={errorOf(list.error)} style={{ marginBottom: 12 }} />}
      <Table<StockDocumentRow> rowKey="id" size="middle" loading={list.isLoading} dataSource={rows} scroll={{ x: 1000 }}
        pagination={{
          current: page, pageSize, total: list.data?.totalCount ?? 0, showSizeChanger: true, pageSizeOptions: PAGE_SIZES,
          showTotal: (t) => `${formatNumber(t)} phiếu`,
          onChange: (p, s) => setParam({ page: String(p), pageSize: String(s) }),
        }}
        columns={[
          { title: 'Số phiếu', dataIndex: 'number', render: (v: string, r) => <Button type="link" onClick={() => setViewing(r.id)}>{v}</Button> },
          { title: 'Ngày', dataIndex: 'documentDate', render: (v: string) => formatDate(v) },
          ...(kinds.length > 1 ? [{ title: 'Loại', dataIndex: 'kind', render: (v: StockKind) => STOCK_KIND_LABELS[v] }] : []),
          { title: 'Đối tác', dataIndex: 'partnerName', render: (v: string | null, r) => v ?? (r.isOnline ? 'Khách trên sàn' : 'Khách lẻ') },
          { title: 'Chi nhánh', dataIndex: 'branchName', render: (v: string | null) => v ?? '—' },
          { title: 'Số dòng', dataIndex: 'lineCount', align: 'right' },
          { title: 'Tổng tiền', dataIndex: 'total', align: 'right', render: (v: number) => formatPrice(v) },
          {
            title: 'Trạng thái', dataIndex: 'status',
            render: (v: DocStatus, r) => <Space size={4}><Tag color={STATUS_COLORS[v]}>{DOC_STATUS_LABELS[v]}</Tag>{r.isOnline && <Tag color="blue">Sàn {r.orderCode}</Tag>}</Space>,
          },
          { title: 'Người lập', dataIndex: 'createdByName', render: (v: string | null) => v ?? '—' },
          {
            title: 'Thao tác', key: 'actions', fixed: 'right',
            render: (_, r) => (
              <Space size={0}>
                <Button type="link" onClick={() => setViewing(r.id)}>Xem</Button>
                {r.status === 'Pending' && !r.isOnline && <Button type="link" onClick={() => setEditing(r.id)}>Sửa</Button>}
                <Button type="link" icon={<PrinterOutlined aria-hidden />} aria-label="In phiếu"
                  onClick={() => void file(() => stockApi.print(shopId, r.id), `${r.number}.pdf`, true)} />
              </Space>
            ),
          },
        ]} />
      {editing && (
        <DocumentEditor shopId={shopId} kinds={kinds} id={editing === 'new' ? null : editing} onClose={() => setEditing(null)}
          onSaved={(id) => { setEditing(null); refresh(); setViewing(id) }} />
      )}
      {viewing && <DocumentDrawer shopId={shopId} id={viewing} onClose={() => setViewing(null)} onChanged={refresh} onEdit={(id) => { setViewing(null); setEditing(id) }} />}
    </Card>
  )
}

const DocumentDrawer = ({ shopId, id, onClose, onChanged, onEdit }: {
  shopId: string; id: string; onClose: () => void; onChanged: () => void; onEdit: (id: string) => void
}) => {
  const { message } = App.useApp()
  const doc = useQuery({ queryKey: ['stock-document', shopId, id], queryFn: () => stockApi.get(shopId, id) })
  const act = (fn: () => Promise<{ message: string }>) => async () => {
    try {
      const r = await fn()
      void message.success(r.message)
      onChanged()
      await doc.refetch()
    } catch (e) {
      void message.error(errorOf(e))
    }
  }
  const remove = useMutation({
    mutationFn: () => stockApi.remove(shopId, id),
    onSuccess: (r) => { void message.success(r.message); onChanged(); onClose() },
    onError: (e) => void message.error(errorOf(e)),
  })
  const d = doc.data
  const file = async (load: () => Promise<Blob>, name: string) => {
    try { saveBlob(await load(), name, true) } catch (e) { void message.error(errorOf(e)) }
  }
  return (
    <Drawer open width={860} onClose={onClose} title={d ? `${STOCK_KIND_LABELS[d.kind]} ${d.number}` : 'Phiếu'}
      extra={d && (
        <Space wrap>
          <Button icon={<PrinterOutlined aria-hidden />} onClick={() => void file(() => stockApi.print(shopId, id), `${d.number}.pdf`)}>In phiếu</Button>
          <Button icon={<BarcodeOutlined aria-hidden />} onClick={() => void file(() => stockApi.labels(shopId, id), `tem-${d.number}.pdf`)}>In barcode</Button>
          {d.status === 'Pending' && !d.isOnline && (
            <>
              <Button onClick={() => onEdit(id)}>Sửa</Button>
              <Popconfirm title="Duyệt phiếu? Tồn kho và công nợ sẽ được ghi nhận." onConfirm={act(() => stockApi.approve(shopId, id))}>
                <Button type="primary" data-testid="stock-approve">Duyệt phiếu</Button>
              </Popconfirm>
              <Popconfirm title="Huỷ phiếu này?" onConfirm={act(() => stockApi.cancel(shopId, id))}>
                <Button>Huỷ phiếu</Button>
              </Popconfirm>
              <Popconfirm title="Xoá phiếu này?" onConfirm={() => remove.mutate()}>
                <Button danger icon={<DeleteOutlined aria-hidden />}>Xoá</Button>
              </Popconfirm>
            </>
          )}
        </Space>
      )}>
      {doc.isError && <Alert type="error" showIcon message={errorOf(doc.error)} />}
      {d && (
        <Space direction="vertical" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label="Ngày">{formatDate(d.documentDate)}</Descriptions.Item>
            <Descriptions.Item label="Trạng thái"><Tag color={STATUS_COLORS[d.status]}>{DOC_STATUS_LABELS[d.status]}</Tag></Descriptions.Item>
            <Descriptions.Item label={supplierSide(d.kind) ? 'Nhà cung cấp' : 'Khách hàng'}>{d.partnerName ?? (d.isOnline ? 'Khách trên sàn' : 'Khách lẻ')}</Descriptions.Item>
            <Descriptions.Item label="Chi nhánh / kệ">{[d.branchName, d.shelfName].filter(Boolean).join(' · ') || '—'}</Descriptions.Item>
            {d.orderCode && <Descriptions.Item label="Đơn trên sàn">{d.orderCode}</Descriptions.Item>}
            {d.sourceNumber && <Descriptions.Item label="Chứng từ gốc">{d.sourceNumber}</Descriptions.Item>}
            <Descriptions.Item label="Nhân viên">{d.staffName ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Người lập">{d.createdByName ?? '—'} · {formatDateTime(d.createdAt)}</Descriptions.Item>
            {d.approvedAt && <Descriptions.Item label="Người duyệt">{d.approvedByName ?? 'Hệ thống'} · {formatDateTime(d.approvedAt)}</Descriptions.Item>}
            {d.note && <Descriptions.Item label="Ghi chú" span={2}>{d.note}</Descriptions.Item>}
          </Descriptions>
          <Table rowKey="id" size="small" pagination={false} dataSource={d.lines} scroll={{ x: 760 }}
            columns={[
              { title: 'Hàng hoá', dataIndex: 'name', render: (v: string, l) => <>{v}{l.variant && <Typography.Text type="secondary"> · {l.variant}</Typography.Text>}</> },
              { title: 'Mã SKU', dataIndex: 'skuCode', render: (v: string | null) => v ?? '—' },
              { title: 'SL', dataIndex: 'quantity', align: 'right', render: formatNumber },
              { title: 'Đơn giá', dataIndex: 'unitPrice', align: 'right', render: formatPrice },
              { title: 'Chiết khấu', dataIndex: 'discountAmount', align: 'right', render: formatPrice },
              { title: 'VAT', dataIndex: 'vatRateBp', align: 'right', render: (v: number) => `${v / 100}%` },
              { title: 'Thành tiền', dataIndex: 'lineTotal', align: 'right', render: formatPrice },
              ...(d.status === 'Approved' ? [{ title: 'Giá vốn', dataIndex: 'unitCost', align: 'right' as const, render: (v: number) => formatPrice(Math.round(v)) }] : []),
            ]}
            summary={() => (
              <Table.Summary.Row>
                <Table.Summary.Cell index={0} colSpan={6} align="right">
                  Tiền hàng {formatPrice(d.subtotal)} · Chiết khấu {formatPrice(d.discountTotal)} · VAT {formatPrice(d.vatTotal)}
                </Table.Summary.Cell>
                <Table.Summary.Cell index={1} align="right"><b>{formatPrice(d.total)}</b></Table.Summary.Cell>
              </Table.Summary.Row>
            )} />
        </Space>
      )}
    </Drawer>
  )
}

interface LineRow {
  key: string
  sku: SkuOption | null
  quantity: number
  unitPrice: number
  discountAmount: number
  vatPercent: number
}

let lineSeq = 0
const blankLine = (): LineRow => ({ key: `l${++lineSeq}`, sku: null, quantity: 1, unitPrice: 0, discountAmount: 0, vatPercent: 0 })

const SkuSelect = ({ shopId, value, onPick }: { shopId: string; value: SkuOption | null; onPick: (s: SkuOption) => void }) => {
  const [q, setQ] = useState('')
  const found = useQuery({ queryKey: ['sku-lookup', shopId, q], queryFn: () => stockApi.skus(shopId, q), placeholderData: keepPreviousData })
  const options = useMemo(() => {
    const items = found.data ?? []
    const all = value && !items.some((s) => s.skuId === value.skuId) ? [value, ...items] : items
    return all.map((s) => ({
      value: s.skuId,
      label: `${s.name}${s.variant ? ` · ${s.variant}` : ''}${s.skuCode ? ` (${s.skuCode})` : ''} — tồn ${formatNumber(s.available)}`,
      sku: s,
    }))
  }, [found.data, value])
  return (
    <Select showSearch filterOption={false} style={{ width: '100%' }} placeholder="Tìm theo tên, mã SKU hoặc quét mã vạch" value={value?.skuId}
      onSearch={setQ} loading={found.isFetching} options={options}
      onChange={(_, o) => { const opt = Array.isArray(o) ? o[0] : o; if (opt) onPick((opt as { sku: SkuOption }).sku) }} />
  )
}

const DocumentEditor = ({ shopId, kinds, id, onClose, onSaved }: {
  shopId: string; kinds: StockKind[]; id: string | null; onClose: () => void; onSaved: (id: string) => void
}) => {
  const { message } = App.useApp()
  const [form] = Form.useForm()
  const [kind, setKind] = useState<StockKind>(kinds[0])
  const [lines, setLines] = useState<LineRow[]>([blankLine()])
  const [saving, setSaving] = useState(false)
  const [partnerQ, setPartnerQ] = useState('')
  const [sourceQ, setSourceQ] = useState('')
  const sourceKind = sourceKindOf(kind)
  const existing = useQuery({
    queryKey: ['stock-document', shopId, id], enabled: !!id, queryFn: async () => {
      const d = await stockApi.get(shopId, id as string)
      setKind(d.kind)
      form.setFieldsValue({
        documentDate: dayjs(d.documentDate), partnerId: d.partnerId ?? undefined, branchId: d.branchId ?? undefined, shelfId: d.shelfId ?? undefined,
        note: d.note ?? undefined, sourceDocumentId: d.sourceDocumentId ?? undefined, staffId: d.staffId ?? undefined,
      })
      setLines(d.lines.map((l) => ({
        key: l.id,
        sku: { skuId: l.skuId, productId: l.productId, name: l.name, variant: l.variant, skuCode: l.skuCode, barcode: l.barcode, price: l.unitPrice, stock: 0, available: 0, averageCost: l.unitCost },
        quantity: l.quantity, unitPrice: l.unitPrice, discountAmount: l.discountAmount, vatPercent: l.vatRateBp / 100,
      })))
      return d
    },
  })
  const partners = useQuery({
    queryKey: ['partners-pick', shopId, partnerQ, supplierSide(kind)],
    queryFn: () => partnersApi.list(shopId, { keyword: partnerQ || undefined, type: supplierSide(kind) ? 'Supplier' : 'Customer', isActive: true }, 1, 20),
    placeholderData: keepPreviousData,
  })
  const sources = useQuery({
    queryKey: ['stock-sources', shopId, sourceKind, sourceQ], enabled: sourceKind !== null, placeholderData: keepPreviousData,
    queryFn: () => stockApi.list(shopId, { kind: sourceKind as StockKind, status: 'Approved', q: sourceQ || undefined }, 1, 20),
  })
  // Picking the source fills its partner and its lines; the shop then lowers the quantities to what comes back
  const pickSource = async (sourceId?: string) => {
    if (!sourceId) return
    try {
      const d = await stockApi.get(shopId, sourceId)
      form.setFieldValue('partnerId', d.partnerId ?? undefined)
      setLines(d.lines.map((l) => ({
        key: `l${++lineSeq}`,
        sku: { skuId: l.skuId, productId: l.productId, name: l.name, variant: l.variant, skuCode: l.skuCode, barcode: l.barcode, price: l.unitPrice, stock: 0, available: 0, averageCost: l.unitCost },
        quantity: l.quantity, unitPrice: l.unitPrice, discountAmount: 0, vatPercent: l.vatRateBp / 100,
      })))
    } catch (e) {
      void message.error(errorOf(e))
    }
  }
  const logistics = useQuery({ queryKey: ['logistics', shopId], queryFn: () => logisticsApi.get(shopId) })
  const shelves = useQuery({ queryKey: ['shelves', shopId], queryFn: () => masterDataApi.list(shopId, 'shelf', { page: 1, pageSize: 100, isActive: true }) })
  const sellers = useQuery({ queryKey: ['stock-sellers', shopId], enabled: kind === 'SalesInvoice', queryFn: () => stockApi.sellers(shopId) })

  const update = (key: string, patch: Partial<LineRow>) => setLines((cur) => cur.map((l) => (l.key === key ? { ...l, ...patch } : l)))
  const lineTotal = (l: LineRow) => {
    const net = Math.max(0, l.quantity * l.unitPrice - l.discountAmount)
    return net + Math.round((net * l.vatPercent) / 100)
  }
  const total = lines.reduce((s, l) => s + lineTotal(l), 0)

  const save = async () => {
    const v = await form.validateFields()
    const ready = lines.filter((l) => l.sku)
    if (ready.length === 0) { void message.error('Phiếu phải có ít nhất một dòng hàng.'); return }
    const body: StockDocumentInput = {
      kind,
      documentDate: v.documentDate ? (v.documentDate as dayjs.Dayjs).format('YYYY-MM-DD') : null,
      partnerId: v.partnerId ?? null,
      sourceDocumentId: sourceKind ? v.sourceDocumentId ?? null : null,
      // Sales: the staff chosen (empty = whoever saves it); a customer return takes the staff of its sale on the server
      staffId: kind === 'SalesInvoice' ? v.staffId ?? null : null,
      branchId: v.branchId ?? null,
      shelfId: v.shelfId ?? null,
      note: v.note ?? null,
      lines: ready.map((l) => ({
        skuId: (l.sku as SkuOption).skuId, quantity: l.quantity, unitPrice: l.unitPrice, discountAmount: l.discountAmount, vatRateBp: Math.round(l.vatPercent * 100),
      })),
    }
    setSaving(true)
    try {
      const r = id ? await stockApi.update(shopId, id, body) : await stockApi.create(shopId, body)
      void message.success(r.message)
      onSaved(r.data)
    } catch (e) {
      void message.error(errorOf(e))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Drawer open width={980} onClose={onClose} title={id ? `Sửa ${existing.data?.number ?? 'phiếu'}` : `Lập ${STOCK_KIND_LABELS[kind].toLowerCase()}`}
      extra={<Button type="primary" loading={saving} onClick={() => void save()} data-testid="stock-save">Lưu phiếu</Button>}>
      <Form form={form} layout="vertical" initialValues={{ documentDate: dayjs() }}>
        <Space wrap align="start">
          {kinds.length > 1 && !id && (
            <Form.Item label="Loại phiếu">
              <Select style={{ width: 200 }} value={kind} onChange={(k: StockKind) => { setKind(k); form.setFieldsValue({ partnerId: undefined, sourceDocumentId: undefined }) }}
                options={kinds.map((k) => ({ value: k, label: STOCK_KIND_LABELS[k] }))} />
            </Form.Item>
          )}
          <Form.Item name="documentDate" label="Ngày chứng từ"><DatePicker format="DD/MM/YYYY" allowClear={false} /></Form.Item>
          {sourceKind && (
            <Form.Item name="sourceDocumentId" label={sourceKind === 'SalesInvoice' ? 'Phiếu xuất bán gốc' : 'Phiếu nhập gốc'}
              rules={[{ required: true, message: 'Vui lòng chọn phiếu gốc.' }]}>
              <Select showSearch allowClear filterOption={false} style={{ width: 260 }} onSearch={setSourceQ} data-testid="stock-source"
                placeholder="Tìm số phiếu / đối tác" onChange={(v?: string) => void pickSource(v)}
                options={[
                  ...(existing.data?.sourceDocumentId && !(sources.data?.items ?? []).some((x) => x.id === existing.data?.sourceDocumentId)
                    ? [{ value: existing.data.sourceDocumentId, label: existing.data.sourceNumber ?? existing.data.sourceDocumentId }] : []),
                  ...(sources.data?.items ?? []).map((x) => ({
                    value: x.id, label: `${x.number} · ${formatDate(x.documentDate)}${x.partnerName ? ` · ${x.partnerName}` : ''}`,
                  })),
                ]} />
            </Form.Item>
          )}
          <Form.Item name="partnerId" label={supplierSide(kind) ? 'Nhà cung cấp' : 'Khách hàng'}
            rules={supplierSide(kind) ? [{ required: true, message: 'Vui lòng chọn nhà cung cấp.' }] : []}>
            <Select showSearch allowClear filterOption={false} style={{ width: 280 }} onSearch={setPartnerQ} placeholder={supplierSide(kind) ? 'Chọn nhà cung cấp' : 'Khách lẻ'}
              options={(partners.data?.items ?? []).map((p) => ({ value: p.id, label: `${p.code} · ${p.name}` }))} />
          </Form.Item>
          {kind === 'SalesInvoice' && (
            <Form.Item name="staffId" label="Nhân viên bán" tooltip="Doanh thu của phiếu tính cho nhân viên này; để trống là người lập phiếu.">
              <Select allowClear showSearch optionFilterProp="label" style={{ width: 220 }} placeholder="Người lập phiếu" data-testid="stock-staff"
                options={(sellers.data ?? []).map((s) => ({ value: s.userId, label: s.name }))} />
            </Form.Item>
          )}
          {kind === 'CustomerReturn' && <Form.Item label="Nhân viên bán"><span>Theo phiếu xuất bán gốc</span></Form.Item>}
          <Form.Item name="branchId" label="Chi nhánh / kho">
            <Select allowClear style={{ width: 200 }} placeholder="Kho mặc định"
              options={(logistics.data?.warehouses ?? []).map((w) => ({ value: w.id, label: w.name }))} />
          </Form.Item>
          <Form.Item name="shelfId" label="Kệ hàng">
            <Select allowClear style={{ width: 180 }} options={(shelves.data?.items ?? []).map((s) => ({ value: s.id, label: s.name }))} />
          </Form.Item>
        </Space>
        <Form.Item name="note" label="Ghi chú"><Input.TextArea rows={2} maxLength={500} /></Form.Item>
      </Form>
      <Table<LineRow> rowKey="key" size="small" pagination={false} dataSource={lines} scroll={{ x: 900 }}
        columns={[
          {
            title: 'Hàng hoá', key: 'sku', width: 340,
            render: (_, l) => <SkuSelect shopId={shopId} value={l.sku}
              onPick={(s) => update(l.key, { sku: s, unitPrice: kind === 'Receipt' ? Math.round(s.averageCost) : s.price })} />,
          },
          { title: 'SL', key: 'q', render: (_, l) => <InputNumber min={1} max={1_000_000} value={l.quantity} onChange={(v) => update(l.key, { quantity: v ?? 1 })} /> },
          {
            title: 'Đơn giá', key: 'p',
            render: (_, l) => <InputNumber min={0} step={1000} style={{ width: 130 }} value={l.unitPrice} onChange={(v) => update(l.key, { unitPrice: v ?? 0 })}
              formatter={(v) => `${v}`.replace(/\B(?=(\d{3})+(?!\d))/g, '.')} parser={(v) => Number((v ?? '').replace(/\./g, ''))} />,
          },
          {
            title: 'Chiết khấu', key: 'd',
            render: (_, l) => <InputNumber min={0} step={1000} style={{ width: 120 }} value={l.discountAmount} onChange={(v) => update(l.key, { discountAmount: v ?? 0 })} />,
          },
          {
            title: 'VAT (%)', key: 'v',
            render: (_, l) => <Select style={{ width: 80 }} value={l.vatPercent} onChange={(v: number) => update(l.key, { vatPercent: v })}
              options={[0, 5, 8, 10].map((x) => ({ value: x, label: `${x}%` }))} />,
          },
          { title: 'Thành tiền', key: 't', align: 'right', render: (_, l) => formatPrice(lineTotal(l)) },
          {
            title: '', key: 'x',
            render: (_, l) => <Button type="text" danger icon={<DeleteOutlined aria-hidden />} aria-label="Bỏ dòng" data-confirm="local"
              onClick={() => setLines((cur) => (cur.length > 1 ? cur.filter((x) => x.key !== l.key) : cur))} />,
          },
        ]}
        footer={() => (
          <Space style={{ justifyContent: 'space-between', width: '100%' }}>
            <Button icon={<PlusOutlined aria-hidden />} onClick={() => setLines((cur) => [...cur, blankLine()])}>Thêm dòng</Button>
            <Typography.Text strong>Tổng cộng: {formatPrice(total)}</Typography.Text>
          </Space>
        )} />
    </Drawer>
  )
}

export default StockDocumentsPage
