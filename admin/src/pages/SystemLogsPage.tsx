import { useState } from 'react'
import { Alert, Button, DatePicker, Input, Select, Space, Table, Tabs, Typography } from 'antd'
import { useQuery } from '@tanstack/react-query'
import type { Dayjs } from 'dayjs'
import AuditLogsPage from './AuditLogsPage'
import { ApiError } from '../api/http'
import { systemLogsApi, type SystemLogEntry, type SystemLogFilter, type SystemLogLevel, type SystemLogSource } from '../api/oversight'
import { formatDateTime } from '../lib/datetime'
import { P, can } from '../permissions'

const SOURCE_LABEL: Record<string, string> = { db: 'CSDL', host: 'Máy chủ', gateway: 'Cổng Nginx', app: 'Phần mềm' }

/** One Loki-backed tab: filters only (the server builds the query), at most 7 days and 1000 lines per search. */
const LogTab = ({ source, userHint }: { source: SystemLogSource; userHint: string }) => {
  const [range, setRange] = useState<[Dayjs | null, Dayjs | null] | null>(null)
  const [user, setUser] = useState('')
  const [level, setLevel] = useState<SystemLogLevel | undefined>()
  const [keyword, setKeyword] = useState('')
  const [limit, setLimit] = useState(200)
  // The search runs when "Tra cứu" is pressed (each search is journaled), not on every keystroke
  const [submitted, setSubmitted] = useState<SystemLogFilter | null>(null)

  const result = useQuery({
    queryKey: ['system-logs', source, submitted],
    queryFn: () => systemLogsApi.search(source, submitted!),
    enabled: submitted !== null,
    retry: false,
  })

  const search = () => setSubmitted({
    from: range?.[0]?.toISOString(),
    to: range?.[1]?.toISOString(),
    user: user.trim() || undefined,
    level,
    keyword: keyword.trim() || undefined,
    limit,
  })

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Space wrap>
        <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" value={range} onChange={setRange}
          placeholder={['Từ (mặc định 1 giờ trước)', 'Đến (bây giờ)']} />
        <Input placeholder={userHint} allowClear style={{ width: 200 }} value={user} maxLength={64} onChange={(e) => setUser(e.target.value)} />
        <Select placeholder="Mức" allowClear style={{ width: 160 }} value={level} onChange={setLevel}
          options={[{ value: 'Warning', label: 'Cảnh báo trở lên' }, { value: 'Error', label: 'Lỗi' }]} />
        <Input placeholder="Từ khoá" allowClear style={{ width: 220 }} value={keyword} maxLength={100}
          onChange={(e) => setKeyword(e.target.value)} onPressEnter={search} />
        <Select style={{ width: 130 }} value={limit} onChange={setLimit}
          options={[100, 200, 500, 1000].map((n) => ({ value: n, label: `${n} dòng` }))} />
        <Button type="primary" onClick={search} loading={result.isFetching} data-testid={`log-search-${source}`}>Tra cứu</Button>
      </Space>
      <Typography.Text type="secondary">
        Mỗi lần tra cứu tối đa 7 ngày và 1000 dòng; số điện thoại, mã OTP, token đã được che trước khi lưu. Mỗi lần tra cứu được ghi vào nhật ký thao tác.
      </Typography.Text>
      {result.isError && (
        <Alert type="error" showIcon message={result.error instanceof ApiError ? result.error.message : 'Không tra cứu được nhật ký.'} />
      )}
      {result.data && (
        <Alert type="info" showIcon message={<>Câu truy vấn hệ thống đã dựng: <Typography.Text code copyable>{result.data.query}</Typography.Text></>}
          description={`${formatDateTime(result.data.from)} – ${formatDateTime(result.data.to)} · ${result.data.entries.length} dòng`} />
      )}
      <Table<SystemLogEntry> scroll={{ x: 'max-content' }}
        rowKey={(e, i) => `${e.time}-${i}`}
        size="small"
        loading={result.isFetching}
        dataSource={result.data?.entries}
        locale={{ emptyText: submitted ? 'Không có dòng nhật ký nào khớp bộ lọc.' : 'Chọn bộ lọc rồi bấm Tra cứu.' }}
        pagination={{ pageSize: 50, showSizeChanger: false }}
        columns={[
          { title: 'Thời điểm', dataIndex: 'time', width: 170, render: (v: string) => formatDateTime(v) },
          { title: 'Nguồn', dataIndex: 'source', width: 110, render: (v: string | null) => (v ? SOURCE_LABEL[v] ?? v : '—') },
          { title: 'Tiến trình / máy', dataIndex: 'origin', width: 200, render: (v: string | null) => v ?? '—' },
          { title: 'Nội dung', dataIndex: 'line', render: (v: string) => <pre className="log-line" style={{ margin: 0, whiteSpace: 'pre-wrap', wordBreak: 'break-all' }}>{v}</pre> },
        ]}
      />
    </Space>
  )
}

/**
 * HSMT Chương V 3.1 — "Nhật ký hệ thống" for TLĐ: the software journal (iam.audit_logs), the database log and the server
 * log (SSH, sudo, Nginx gateway) gathered by Grafana Alloy into Loki.
 */
const SystemLogsPage = ({ permissions }: { permissions: readonly string[] }) => (
  <Space direction="vertical" size="middle" style={{ width: '100%' }}>
    <Typography.Title level={3} style={{ margin: 0 }}>Nhật ký hệ thống</Typography.Title>
    <Tabs
      destroyInactiveTabPane
      items={[
        {
          key: 'software',
          label: 'Nhật ký phần mềm',
          children: can(permissions, P.AuditLogView)
            ? <AuditLogsPage embedded />
            : <Alert type="info" showIcon message="Cần thêm quyền Xem nhật ký thao tác để xem tab này." />,
        },
        { key: 'db', label: 'Nhật ký CSDL', children: <LogTab source="db" userHint="Tài khoản CSDL (VD: nguyenvana)" /> },
        { key: 'host', label: 'Nhật ký máy chủ', children: <LogTab source="host" userHint="Tài khoản máy chủ / IP" /> },
      ]}
    />
  </Space>
)

export default SystemLogsPage
