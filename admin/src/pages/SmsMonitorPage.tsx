import { useState } from 'react'
import { Alert, Card, Col, DatePicker, Progress, Row, Select, Space, Statistic, Table, Tag } from 'antd'
import dayjs from 'dayjs'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRealtimeEvent } from '../lib/realtime'
import { SMS_STATUS_LABEL, smsApi, type SmsMessageRow, type SmsStatus } from '../api/sms'
import { addDaysIso, formatDateTime, formatIsoDay, vnTodayIso } from '../lib/datetime'
import { formatNumber } from '../lib/money'
import DataTable from '../components/DataTable'
import ReportChart from '../components/ReportChart'
import { P, can } from '../permissions'

const STATUS_COLOR: Record<SmsStatus, string> = { Queued: 'default', Sent: 'blue', Delivered: 'green', Failed: 'red' }
const seconds = (ms: number | null | undefined) => (ms == null ? '—' : `${formatNumber(Math.round(ms / 100) / 10)} giây`)
const percent = (part: number, whole: number) => (whole === 0 ? 0 : Math.round((part * 1000) / whole) / 10)

/** Tra cứu tin: theo số điện thoại, trạng thái, mục đích. */
const MessagesCard = ({ purposes }: { purposes: { value: string; label: string }[] }) => {
  const [phone, setPhone] = useState('')
  const [status, setStatus] = useState<SmsStatus | undefined>()
  const [purpose, setPurpose] = useState<string | undefined>()
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const messages = useQuery({
    queryKey: ['sms-messages', phone, status, purpose, page, pageSize],
    queryFn: () => smsApi.messages({ phone, status, purpose, page, pageSize }),
  })
  return (
    <DataTable<SmsMessageRow>
      header={{ title: 'Tra cứu tin nhắn', description: 'Nội dung đã che mã OTP; số điện thoại hiển thị rút gọn' }}
      search={{ value: phone, onSearch: (v) => { setPhone(v.trim()); setPage(1) }, placeholder: 'Số điện thoại', width: 200 }}
      filters={(
        <Space wrap>
          <Select allowClear placeholder="Trạng thái" style={{ width: 200 }} value={status}
            options={Object.entries(SMS_STATUS_LABEL).map(([value, label]) => ({ value, label }))} onChange={(v?: SmsStatus) => { setStatus(v); setPage(1) }} />
          <Select allowClear placeholder="Mục đích" style={{ width: 220 }} value={purpose} options={purposes}
            onChange={(v?: string) => { setPurpose(v); setPage(1) }} />
        </Space>
      )}
      onReset={() => { setPhone(''); setStatus(undefined); setPurpose(undefined); setPage(1) }}
      rowKey="id"
      loading={messages.isPending}
      fetching={messages.isFetching && !messages.isPending}
      error={messages.error}
      dataSource={messages.data?.items}
      emptyText="Không có tin nhắn phù hợp"
      paging={{ page, pageSize, total: messages.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
      columns={[
        { title: 'Thời gian', dataIndex: 'queuedAt', render: (v: string) => formatDateTime(v) },
        { title: 'Số điện thoại', dataIndex: 'phoneMasked' },
        { title: 'Mục đích', dataIndex: 'purposeLabel' },
        { title: 'Nội dung', dataIndex: 'content', width: 320 },
        {
          title: 'Trạng thái', dataIndex: 'status',
          render: (v: SmsStatus, r) => <Tag color={STATUS_COLOR[v]} title={r.error ?? undefined}>{SMS_STATUS_LABEL[v]}</Tag>,
        },
        { title: 'Độ trễ gửi', dataIndex: 'sendLatencyMs', align: 'right', render: (v: number | null) => seconds(v) },
        { title: 'Lần gửi', dataIndex: 'attempts', align: 'right' },
        { title: 'Mã nhà cung cấp', dataIndex: 'requestId', render: (v: string | null, r) => <small>{r.provider} · {v ?? '—'}</small> },
      ]}
    />
  )
}

/** SPEC 7.2: giám sát SMS — đã gửi / thành công / thất bại, theo ngày và mục đích, độ trễ, gói còn lại, số điện thoại bất thường. */
// Totals need SYS.SMS.STATS (TECH_OPS has it); looking messages up by phone needs SYS.SMS.VIEW (HSMT 3.1)
const SmsMonitorPage = ({ permissions }: { permissions: readonly string[] }) => {
  const today = vnTodayIso()
  const [range, setRange] = useState({ from: addDaysIso(today, -29), to: today })
  const canStats = can(permissions, P.SmsStats)
  const monitor = useQuery({ queryKey: ['sms-monitor', range], queryFn: () => smsApi.monitor(range), enabled: canStats })
  // HSMT 3.2.5 d: the figures re-read as soon as the server says they changed (SignalR "sms.changed")
  const queryClient = useQueryClient()
  useRealtimeEvent<{ abuse: boolean }>('sms.changed', () => {
    void queryClient.invalidateQueries({ queryKey: ['sms-monitor'] })
    void queryClient.invalidateQueries({ queryKey: ['sms-messages'] })
  })
  const m = monitor.data
  const purposes = (m?.byPurpose ?? []).map((p) => ({ value: p.purpose, label: p.label }))
  const usedPercent = m ? percent(m.packageUsed, m.packageQuota) : 0

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Space wrap>
        <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={[dayjs(range.from), dayjs(range.to)]}
          onChange={(v) => v?.[0] && v[1] && setRange({ from: v[0].format('YYYY-MM-DD'), to: v[1].format('YYYY-MM-DD') })} />
        <small>Tối đa 92 ngày</small>
      </Space>
      {monitor.error && <Alert type="error" showIcon message="Không tải được số liệu SMS." />}
      {m && m.alerts.length > 0 && (
        <Space direction="vertical" style={{ width: '100%' }} data-testid="sms-alerts">
          {m.alerts.map((a) => <Alert key={a.code} type="warning" showIcon message={a.message} />)}
        </Space>
      )}
      {m && (
        <>
          <Row gutter={[16, 16]}>
            <Col xs={12} md={6}><Card><Statistic title="Tổng tin trong kỳ" value={formatNumber(m.total)} /></Card></Col>
            <Col xs={12} md={6}>
              <Card><Statistic title="Đã tới máy" value={formatNumber(m.delivered)} suffix={<small>({percent(m.delivered, m.total)}%)</small>} /></Card>
            </Col>
            <Col xs={12} md={6}><Card><Statistic title="Đã gửi, chờ báo cáo" value={formatNumber(m.sent + m.queued)} /></Card></Col>
            <Col xs={12} md={6}>
              <Card><Statistic title="Thất bại" value={formatNumber(m.failed)} suffix={<small>({percent(m.failed, m.total)}%)</small>} /></Card>
            </Col>
            <Col xs={12} md={6}><Card><Statistic title="Độ trễ gửi trung bình" value={seconds(m.avgSendLatencyMs)} /></Card></Col>
            <Col xs={12} md={6}><Card><Statistic title="Độ trễ tới máy trung bình" value={seconds(m.avgDeliveryLatencyMs)} /></Card></Col>
            <Col xs={12} md={6}>
              <Card><Statistic title="Gửi trong 5 giây" value={`${percent(m.withinFiveSeconds, m.total)}%`} /></Card>
            </Col>
            <Col xs={12} md={6}>
              <Card>
                <Statistic title={`Gói SMS (từ ${formatIsoDay(m.packageStart)})`} value={`${formatNumber(m.packageRemaining)} tin còn lại`} />
                <Progress percent={usedPercent} status={usedPercent >= 90 ? 'exception' : 'normal'} size="small"
                  format={() => `${formatNumber(m.packageUsed)} / ${formatNumber(m.packageQuota)}`} />
              </Card>
            </Col>
          </Row>
          <Card title="Số tin theo ngày">
            <ReportChart kind="line" series="Tổng tin" series2="Thất bại"
              points={m.days.map((d) => ({ label: formatIsoDay(d.day), value: d.total, value2: d.failed }))} />
          </Card>
          <Row gutter={[16, 16]}>
            <Col xs={24} lg={14}>
              <Card title="Theo mục đích">
                <Table scroll={{ x: 'max-content' }} rowKey="purpose" size="small" dataSource={m.byPurpose} pagination={false} locale={{ emptyText: 'Chưa có tin trong kỳ' }}
                  columns={[
                    { title: 'Mục đích', dataIndex: 'label' },
                    { title: 'Tổng', dataIndex: 'total', align: 'right', render: (v: number) => formatNumber(v) },
                    { title: 'Tới máy', dataIndex: 'delivered', align: 'right', render: (v: number) => formatNumber(v) },
                    { title: 'Thất bại', dataIndex: 'failed', align: 'right', render: (v: number) => formatNumber(v) },
                  ]} />
              </Card>
            </Col>
            <Col xs={24} lg={10}>
              <Card title="Số điện thoại nhận nhiều tin bất thường (24 giờ qua)">
                <Table scroll={{ x: 'max-content' }} rowKey="phoneMasked" size="small" dataSource={m.busyPhones} pagination={false} locale={{ emptyText: 'Không có số bất thường' }}
                  columns={[
                    { title: 'Số điện thoại', dataIndex: 'phoneMasked' },
                    { title: 'Số tin', dataIndex: 'messages', align: 'right' },
                    { title: 'Gần nhất', dataIndex: 'lastAt', render: (v: string) => formatDateTime(v) },
                  ]} />
              </Card>
            </Col>
          </Row>
          <Card title="Yêu cầu OTP bất thường bị từ chối (24 giờ qua, ghi nhật ký an ninh)">
            <Table scroll={{ x: 'max-content' }} rowKey={(r) => `${r.occurredAt}|${r.target}|${r.reason}`} size="small" dataSource={m.recentAbuse} pagination={false}
              data-testid="otp-abuse" locale={{ emptyText: 'Không có yêu cầu bất thường' }}
              columns={[
                { title: 'Thời gian', dataIndex: 'occurredAt', render: (v: string) => formatDateTime(v) },
                { title: 'Số điện thoại / email', dataIndex: 'target' },
                { title: 'Lý do', dataIndex: 'reasonLabel' },
                { title: 'Địa chỉ IP', dataIndex: 'ip', render: (v: string | null) => v ?? '—' },
              ]} />
          </Card>
        </>
      )}
      {can(permissions, P.SmsMonitor) && <MessagesCard purposes={purposes} />}
    </Space>
  )
}

export default SmsMonitorPage
