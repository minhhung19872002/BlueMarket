import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Alert, Badge, Card, Col, DatePicker, Row, Segmented, Space, Statistic, Table, Tabs, Tag } from 'antd'
import { useQuery } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { ApiError } from '../api/http'
import { WARNING_LABELS, booksApi, type Granularity, type OrderWarningKind, type OrderWarnings } from '../api/books'
import { addDaysIso, formatDateTime, vnTodayIso } from '../lib/datetime'
import { formatNumber, formatPercentBp, formatPrice } from '../lib/money'
import { palette } from '../theme'

const errorOf = (e: unknown) => (e instanceof ApiError ? e.message : 'Không tải được dữ liệu.')
const SERIES_COLORS = [palette.primary, palette.secondary, palette.up, palette.primaryDark, palette.price]

/** UC27 thống kê: doanh thu của shop (chart), doanh thu nhân viên (chart + table) and orders that need attention (cảnh báo). */
const SalesStatsPage = ({ shopId }: { shopId: string }) => {
  const [tab, setTab] = useState('staff')
  return (
    <Card title="Thống kê bán hàng">
      <Tabs activeKey={tab} onChange={setTab} items={[
        { key: 'staff', label: 'Doanh số & doanh thu', children: tab === 'staff' && <StaffRevenueView shopId={shopId} /> },
        { key: 'warnings', label: 'Đơn hàng cảnh báo', children: tab === 'warnings' && <WarningsView shopId={shopId} /> },
      ]} />
    </Card>
  )
}

const StaffRevenueView = ({ shopId }: { shopId: string }) => {
  const [from, setFrom] = useState(addDaysIso(vnTodayIso(), -29))
  const [to, setTo] = useState(vnTodayIso())
  const [granularity, setGranularity] = useState<Granularity>('Day')
  const data = useQuery({ queryKey: ['staff-revenue', shopId, from, to, granularity], queryFn: () => booksApi.staffRevenue(shopId, from, to, granularity) })
  const d = data.data
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Space wrap>
        <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={[dayjs(from), dayjs(to)]}
          onChange={(v) => { if (v?.[0] && v[1]) { setFrom(v[0].format('YYYY-MM-DD')); setTo(v[1].format('YYYY-MM-DD')) } }} />
        <Segmented<Granularity> value={granularity} onChange={setGranularity}
          options={[{ value: 'Day', label: 'Ngày' }, { value: 'Week', label: 'Tuần' }, { value: 'Month', label: 'Tháng' }]} />
      </Space>
      {data.isError && <Alert type="error" showIcon message={errorOf(data.error)} />}
      {d && (
        <>
          {/* UC27 "Thống kê doanh số theo biểu đồ": invoices and net units of the same documents as the revenue (Phase 17 item 22) */}
          <Card size="small" title="Doanh số của cửa hàng (số phiếu bán, số lượng bán thuần)" data-testid="shop-sales-chart">
            <ResponsiveContainer width="100%" height={240}>
              <BarChart data={d.series.map((p) => ({ label: p.label, 'Số phiếu bán': p.invoices, 'Số lượng bán thuần': p.units }))}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey="label" />
                <YAxis tickFormatter={(v: number) => formatNumber(v)} width={60} />
                <Tooltip formatter={(v: number) => formatNumber(v)} />
                <Legend />
                <Bar dataKey="Số phiếu bán" fill={SERIES_COLORS[0]} />
                <Bar dataKey="Số lượng bán thuần" fill={SERIES_COLORS[1]} />
              </BarChart>
            </ResponsiveContainer>
          </Card>
          {/* UC27 "Thống kê doanh thu theo biểu đồ": the whole shop, every staff included (L227) */}
          <Card size="small" title="Doanh thu thuần của cửa hàng" data-testid="shop-revenue-chart">
            <ResponsiveContainer width="100%" height={240}>
              <LineChart data={d.series.map((p) => ({ label: p.label, 'Doanh thu thuần': p.total }))}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey="label" />
                <YAxis tickFormatter={(v: number) => formatNumber(v)} width={90} />
                <Tooltip formatter={(v: number) => formatPrice(v)} />
                <Legend />
                <Line type="monotone" dataKey="Doanh thu thuần" stroke={palette.primary} dot={false} />
              </LineChart>
            </ResponsiveContainer>
          </Card>
          <Card size="small" title="Doanh thu thuần theo nhân viên">
            <ResponsiveContainer width="100%" height={280}>
              <BarChart data={d.series.map((p) => ({ label: p.label, ...Object.fromEntries(d.seriesNames.map((n, i) => [n, p.values[i]])) }))}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey="label" />
                <YAxis tickFormatter={(v: number) => formatNumber(v)} width={90} />
                <Tooltip formatter={(v: number) => formatPrice(v)} />
                <Legend />
                {d.seriesNames.map((n, i) => <Bar key={n} dataKey={n} stackId="s" fill={SERIES_COLORS[i % SERIES_COLORS.length]} />)}
              </BarChart>
            </ResponsiveContainer>
          </Card>
          <Table scroll={{ x: 'max-content' }} rowKey={(r) => r.staffId ?? 'none'} size="small" pagination={false} dataSource={d.rows}
            columns={[
              { title: 'Nhân viên', dataIndex: 'name' },
              { title: 'Số phiếu bán', dataIndex: 'invoices', align: 'right', render: formatNumber },
              { title: 'Doanh thu', dataIndex: 'revenue', align: 'right', render: formatPrice },
              { title: 'Hàng trả lại', dataIndex: 'returns', align: 'right', render: formatPrice },
              { title: 'Doanh thu thuần', dataIndex: 'net', align: 'right', render: formatPrice },
              { title: 'Giá vốn', dataIndex: 'cost', align: 'right', render: formatPrice },
              { title: 'Lãi gộp', dataIndex: 'grossProfit', align: 'right', render: formatPrice },
            ]} />
        </>
      )}
    </Space>
  )
}

