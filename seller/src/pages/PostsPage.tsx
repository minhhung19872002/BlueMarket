import { useState } from 'react'
import { App, Button, Card, DatePicker, Form, Input, InputNumber, Modal, Popconfirm, Select, Space, Switch, Table, Tag } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import { ApiError } from '../api/http'
import { POST_KIND_LABELS, POST_STATUS_LABELS, postsApi, type PostInput, type PostKind, type PostRow, type PostStatus } from '../api/posts'
import ProductPicker, { type PickedProduct } from '../components/ProductPicker'
import RichTextEditor from '../components/RichTextEditor'
import UploadBox from '../components/UploadBox'
import { formatDateTime } from '../lib/datetime'

// UC17 bài viết tin tức, UC18 bài viết hàng hoá (gắn sản phẩm của shop), UC19 bài viết chân trang (trang shop) — phía cửa hàng

/** The article's picture: uploaded like every other shop image, not typed as an outside URL (Phase 17 item 10). */
const CoverUpload = ({ value, onChange }: { value?: string | null; onChange?: (url: string | null) => void }) => (
  <Space align="start">
    {value && <img src={value} alt="Ảnh đại diện bài viết" className="upload-preview" />}
    <UploadBox purpose="shop" label={value ? 'Đổi ảnh' : 'Tải ảnh'} value={null} onChange={(a) => onChange?.(a?.url ?? null)} testId="post-cover" />
    {value && <Button onClick={() => onChange?.(null)}>Bỏ ảnh</Button>}
  </Space>
)

const STATUS_COLOR: Record<PostStatus, string> = { Draft: 'default', Published: 'green', Scheduled: 'blue' }
const errorOf = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không lưu được bài viết.')

type FormValues = Omit<PostInput, 'publishAt' | 'productIds'> & { publishAt: Dayjs | null }

const EMPTY: PostInput = {
  kind: 'News', title: '', slug: null, coverUrl: null, summary: null, contentHtml: '', authorName: null, category: null, tags: [], productIds: [],
  status: 'Draft', publishAt: null, isFeatured: false, isBanner: false, sortOrder: 0, metaTitle: null, metaDescription: null, commentsEnabled: true,
}

