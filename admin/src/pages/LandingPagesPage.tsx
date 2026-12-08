import { useState } from 'react'
import { App, Button, Card, DatePicker, Drawer, Form, Input, InputNumber, Modal, Radio, Select, Space, Switch, Typography } from 'antd'
import { ArrowDownOutlined, ArrowUpOutlined, DeleteOutlined, EditOutlined, EyeOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import { ApiError } from '../api/http'
import { marketingApi, type Campaign, type CampaignBlock } from '../api/marketing'
import { formatDateTime } from '../lib/datetime'
import { formatNumber } from '../lib/money'
import { ON_OFF } from '../lib/status'
import CategoryPicker from '../components/CategoryPicker'
import DataTable from '../components/DataTable'
import RowActions from '../components/RowActions'
import StatusTag from '../components/StatusTag'

// UC64 landing page: trình dựng trang dạng khối, xem trước desktop / mobile, URL /lp/{slug}, lượt xem

type BlockType = CampaignBlock['type']

const BLOCK_LABEL: Record<BlockType, string> = {
  Banner: 'Banner', Products: 'Lưới sản phẩm', Vouchers: 'Voucher', FlashSale: 'Flash Sale', Text: 'Văn bản', Image: 'Ảnh', Cta: 'Nút kêu gọi (CTA)',
  Registered: 'Sản phẩm shop đăng ký',
}

const EMPTY_BLOCK: Omit<CampaignBlock, 'type'> = {
  title: null, imageUrl: null, link: null, voucherCodes: null, keyword: null, categoryId: null, maxPrice: null, limit: null, body: null,
}

const errorText = (e: unknown, fallback: string) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : fallback)
const pageUrl = (c: Campaign, preview = false) => `/lp/${c.slug}${preview ? `?preview=${c.id}` : ''}`

/** One block's fields, by type. */
const BlockFields = ({ block, onChange }: { block: CampaignBlock; onChange: (b: CampaignBlock) => void }) => {
  const set = (change: Partial<CampaignBlock>) => onChange({ ...block, ...change })
  const text = (key: 'title' | 'imageUrl' | 'link' | 'keyword', label: string, placeholder?: string) => (
    <Form.Item label={label} style={{ marginBottom: 8 }}>
      <Input value={block[key] ?? ''} placeholder={placeholder} onChange={(e) => set({ [key]: e.target.value || null })} />
    </Form.Item>
  )
  switch (block.type) {
    case 'Banner':
      return <>{text('title', 'Tiêu đề')}{text('imageUrl', 'Ảnh', 'https://…')}{text('link', 'Liên kết', '/… hoặc https://…')}</>
    case 'Image':
      return <>{text('imageUrl', 'Ảnh', 'https://…')}{text('title', 'Mô tả ảnh (alt)')}{text('link', 'Liên kết khi bấm (tuỳ chọn)', '/… hoặc https://…')}</>
    case 'Text':
      return (
        <>
          {text('title', 'Tiêu đề (tuỳ chọn)')}
          <Form.Item label="Nội dung" style={{ marginBottom: 8 }}>
            <Input.TextArea rows={4} maxLength={5000} showCount value={block.body ?? ''} onChange={(e) => set({ body: e.target.value || null })} />
          </Form.Item>
        </>
      )
    case 'Cta':
      return <>{text('title', 'Nhãn nút', 'Mua ngay')}{text('link', 'Liên kết', '/… hoặc https://…')}</>
    case 'Vouchers':
      return (
        <>
          {text('title', 'Tiêu đề')}
          <Form.Item label="Mã voucher của sàn" style={{ marginBottom: 8 }}>
            <Select mode="tags" tokenSeparators={[',', ' ']} value={block.voucherCodes ?? []} onChange={(v: string[]) => set({ voucherCodes: v.map((c) => c.toUpperCase()) })} />
          </Form.Item>
        </>
      )
    case 'Products':
      return (
        <>
          {text('title', 'Tiêu đề')}
          {text('keyword', 'Từ khoá (tuỳ chọn)')}
          <Form.Item label="Danh mục (tuỳ chọn)" style={{ marginBottom: 8 }}>
            <CategoryPicker value={block.categoryId ? [block.categoryId] : []} onChange={(ids) => set({ categoryId: ids[ids.length - 1] ?? null })} placeholder="Mọi danh mục" />
          </Form.Item>
          <Space>
            <Form.Item label="Giá tối đa" style={{ marginBottom: 8 }}>
              <InputNumber min={0} step={10000} value={block.maxPrice} onChange={(v) => set({ maxPrice: v ?? null })} />
            </Form.Item>
            <Form.Item label="Số sản phẩm" style={{ marginBottom: 8 }}>
              <InputNumber min={1} max={48} value={block.limit ?? 12} onChange={(v) => set({ limit: v ?? null })} />
            </Form.Item>
          </Space>
        </>
      )
    case 'Registered':
      return (
        <>
          {text('title', 'Tiêu đề')}
          <Form.Item label="Số sản phẩm" style={{ marginBottom: 8 }}>
            <InputNumber min={1} max={48} value={block.limit ?? 24} onChange={(v) => set({ limit: v ?? null })} />
          </Form.Item>
        </>
      )
    default:
      return text('title', 'Tiêu đề')
  }
}