const WarningsView = ({ shopId }: { shopId: string }) => {
  const navigate = useNavigate()
  const [kind, setKind] = useState<OrderWarningKind | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const data = useQuery({ queryKey: ['order-warnings', shopId, kind, page, pageSize], queryFn: () => booksApi.warnings(shopId, kind, page, pageSize) })
  const d: OrderWarnings | undefined = data.data
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {data.isError && <Alert type="error" showIcon message={errorOf(data.error)} />}
      {d && (
        <>
          <Row gutter={[12, 12]}>
            {(Object.keys(WARNING_LABELS) as OrderWarningKind[]).map((k) => (
              <Col key={k} xs={12} md={8} xl={4}>
                <Card size="small" hoverable onClick={() => { setKind(kind === k ? undefined : k); setPage(1) }} data-testid={`warning-${k}`}>
                  <Statistic title={<Space>{WARNING_LABELS[k]}{kind === k && <Badge status="processing" />}</Space>} value={d.counts[k] ?? 0} />
                </Card>
              </Col>
            ))}
          </Row>
          <Table scroll={{ x: 'max-content' }} rowKey="orderId" size="small" dataSource={d.items}
            pagination={{ current: page, pageSize, total: d.total, showSizeChanger: true, pageSizeOptions: [10, 20, 50, 100],
              onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
            columns={[
              { title: 'Mã đơn', dataIndex: 'code', render: (v: string) => <a onClick={() => navigate(`/don-hang?ma=${encodeURIComponent(v)}`)}>{v}</a> },
              { title: 'Cảnh báo', dataIndex: 'kind', render: (v: OrderWarningKind) => <Tag color="orange">{WARNING_LABELS[v]}</Tag> },
              { title: 'Chi tiết', dataIndex: 'detail' },
              { title: 'Từ lúc', dataIndex: 'since', render: (v: string) => formatDateTime(v) },
            ]} />
          <Card size="small" title="Sản phẩm bị huỷ nhiều (30 ngày)">
            <Table scroll={{ x: 'max-content' }} rowKey="productId" size="small" pagination={false} dataSource={d.cancelHotspots} locale={{ emptyText: 'Không có' }}
              columns={[
                { title: 'Sản phẩm', dataIndex: 'name' },
                { title: 'Đơn huỷ', dataIndex: 'cancelled', align: 'right', render: formatNumber },
                { title: 'Tổng đơn', dataIndex: 'orders', align: 'right', render: formatNumber },
                { title: 'Tỉ lệ huỷ', dataIndex: 'cancelRateBp', align: 'right', render: formatPercentBp },
              ]} />
          </Card>
        </>
      )}
    </Space>
  )
}

export default SalesStatsPage