const PostEditor = ({ shopId, id, onClose }: { shopId: string; id: string | null; onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<FormValues>()
  const [products, setProducts] = useState<PickedProduct[] | null>(null)
  const [picking, setPicking] = useState(false)
  const existing = useQuery({ queryKey: ['seller-post', shopId, id], queryFn: () => postsApi.get(shopId, id!), enabled: id !== null })
  const initial = id === null ? EMPTY : existing.data?.input
  // Products already linked show by their id until the seller picks again (the picker knows the names)
  const linked = products ?? (initial?.productIds ?? []).map((p) => ({ id: p, name: `Sản phẩm ${p.slice(0, 8)}`, imageUrl: null }))
  const save = useMutation({
    mutationFn: (v: FormValues) => postsApi.save(shopId, id, {
      ...EMPTY, ...v, slug: v.slug || null, publishAt: v.publishAt ? v.publishAt.toISOString() : null, tags: v.tags ?? [],
      productIds: linked.map((p) => p.id),
    }),
    onSuccess: (r) => {
      void message.success(r.message)
      void queryClient.invalidateQueries({ queryKey: ['seller-posts', shopId] })
      onClose()
    },
    onError: (e) => void message.error(errorOf(e)),
  })
  const status = Form.useWatch('status', form)
  const kind = Form.useWatch('kind', form)

  return (
    <Modal open title={id ? 'Sửa bài viết' : 'Thêm bài viết'} width={900} onCancel={onClose} okText="Lưu" cancelText="Đóng" onOk={() => form.submit()}
      okButtonProps={{ loading: save.isPending, disabled: !initial }} destroyOnClose>
      {initial && (
        <Form form={form} layout="vertical" onFinish={(v) => save.mutate(v)} data-testid="post-form"
          initialValues={{ ...initial, publishAt: initial.publishAt ? dayjs(initial.publishAt) : null }}>
          <Space wrap>
            <Form.Item name="kind" label="Loại bài viết">
              <Select style={{ width: 180 }} options={Object.entries(POST_KIND_LABELS).map(([value, label]) => ({ value, label }))} />
            </Form.Item>
            <Form.Item name="status" label="Trạng thái">
              <Select style={{ width: 140 }} options={Object.entries(POST_STATUS_LABELS).map(([value, label]) => ({ value, label }))} />
            </Form.Item>
            {status === 'Scheduled' && (
              <Form.Item name="publishAt" label="Xuất bản lúc" rules={[{ required: true, message: 'Chọn thời điểm xuất bản.' }]}>
                <DatePicker showTime format="DD/MM/YYYY HH:mm" />
              </Form.Item>
            )}
            <Form.Item name="sortOrder" label="Thứ tự (chân trang)"><InputNumber /></Form.Item>
          </Space>
          <Form.Item name="title" label="Tiêu đề" rules={[{ required: true, message: 'Vui lòng nhập tiêu đề.' }, { max: 200 }]}><Input /></Form.Item>
          <Form.Item name="slug" label="Đường dẫn (để trống: tự sinh từ tiêu đề)"
            rules={[{ pattern: /^[a-z0-9]+(-[a-z0-9]+)*$/, message: 'Chỉ chữ thường không dấu, số và dấu gạch ngang.' }]}>
            <Input addonBefore="/tin-tuc/" />
          </Form.Item>
          <Space wrap style={{ width: '100%' }}>
            <Form.Item name="authorName" label="Tác giả"><Input style={{ width: 240 }} /></Form.Item>
            <Form.Item name="category" label="Danh mục"><Input style={{ width: 240 }} /></Form.Item>
            <Form.Item name="tags" label="Thẻ"><Select mode="tags" style={{ width: 300, maxWidth: '100%' }} tokenSeparators={[',']} /></Form.Item>
          </Space>
          <Form.Item name="coverUrl" label="Ảnh đại diện"><CoverUpload /></Form.Item>
          <Form.Item name="summary" label="Tóm tắt" rules={[{ max: 500 }]}><Input.TextArea rows={2} /></Form.Item>
          <Form.Item name="contentHtml" label="Nội dung" rules={[{ required: true, message: 'Vui lòng nhập nội dung.' }]}>
            <RichTextEditor value={form.getFieldValue('contentHtml') ?? ''} onChange={(html) => form.setFieldValue('contentHtml', html)} testId="post-content" />
          </Form.Item>
          {(kind === 'ProductArticle' || linked.length > 0) && (
            <Form.Item label="Sản phẩm gắn kèm">
              <Space wrap>
                {linked.map((p) => <Tag key={p.id}>{p.name}</Tag>)}
                <Button size="small" onClick={() => setPicking(true)} data-testid="post-products">Chọn sản phẩm</Button>
              </Space>
            </Form.Item>
          )}
          <Form.Item name="commentsEnabled" valuePropName="checked" label="Cho bình luận"><Switch /></Form.Item>
          <Form.Item name="metaTitle" label="SEO: tiêu đề"><Input /></Form.Item>
          <Form.Item name="metaDescription" label="SEO: mô tả"><Input.TextArea rows={2} /></Form.Item>
        </Form>
      )}
      <ProductPicker shopId={shopId} open={picking} title="Sản phẩm gắn kèm bài viết" value={linked} max={20}
        onClose={() => setPicking(false)} onPick={(p) => { setProducts(p); setPicking(false) }} />
    </Modal>
  )
}

/** UC17–UC19: bài viết của cửa hàng — hiện ở trang shop (tab Tin tức, chân trang) và trang tin tức của sàn. */
const PostsPage = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [kind, setKind] = useState<PostKind | undefined>()
  const [status, setStatus] = useState<PostStatus | undefined>()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState({ page: 1, pageSize: 20 })
  const [editing, setEditing] = useState<string | null | undefined>(undefined)
  const list = useQuery({
    queryKey: ['seller-posts', shopId, kind, status, search, page],
    queryFn: () => postsApi.list(shopId, { kind, status, q: search, ...page }),
  })
  const remove = useMutation({
    mutationFn: (id: string) => postsApi.remove(shopId, id),
    onSuccess: (r) => { void message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['seller-posts', shopId] }) },
    onError: (e) => void message.error(errorOf(e)),
  })

  return (
    <Card title="Bản tin của shop" extra={
      <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing(null)} data-testid="post-add">Thêm bài viết</Button>
    }>
      <Space wrap style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder="Tìm theo tiêu đề / đường dẫn" style={{ width: 260 }}
          onSearch={(v) => { setSearch(v); setPage((p) => ({ ...p, page: 1 })) }} />
        <Select allowClear placeholder="Loại" style={{ width: 180 }} value={kind} onChange={(v?: PostKind) => { setKind(v); setPage((p) => ({ ...p, page: 1 })) }}
          options={Object.entries(POST_KIND_LABELS).map(([value, label]) => ({ value, label }))} />
        <Select allowClear placeholder="Trạng thái" style={{ width: 140 }} value={status}
          onChange={(v?: PostStatus) => { setStatus(v); setPage((p) => ({ ...p, page: 1 })) }}
          options={Object.entries(POST_STATUS_LABELS).map(([value, label]) => ({ value, label }))} />
      </Space>
      <Table<PostRow> scroll={{ x: 'max-content' }} rowKey="id" data-testid="posts-table" dataSource={list.data?.items} loading={list.isFetching}
        locale={{ emptyText: list.error ? 'Không tải được danh sách bài viết.' : 'Chưa có bài viết' }}
        pagination={{ current: page.page, pageSize: page.pageSize, total: list.data?.totalCount, showSizeChanger: true, pageSizeOptions: ['10', '20', '50', '100'],
          onChange: (p, s) => setPage({ page: s !== page.pageSize ? 1 : p, pageSize: s }) }}
        columns={[
          { title: 'Tiêu đề', dataIndex: 'title', render: (t: string, r) => <a href={`/tin-tuc/${r.slug}`} target="_blank" rel="noopener noreferrer">{t}</a> },
          { title: 'Loại', dataIndex: 'kind', render: (k: PostKind) => POST_KIND_LABELS[k] },
          { title: 'Trạng thái', dataIndex: 'status', render: (s: PostStatus) => <Tag color={STATUS_COLOR[s]}>{POST_STATUS_LABELS[s]}</Tag> },
          { title: 'Xuất bản', dataIndex: 'publishAt', render: (v: string | null) => (v ? formatDateTime(v) : '—') },
          { title: 'Lượt xem', dataIndex: 'viewCount', align: 'right' },
          { title: 'Bình luận', dataIndex: 'commentCount', align: 'right' },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, r) => (
              <Space>
                <Button size="small" onClick={() => setEditing(r.id)}>Sửa</Button>
                <Popconfirm title={`Xoá bài "${r.title}"?`} okText="Xoá" cancelText="Không" onConfirm={() => remove.mutateAsync(r.id).catch(() => undefined)}>
                  <Button size="small" danger>Xoá</Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]} />
      {editing !== undefined && <PostEditor shopId={shopId} id={editing} onClose={() => setEditing(undefined)} />}
    </Card>
  )
}

export default PostsPage