/** The block list: add, reorder, remove. */
const BlockBuilder = ({ blocks, onChange }: { blocks: CampaignBlock[]; onChange: (b: CampaignBlock[]) => void }) => {
  const [adding, setAdding] = useState<BlockType>('Banner')
  const move = (i: number, by: number) => {
    const next = [...blocks]
    const [b] = next.splice(i, 1)
    next.splice(i + by, 0, b)
    onChange(next)
  }
  return (
    <Space direction="vertical" style={{ width: '100%' }} data-testid="block-builder">
      {blocks.map((b, i) => (
        <Card key={i} size="small" title={`${i + 1}. ${BLOCK_LABEL[b.type]}`}
          extra={(
            <Space>
              <Button size="small" icon={<ArrowUpOutlined aria-hidden />} aria-label="Lên" disabled={i === 0} onClick={() => move(i, -1)} />
              <Button size="small" icon={<ArrowDownOutlined aria-hidden />} aria-label="Xuống" disabled={i === blocks.length - 1} onClick={() => move(i, 1)} />
              <Button size="small" danger icon={<DeleteOutlined aria-hidden />} aria-label="Xoá khối" onClick={() => onChange(blocks.filter((_, j) => j !== i))} />
            </Space>
          )}>
          <BlockFields block={b} onChange={(nb) => onChange(blocks.map((x, j) => (j === i ? nb : x)))} />
        </Card>
      ))}
      <Space>
        <Select style={{ width: 220 }} value={adding} onChange={setAdding}
          options={(Object.keys(BLOCK_LABEL) as BlockType[]).map((t) => ({ value: t, label: BLOCK_LABEL[t] }))} />
        <Button icon={<PlusOutlined aria-hidden />} disabled={blocks.length >= 20}
          onClick={() => onChange([...blocks, { ...EMPTY_BLOCK, type: adding, title: adding === 'Cta' ? 'Mua ngay' : null }])}>Thêm khối</Button>
      </Space>
    </Space>
  )
}

/** Xem trước desktop / mobile: the real page through its preview link (works before it is switched on). */
const PreviewDrawer = ({ page, onClose }: { page: Campaign; onClose: () => void }) => {
  const [device, setDevice] = useState<'desktop' | 'mobile'>('desktop')
  const width = device === 'desktop' ? 1200 : 390
  return (
    <Drawer open width={device === 'desktop' ? 1260 : 470} title={`Xem trước — ${page.name}`} onClose={onClose}
      extra={(
        <Radio.Group value={device} onChange={(e) => setDevice(e.target.value as 'desktop' | 'mobile')} optionType="button"
          options={[{ value: 'desktop', label: 'Desktop' }, { value: 'mobile', label: 'Mobile' }]} />
      )}>
      <Typography.Paragraph type="secondary">
        Link xem trước (chưa bật vẫn xem được, không tính lượt xem): <Typography.Text copyable>{`${window.location.origin}${pageUrl(page, true)}`}</Typography.Text>
      </Typography.Paragraph>
      <iframe title="Xem trước landing page" src={pageUrl(page, true)} style={{ width, height: 'calc(100vh - 180px)', border: '1px solid var(--ant-color-border)' }} />
    </Drawer>
  )
}

type FormValues = { name: string; slug: string; period: [Dayjs, Dayjs]; isActive: boolean }

