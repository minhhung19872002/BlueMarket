import { useSearchParams } from 'react-router-dom'
import { Alert, App, Button, Card, DatePicker, Input, Segmented, Space, Table, Tabs, Typography } from 'antd'
import { DownloadOutlined } from '@ant-design/icons'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { ApiError } from '../api/http'
import { saveBlob } from '../api/productQr'
import { booksApi, type XntGrouping, type XntRow } from '../api/books'
import { addDaysIso, periodPresetIso, vnTodayIso } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'

const PAGE_SIZES = ['10', '20', '50', '100']
const errorOf = (e: unknown) => (e instanceof ApiError ? e.message : 'Không tải được báo cáo.')
type Preset = 'today' | 'week' | 'month' | 'quarter' | 'custom'

const presetRange = (p: Preset): [string, string] | null => (p === 'custom' ? null : periodPresetIso(p))

const GROUPS: { key: XntGrouping; label: string }[] = [
  { key: 'Total', label: 'Tổng hợp' },
  { key: 'Supplier', label: 'Theo nhà cung cấp' },
  { key: 'Category', label: 'Theo loại hàng' },
  { key: 'Product', label: 'Theo hàng hoá' },
]

/** UC26 báo cáo xuất nhập tồn: period presets, four groupings, quantities and values, Excel / PDF. */
const XntReportPage = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const [params, setParams] = useSearchParams()
  const preset = (params.get('preset') as Preset | null) ?? 'month'
  const range = presetRange(preset) ?? [params.get('from') ?? addDaysIso(vnTodayIso(), -29), params.get('to') ?? vnTodayIso()]
  const [from, to] = range
  const grouping = (params.get('group') as XntGrouping | null) ?? 'Total'
  const q = params.get('q') ?? undefined
  const page = Number(params.get('page') ?? 1)
  const pageSize = Number(params.get('pageSize') ?? 20)
  const setParam = (patch: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) if (v) next.set(k, v); else next.delete(k)
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }
  const report = useQuery({
    queryKey: ['xnt', shopId, from, to, grouping, q, page, pageSize],
    queryFn: () => booksApi.xnt(shopId, from, to, grouping, q, page, pageSize), placeholderData: keepPreviousData,
  })
  const r = report.data
  const exportAs = async (format: 'Xlsx' | 'Pdf') => {
    try { saveBlob(await booksApi.exportXnt(shopId, from, to, grouping, q, format), `xuat-nhap-ton-${from}-${to}.${format === 'Pdf' ? 'pdf' : 'xlsx'}`) }
    catch (e) { void message.error(errorOf(e)) }
  }
  const qty = (v: number) => formatNumber(v)
  const pair = (title: string, q: keyof XntRow, v: keyof XntRow) => ({
    title, children: [
      { title: 'SL', dataIndex: q, align: 'right' as const, render: qty },
      { title: 'Giá trị', dataIndex: v, align: 'right' as const, render: formatPrice },
    ],
  })

  return (
    <Card title="Báo cáo xuất nhập tồn" extra={
      <Space>
        <Button icon={<DownloadOutlined aria-hidden />} onClick={() => void exportAs('Xlsx')} data-testid="xnt-excel">Xuất Excel</Button>
        <Button icon={<DownloadOutlined aria-hidden />} onClick={() => void exportAs('Pdf')}>Xuất PDF</Button>
      </Space>
    }>
      <Space wrap style={{ marginBottom: 12 }}>
        <Segmented<Preset> value={preset} onChange={(v) => setParam({ preset: v, from: v === 'custom' ? from : undefined, to: v === 'custom' ? to : undefined })}
          options={[
            { value: 'today', label: 'Hôm nay' }, { value: 'week', label: 'Tuần này' }, { value: 'month', label: 'Tháng này' },
            { value: 'quarter', label: 'Quý này' }, { value: 'custom', label: 'Tuỳ chọn' },
          ]} />
        {preset === 'custom' && (
          <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={[dayjs(from), dayjs(to)]}
            onChange={(v) => v?.[0] && v[1] && setParam({ from: v[0].format('YYYY-MM-DD'), to: v[1].format('YYYY-MM-DD') })} />
        )}
        <Input.Search allowClear placeholder="Tên hàng, mã SKU" defaultValue={q} style={{ width: 220 }} onSearch={(v) => setParam({ q: v.trim() || undefined })} />
      </Space>
      <Tabs activeKey={grouping} onChange={(k) => setParam({ group: k })} items={GROUPS.map((g) => ({ key: g.key, label: g.label }))} />
      {r && <Typography.Text type="secondary">{r.period} · giá trị theo giá vốn bình quân</Typography.Text>}
      {report.isError && <Alert type="error" showIcon message={errorOf(report.error)} />}
      <Table<XntRow> rowKey="key" size="small" bordered loading={report.isLoading} dataSource={r?.rows.items ?? []} scroll={{ x: 1100 }}
        pagination={{
          current: page, pageSize, total: r?.rows.totalCount ?? 0, showSizeChanger: true, pageSizeOptions: PAGE_SIZES,
          onChange: (p, s) => setParam({ page: String(p), pageSize: String(s) }),
        }}
        columns={[
          { title: 'Mã', dataIndex: 'code', render: (v: string | null) => v ?? '' },
          { title: GROUPS.find((g) => g.key === grouping)?.key === 'Supplier' ? 'Nhà cung cấp' : grouping === 'Category' ? 'Loại hàng' : 'Hàng hoá', dataIndex: 'name' },
          pair('Tồn đầu', 'openingQty', 'openingValue'),
          pair('Nhập', 'inQty', 'inValue'),
          pair('Xuất', 'outQty', 'outValue'),
          pair('Tồn cuối', 'closingQty', 'closingValue'),
        ]}
        summary={() => r && (
          <Table.Summary.Row>
            <Table.Summary.Cell index={0} colSpan={2}><b>Tổng cộng</b></Table.Summary.Cell>
            {(['openingQty', 'openingValue', 'inQty', 'inValue', 'outQty', 'outValue', 'closingQty', 'closingValue'] as const).map((k, i) => (
              <Table.Summary.Cell key={k} index={i + 2} align="right"><b>{k.endsWith('Qty') ? qty(r.totals[k]) : formatPrice(r.totals[k])}</b></Table.Summary.Cell>
            ))}
          </Table.Summary.Row>
        )} />
    </Card>
  )
}

export default XntReportPage
