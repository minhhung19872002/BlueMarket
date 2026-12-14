import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Alert, App, Button, Card, Col, DatePicker, Drawer, Input, Row, Segmented, Space, Statistic, Table, Tabs, Tag, Typography } from 'antd'
import { DownloadOutlined } from '@ant-design/icons'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { ApiError } from '../api/http'
import { saveBlob } from '../api/productQr'
import { PARTNER_TYPE_LABELS } from '../api/partners'
import { booksApi, type DebtRow, type DebtSide, type DebtTop } from '../api/books'
import { addDaysIso, formatDate, vnTodayIso } from '../lib/datetime'
import { formatNumber, formatPrice } from '../lib/money'

const PAGE_SIZES = ['10', '20', '50', '100']
const errorOf = (e: unknown) => (e instanceof ApiError ? e.message : 'Không tải được dữ liệu.')
const signed = (v: number) => (v > 0 ? `Phải thu ${formatPrice(v)}` : v < 0 ? `Phải trả ${formatPrice(-v)}` : formatPrice(0))

/** UC22 tổng hợp công nợ: balance per partner over a period, the detailed ledger, top / overdue / over-limit statistics, Excel. */
const DebtsPage = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const [params, setParams] = useSearchParams()
  const from = params.get('from') ?? addDaysIso(vnTodayIso(), -29)
  const to = params.get('to') ?? vnTodayIso()
  const q = params.get('q') ?? undefined
  const side = (params.get('side') as DebtSide | null) ?? 'All'
  const page = Number(params.get('page') ?? 1)
  const pageSize = Number(params.get('pageSize') ?? 20)
  const tab = params.get('tab') ?? 'list'
  const [detail, setDetail] = useState<string | null>(null)
  const setParam = (patch: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) if (v) next.set(k, v); else next.delete(k)
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }
  const data = useQuery({
    queryKey: ['debts', shopId, from, to, q, side, page, pageSize], enabled: tab === 'list',
    queryFn: () => booksApi.debts(shopId, from, to, q, side, page, pageSize), placeholderData: keepPreviousData,
  })
  const d = data.data
  const exportSheet = async () => {
    try { saveBlob(await booksApi.exportDebts(shopId, from, to, q, side), `cong-no-${from}-${to}.xlsx`) } catch (e) { void message.error(errorOf(e)) }
  }

  return (
    <Card title="Tổng hợp công nợ" extra={<Button icon={<DownloadOutlined aria-hidden />} onClick={() => void exportSheet()}>Xuất Excel</Button>}>
      <Tabs activeKey={tab} onChange={(k) => setParam({ tab: k })} items={[
        {
          key: 'list', label: 'Công nợ theo đối tác', children: (
            <Space direction="vertical" style={{ width: '100%' }}>
              <Space wrap>
                <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={[dayjs(from), dayjs(to)]}
                  onChange={(v) => v?.[0] && v[1] && setParam({ from: v[0].format('YYYY-MM-DD'), to: v[1].format('YYYY-MM-DD') })} />
                <Input.Search allowClear placeholder="Tên, mã, SĐT đối tác" defaultValue={q} style={{ width: 240 }}
                  onSearch={(v) => setParam({ q: v.trim() || undefined })} />
                <Segmented<DebtSide> value={side} onChange={(v) => setParam({ side: v === 'All' ? undefined : v })}
                  options={[{ value: 'All', label: 'Tất cả' }, { value: 'Receivable', label: 'Phải thu' }, { value: 'Payable', label: 'Phải trả' }]} />
              </Space>
              {data.isError && <Alert type="error" showIcon message={errorOf(data.error)} />}
              {d && (
                <Row gutter={12}>
                  <Col xs={12} md={6}><Card size="small"><Statistic title="Nợ đầu kỳ" value={formatPrice(d.totalOpening)} /></Card></Col>
                  <Col xs={12} md={6}><Card size="small"><Statistic title="Phát sinh tăng / giảm" value={`${formatNumber(d.totalIncrease)} / ${formatNumber(d.totalDecrease)}`} /></Card></Col>
                  <Col xs={12} md={6}><Card size="small"><Statistic title="Phải thu cuối kỳ" value={formatPrice(d.totalReceivable)} /></Card></Col>
                  <Col xs={12} md={6}><Card size="small"><Statistic title="Phải trả cuối kỳ" value={formatPrice(d.totalPayable)} /></Card></Col>
                </Row>
              )}
              <Table<DebtRow> rowKey="id" size="middle" loading={data.isLoading} dataSource={d?.rows.items ?? []} scroll={{ x: 900 }}
                pagination={{
                  current: page, pageSize, total: d?.rows.totalCount ?? 0, showSizeChanger: true, pageSizeOptions: PAGE_SIZES,
                  showTotal: (t) => `${formatNumber(t)} đối tác`, onChange: (p, s) => setParam({ page: String(p), pageSize: String(s) }),
                }}
                columns={[
                  { title: 'Mã', dataIndex: 'code' },
                  { title: 'Đối tác', dataIndex: 'name', render: (v: string, r) => <Button type="link" onClick={() => setDetail(r.id)}>{v}</Button> },
                  { title: 'Loại', dataIndex: 'type', render: (v: keyof typeof PARTNER_TYPE_LABELS) => PARTNER_TYPE_LABELS[v] },
                  { title: 'Nợ đầu kỳ', dataIndex: 'opening', align: 'right', render: formatPrice },
                  { title: 'Phát sinh tăng', dataIndex: 'increase', align: 'right', render: formatPrice },
                  { title: 'Phát sinh giảm', dataIndex: 'decrease', align: 'right', render: formatPrice },
                  {
                    title: 'Cuối kỳ', dataIndex: 'closing', align: 'right',
                    render: (v: number, r) => <Space size={4}>{signed(v)}{r.overLimit && <Tag color="red">Vượt hạn mức</Tag>}</Space>,
                  },
                ]} />
            </Space>
          ),
        },
        { key: 'stats', label: 'Thống kê', children: tab === 'stats' && <DebtStatsView shopId={shopId} onOpen={setDetail} /> },
      ]} />
      {detail && <DebtDetailDrawer shopId={shopId} partnerId={detail} from={from} to={to} onClose={() => setDetail(null)} />}
    </Card>
  )
}

