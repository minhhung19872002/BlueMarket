import { useState } from 'react'
import { Col, DatePicker, Row, Space, Statistic, Table, Tag, Typography } from 'antd'
import { useQuery } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import { giftFinanceApi, type GiftSettlement } from '../api/finance'
import { formatPrice } from '../lib/money'
import { formatDate, formatDateTime, vnTodayIso } from '../lib/datetime'

/**
 * Spec 7.1, seller side: what the shop took through Công đoàn gift vouchers in a period (spent − refunded on cancels and
 * returns) and the settlement periods TLĐ closed for it, with the payment reference once paid.
 */
const GiftSettlementPanel = ({ shopId }: { shopId: string }) => {
  // Vietnam calendar month to date, as on the other finance tabs
  const [period, setPeriod] = useState<[Dayjs, Dayjs]>(() => [dayjs(`${vnTodayIso().slice(0, 8)}01`), dayjs(vnTodayIso())])
  const [page, setPage] = useState(1)
  const from = period[0].format('YYYY-MM-DD')
  const to = period[1].format('YYYY-MM-DD')
  const summary = useQuery({ queryKey: ['finance', shopId, 'gift', from, to], queryFn: () => giftFinanceApi.summary(shopId, from, to) })
  const settlements = useQuery({ queryKey: ['finance', shopId, 'gift-settlements', page], queryFn: () => giftFinanceApi.settlements(shopId, page) })
  const s = summary.data

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }} data-testid="gift-settlement-panel">
      <Space wrap>
        <Typography.Text>Kỳ xem</Typography.Text>
        <DatePicker.RangePicker value={period} onChange={(v) => v?.[0] && v[1] && setPeriod([v[0], v[1]])} format="DD/MM/YYYY" allowClear={false} />
        {s?.settlementId && (
          <Tag color={s.settlementPaid ? 'green' : 'gold'}>{s.settlementPaid ? 'Kỳ này đã được thanh toán' : 'Kỳ này đã đối soát, chờ thanh toán'}</Tag>
        )}
      </Space>
      <Row gutter={16}>
        <Col xs={12} md={6}><Statistic title="Khách trả bằng phiếu" value={s ? formatPrice(s.spent) : '—'} loading={summary.isLoading} /></Col>
        <Col xs={12} md={6}><Statistic title="Hoàn lại phiếu (huỷ / trả hàng)" value={s ? formatPrice(s.refunded) : '—'} loading={summary.isLoading} /></Col>
        <Col xs={12} md={6}><Statistic title="Thực nhận từ phiếu" value={s ? formatPrice(s.net) : '—'} loading={summary.isLoading} /></Col>
        <Col xs={12} md={6}><Statistic title="Số đơn" value={s?.orders ?? '—'} loading={summary.isLoading} /></Col>
      </Row>
      <Typography.Title level={5} style={{ margin: 0 }}>Các kỳ đối soát với Ban tổ chức</Typography.Title>
      <Table<GiftSettlement> scroll={{ x: 'max-content' }}
        rowKey="id"
        loading={settlements.isLoading}
        dataSource={settlements.data?.items ?? []}
        locale={{ emptyText: 'Ban tổ chức chưa lập kỳ đối soát nào cho shop' }}
        pagination={settlements.data && settlements.data.totalCount > settlements.data.pageSize
          ? { current: page, total: settlements.data.totalCount, pageSize: settlements.data.pageSize, onChange: setPage } : false}
        columns={[
          { title: 'Kỳ', render: (_, r) => `${formatDate(r.periodFrom)} – ${formatDate(r.periodTo)}` },
          { title: 'Số đơn', dataIndex: 'orders' },
          { title: 'Khách trả bằng phiếu', dataIndex: 'spent', render: formatPrice },
          { title: 'Hoàn lại', dataIndex: 'refunded', render: (v: number) => (v ? `−${formatPrice(v)}` : '') },
          { title: 'Phải thanh toán cho shop', dataIndex: 'net', render: formatPrice },
          {
            title: 'Trạng thái',
            render: (_, r) => (r.isPaid
              ? <Tag color="green">Đã thanh toán{r.paidAt ? ` ${formatDateTime(r.paidAt)}` : ''}</Tag>
              : <Tag color="gold">Chờ thanh toán</Tag>),
          },
          { title: 'Chứng từ', dataIndex: 'paymentReference', render: (v: string | null) => v ?? '' },
        ]}
      />
    </Space>
  )
}

export default GiftSettlementPanel