const LandingPagesPage = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [q, setQ] = useState('')
  const [editing, setEditing] = useState<Campaign | null>(null)
  const [blocks, setBlocks] = useState<CampaignBlock[]>([])
  const [previewing, setPreviewing] = useState<Campaign | null>(null)
  const [form] = Form.useForm<FormValues>()
  const list = useQuery({ queryKey: ['campaigns'], queryFn: marketingApi.campaigns })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['campaigns'] })
  const save = useMutation({
    mutationFn: (v: FormValues) => marketingApi.saveCampaign({
      id: editing?.id || null, name: v.name, slug: v.slug, startAt: v.period[0].toISOString(), endAt: v.period[1].toISOString(), blocks, isActive: v.isActive,
      frameImageUrl: editing?.frameImageUrl ?? null,
    }),
    onSuccess: (r) => { void message.success(r.message); setEditing(null); refresh() },
    onError: (e) => void message.error(errorText(e, 'Không lưu được trang.')),
  })
  const remove = useMutation({
    mutationFn: (id: string) => marketingApi.deleteCampaign(id),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorText(e, 'Không xoá được trang.')),
  })
  const edit = (c?: Campaign) => {
    const value: Campaign = c ?? {
      id: '', name: '', slug: '', startAt: dayjs().toISOString(), endAt: dayjs().add(14, 'day').toISOString(), isActive: false, frameImageUrl: null,
      blocks: [{ ...EMPTY_BLOCK, type: 'Banner' }, { ...EMPTY_BLOCK, type: 'Products', title: 'Sản phẩm nổi bật', limit: 12 }, { ...EMPTY_BLOCK, type: 'Cta', title: 'Mua ngay', link: '/' }],
    }
    setEditing(value)
    setBlocks(value.blocks)
    form.setFieldsValue({ name: value.name, slug: value.slug, period: [dayjs(value.startAt), dayjs(value.endAt)], isActive: value.isActive })
  }
  const k = q.trim().toLowerCase()
  const rows = (list.data ?? []).filter((c) => !k || c.name.toLowerCase().includes(k) || c.slug.includes(k))

  return (
    <>
      <DataTable<Campaign>
        header={{
          title: 'Landing page',
          description: 'Trang đích dựng từ khối (banner, lưới sản phẩm, voucher, flash sale, văn bản, ảnh, nút CTA) tại /lp/{đường dẫn}',
          actions: <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => edit()}>Thêm landing page</Button>,
        }}
        search={{ value: q, onSearch: setQ, placeholder: 'Tên hoặc đường dẫn', width: 260 }}
        onReset={() => setQ('')}
        rowKey="id" testId="landing-pages" paging="client"
        loading={list.isPending} error={list.error} dataSource={rows} emptyText="Chưa có landing page"
        columns={[
          { title: 'Tên', dataIndex: 'name', render: (v: string, c) => <><span className="cell-main">{v}</span><span className="cell-sub">/lp/{c.slug}</span></> },
          { title: 'Trạng thái', dataIndex: 'isActive', render: (a: boolean) => <StatusTag map={ON_OFF} value={a ? 'on' : 'off'} /> },
          { title: 'Thời gian', render: (_, c) => <><span className="cell-nowrap">{formatDateTime(c.startAt)}</span><span className="cell-sub">đến {formatDateTime(c.endAt)}</span></> },
          { title: 'Khối', align: 'right', render: (_, c) => c.blocks.length },
          { title: 'Lượt xem', align: 'right', render: (_, c) => formatNumber(c.viewCount ?? 0) },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, c) => (
              <RowActions name={c.name}
                primary={<Button size="small" icon={<EditOutlined aria-hidden />} onClick={() => edit(c)}>Sửa</Button>}
                items={[
                  { key: 'preview', icon: <EyeOutlined aria-hidden />, label: 'Xem trước', onClick: () => setPreviewing(c) },
                  { key: 'delete', icon: <DeleteOutlined aria-hidden />, label: 'Xoá', danger: true,
                    confirm: { title: `Xoá landing page "${c.name}"?`, okText: 'Xoá' }, onClick: () => remove.mutate(c.id) },
                ]} />
            ),
          },
        ]} />
      {previewing && <PreviewDrawer page={previewing} onClose={() => setPreviewing(null)} />}
      <Modal title={editing?.id ? 'Sửa landing page' : 'Thêm landing page'} open={!!editing} onCancel={() => setEditing(null)} onOk={() => form.submit()} okText="Lưu"
        cancelText="Đóng" width={820} confirmLoading={save.isPending} destroyOnClose>
        <Form form={form} layout="vertical" onFinish={(v) => save.mutate(v)}>
          <Form.Item name="name" label="Tên" rules={[{ required: true, message: 'Nhập tên.' }]}><Input maxLength={150} /></Form.Item>
          <Space align="start" wrap>
            <Form.Item name="slug" label="Đường dẫn (/lp/…)" rules={[{ required: true, pattern: /^[a-z0-9]+(-[a-z0-9]+)*$/, message: 'Chữ thường không dấu, số, gạch ngang.' }]}>
              <Input style={{ width: 260 }} maxLength={100} />
            </Form.Item>
            <Form.Item name="period" label="Thời gian hiển thị"><DatePicker.RangePicker showTime format="DD/MM/YYYY HH:mm" /></Form.Item>
            <Form.Item name="isActive" label="Bật" valuePropName="checked"><Switch /></Form.Item>
          </Space>
          <BlockBuilder blocks={blocks} onChange={setBlocks} />
        </Form>
      </Modal>
    </>
  )
}

export default LandingPagesPage