const DebtStatsView = ({ shopId, onOpen }: { shopId: string; onOpen: (id: string) => void }) => {
  const stats = useQuery({ queryKey: ['debt-stats', shopId], queryFn: () => booksApi.debtStats(shopId) })
  const s = stats.data
  const top = (title: string, rows: DebtTop[]) => (
    <Card size="small" title={title}>
      <Table<DebtTop> scroll={{ x: 'max-content' }} rowKey="partnerId" size="small" pagination={false} dataSource={rows} locale={{ emptyText: 'Không có' }}
        columns={[
          { title: 'Đối tác', dataIndex: 'name', render: (v: string, r) => <Button type="link" onClick={() => onOpen(r.partnerId)}>{r.code} · {v}</Button> },
          { title: 'Số tiền', dataIndex: 'amount', align: 'right', render: formatPrice },
          { title: 'Hạn mức', dataIndex: 'debtLimit', align: 'right', render: (v: number | null) => (v === null ? '—' : formatPrice(v)) },
        ]} />
    </Card>
  )
  if (stats.isError) return <Alert type="error" showIcon message={errorOf(stats.error)} />
  if (!s) return null
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Row gutter={12}>
        <Col xs={24} md={8}><Card size="small"><Statistic title="Tổng phải thu" value={formatPrice(s.totalReceivable)} /></Card></Col>
        <Col xs={24} md={8}><Card size="small"><Statistic title="Tổng phải trả" value={formatPrice(s.totalPayable)} /></Card></Col>
        <Col xs={24} md={8}><Card size="small"><Statistic title={`Nợ quá hạn (quá ${s.dueDays} ngày)`} value={formatPrice(s.totalOverdue)} /></Card></Col>
      </Row>
      <Row gutter={[12, 12]}>
        <Col xs={24} lg={12}>{top('Khách nợ nhiều nhất', s.topReceivable)}</Col>
        <Col xs={24} lg={12}>{top('Nợ nhà cung cấp nhiều nhất', s.topPayable)}</Col>
        <Col xs={24} lg={12}>{top('Nợ quá hạn', s.overdue)}</Col>
        <Col xs={24} lg={12}>{top('Vượt hạn mức công nợ', s.overLimit)}</Col>
      </Row>
    </Space>
  )
}

const DebtDetailDrawer = ({ shopId, partnerId, from, to, onClose }: { shopId: string; partnerId: string; from: string; to: string; onClose: () => void }) => {
  const detail = useQuery({ queryKey: ['debt-detail', shopId, partnerId, from, to], queryFn: () => booksApi.debtDetail(shopId, partnerId, from, to) })
  const d = detail.data
  return (
    <Drawer open width={820} onClose={onClose} title={d ? `Sổ chi tiết công nợ — ${d.code} · ${d.name}` : 'Sổ chi tiết công nợ'}>
      {detail.isError && <Alert type="error" showIcon message={errorOf(detail.error)} />}
      {d && (
        <Space direction="vertical" style={{ width: '100%' }}>
          <Typography.Text>Từ {formatDate(from)} đến {formatDate(to)} · Đầu kỳ: <b>{signed(d.opening)}</b> · Cuối kỳ: <b>{signed(d.closing)}</b></Typography.Text>
          <Table scroll={{ x: 'max-content' }} rowKey="id" size="small" pagination={false} dataSource={d.entries}
            columns={[
              { title: 'Ngày', dataIndex: 'entryDate', render: (v: string) => formatDate(v) },
              { title: 'Chứng từ', dataIndex: 'number' },
              { title: 'Diễn giải', dataIndex: 'description' },
              { title: 'Tăng', dataIndex: 'increase', align: 'right', render: (v: number) => (v ? formatPrice(v) : '') },
              { title: 'Giảm', dataIndex: 'decrease', align: 'right', render: (v: number) => (v ? formatPrice(v) : '') },
              { title: 'Số dư', dataIndex: 'balance', align: 'right', render: signed },
            ]} />
        </Space>
      )}
    </Drawer>
  )
}

export default DebtsPage
