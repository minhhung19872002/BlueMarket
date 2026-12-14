import { useState } from 'react'
import { App, Button, DatePicker, Image, InputNumber, Modal, Select, Space, Table, Tag, Typography } from 'antd'
import { DeleteOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import { catalogApi } from '../api/catalog'
import { featuredApi, type FeaturedRow } from '../api/featured'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'
import { formatPrice } from '../lib/money'

// UC30 "Sản phẩm nổi bật": the platform's picks for the home page, in order and optionally for a period.
// When fewer than 12 are showing, the home block is topped up with best sellers.
const FeaturedProductsTab = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const list = useQuery({ queryKey: ['featured'], queryFn: featuredApi.list })
  const [adding, setAdding] = useState(false)
  const [search, setSearch] = useState('')
  const [picked, setPicked] = useState<string[]>([])
  const [range, setRange] = useState<[Dayjs | null, Dayjs | null] | null>(null)
  const candidates = useQuery({
    queryKey: ['featured-candidates', search],
    queryFn: () => catalogApi.reviewQueue({ status: 'Active', q: search || undefined, page: 1, pageSize: 20 }),
    enabled: adding,
  })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['featured'] })
  const onError = (e: unknown) => message.error(e instanceof ApiError ? e.message : 'Không lưu được.')

  const add = useMutation({
    mutationFn: () => featuredApi.add({ productIds: picked, startAt: range?.[0]?.toISOString() ?? null, endAt: range?.[1]?.toISOString() ?? null }),
    onSuccess: (r) => {
      message.success(r.message)
      setAdding(false)
      setPicked([])
      setRange(null)
      refresh()
    },
    onError,
  })
  const update = useMutation({
    mutationFn: (v: { row: FeaturedRow; sortOrder?: number; range?: [Dayjs | null, Dayjs | null] | null }) =>
      featuredApi.update(v.row.id, {
        sortOrder: v.sortOrder ?? v.row.sortOrder,
        startAt: v.range === undefined ? v.row.startAt : v.range?.[0]?.toISOString() ?? null,
        endAt: v.range === undefined ? v.row.endAt : v.range?.[1]?.toISOString() ?? null,
      }),
    onSuccess: refresh,
    onError,
  })
  const remove = useMutation({ mutationFn: featuredApi.remove, onSuccess: refresh, onError })

  return (
    <>
      <Space style={{ marginBottom: 12 }}>
        <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setAdding(true)} data-testid="featured-add">Thêm sản phẩm</Button>
        <Typography.Text type="secondary">Thứ tự nhỏ hiển thị trước. Nếu ít hơn 12 sản phẩm đang hiển thị, trang chủ tự bổ sung sản phẩm bán chạy.</Typography.Text>
      </Space>
      <Table<FeaturedRow> scroll={{ x: 'max-content' }} rowKey="id" loading={list.isLoading} dataSource={list.data ?? []} pagination={false} data-testid="featured-table"
        columns={[
          { title: 'Thứ tự', dataIndex: 'sortOrder', width: 110, render: (_, r) => (
            <InputNumber size="small" defaultValue={r.sortOrder} aria-label={`Thứ tự ${r.productName}`}
              onBlur={(e) => { const v = Number(e.target.value); if (!Number.isNaN(v) && v !== r.sortOrder) update.mutate({ row: r, sortOrder: v }) }} />
          ) },
          { title: 'Sản phẩm', key: 'product', render: (_, r) => (
            <Space>
              {r.imageUrl && <Image src={r.imageUrl} width={40} height={40} preview={false} alt="" />}
              <span>{r.productName}<br /><Typography.Text type="secondary">{r.shopName}</Typography.Text></span>
            </Space>
          ) },
          { title: 'Giá', dataIndex: 'minPrice', render: (v: number) => formatPrice(v) },
          { title: 'Thời gian hiển thị', key: 'period', render: (_, r) => (
            <DatePicker.RangePicker size="small" showTime allowEmpty={[true, true]}
              defaultValue={[r.startAt ? dayjs(r.startAt) : null, r.endAt ? dayjs(r.endAt) : null]}
              onChange={(v) => update.mutate({ row: r, range: v as [Dayjs | null, Dayjs | null] | null })} />
          ) },
          { title: 'Trạng thái', key: 'state', render: (_, r) => r.productStatus !== 'Active'
            ? <Tag color="red">SP không còn bán</Tag>
            : r.showing ? <Tag color="green">Đang hiển thị</Tag>
            : <Tag>{r.startAt && dayjs(r.startAt).isAfter(dayjs()) ? `Từ ${formatDateTime(r.startAt)}` : 'Hết hạn'}</Tag> },
          { title: '', key: 'actions', align: 'right', render: (_, r) => (
            <Button size="small" danger icon={<DeleteOutlined aria-hidden />} onClick={() => remove.mutate(r.id)}>Bỏ</Button>
          ) },
        ]} />
      <Modal open={adding} title="Thêm sản phẩm nổi bật" onCancel={() => setAdding(false)} onOk={() => add.mutate()} okText="Thêm"
        okButtonProps={{ disabled: picked.length === 0, loading: add.isPending }} width={640}>
        <Space direction="vertical" style={{ width: '100%' }}>
          <Select mode="multiple" showSearch filterOption={false} style={{ width: '100%' }} placeholder="Tìm sản phẩm đang bán"
            value={picked} onChange={setPicked} onSearch={setSearch} loading={candidates.isFetching} aria-label="Chọn sản phẩm"
            options={(candidates.data?.items ?? []).map((p) => ({ value: p.id, label: `${p.name} — ${p.shopName} (${formatPrice(p.minPrice)})` }))} />
          <DatePicker.RangePicker showTime allowEmpty={[true, true]} style={{ width: '100%' }} value={range}
            onChange={(v) => setRange(v as [Dayjs | null, Dayjs | null] | null)} placeholder={['Bắt đầu (tuỳ chọn)', 'Kết thúc (tuỳ chọn)']} />
        </Space>
      </Modal>
    </>
  )
}

export default FeaturedProductsTab
