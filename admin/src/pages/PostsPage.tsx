import { useState } from 'react'
import { App, Button, Checkbox, DatePicker, Form, Input, InputNumber, Modal, Popconfirm, Select, Space, Switch, Tabs, Tag } from 'antd'
import { DeleteOutlined, EditOutlined, EyeInvisibleOutlined, EyeOutlined, PlusOutlined } from '@ant-design/icons'
import { useSearchParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs, { type Dayjs } from 'dayjs'
import { ApiError } from '../api/http'
import { postsApi, type CommentRow, type PostInput, type PostKind, type PostRow, type PostStatus } from '../api/posts'
import DataTable from '../components/DataTable'
import PageHeader from '../components/PageHeader'
import RichTextEditor from '../components/RichTextEditor'
import RowActions from '../components/RowActions'
import { formatDateTime } from '../lib/datetime'
import { formatNumber } from '../lib/money'

// Bản tin (UC17 tin tức, UC18 bài viết hàng hoá, UC19 chân trang) of the platform, and comment moderation (UC36)

const KIND_LABEL: Record<PostKind, string> = { News: 'Tin tức', ProductArticle: 'Bài viết hàng hoá', Footer: 'Chân trang' }
const STATUS: Record<PostStatus, { label: string; color: string }> = {
  Draft: { label: 'Nháp', color: 'default' }, Published: { label: 'Xuất bản', color: 'green' }, Scheduled: { label: 'Hẹn giờ', color: 'blue' },
}

type FormValues = Omit<PostInput, 'publishAt' | 'tags' | 'productIds'> & { publishAt: Dayjs | null; tags: string[]; productIds: string }

const EMPTY: PostInput = {
  kind: 'News', title: '', slug: null, coverUrl: null, summary: null, contentHtml: '', authorName: null, category: null, tags: [], productIds: [],
  status: 'Draft', publishAt: null, isFeatured: false, isBanner: false, sortOrder: 0, metaTitle: null, metaDescription: null, commentsEnabled: true,
}

const PostEditor = ({ id, onClose }: { id: string | null; onClose: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<FormValues>()
  const existing = useQuery({ queryKey: ['admin-post', id], queryFn: () => postsApi.get(id!), enabled: id !== null })
  const initial = id === null ? EMPTY : existing.data?.input
  const save = useMutation({
    mutationFn: (v: FormValues) => postsApi.save(id, {
      ...v, slug: v.slug || null, publishAt: v.publishAt ? v.publishAt.toISOString() : null, tags: v.tags ?? [],
      productIds: (v.productIds ?? '').split(/[\s,]+/).map((x) => x.trim()).filter(Boolean),
    }),
    onSuccess: (r) => {
      message.success(r.message)
      void queryClient.invalidateQueries({ queryKey: ['admin-posts'] })
      onClose()
    },
    onError: (e) => message.error(e instanceof ApiError ? e.message : 'Không lưu được bài viết.'),
  })
  const status = Form.useWatch('status', form)

  return (
    <Modal open title={id ? 'Sửa bài viết' : 'Thêm bài viết'} width={900} onCancel={onClose} okText="Lưu" onOk={() => form.submit()}
      okButtonProps={{ loading: save.isPending, disabled: !initial }} destroyOnClose>
      {initial && (
        <Form form={form} layout="vertical" onFinish={(v) => save.mutate(v)} data-testid="post-form"
          initialValues={{ ...initial, publishAt: initial.publishAt ? dayjs(initial.publishAt) : null, productIds: initial.productIds.join('\n') }}>
          <Space wrap>
            <Form.Item name="kind" label="Loại bài viết"><Select style={{ width: 180 }} options={Object.entries(KIND_LABEL).map(([value, label]) => ({ value, label }))} /></Form.Item>
            <Form.Item name="status" label="Trạng thái"><Select style={{ width: 140 }} options={Object.entries(STATUS).map(([value, s]) => ({ value, label: s.label }))} /></Form.Item>
            {status === 'Scheduled' && (
              <Form.Item name="publishAt" label="Xuất bản lúc" rules={[{ required: true, message: 'Chọn thời điểm xuất bản.' }]}><DatePicker showTime format="DD/MM/YYYY HH:mm" /></Form.Item>
            )}
            <Form.Item name="sortOrder" label="Thứ tự"><InputNumber /></Form.Item>
          </Space>
          <Form.Item name="title" label="Tiêu đề" rules={[{ required: true, message: 'Vui lòng nhập tiêu đề.' }, { max: 200 }]}><Input /></Form.Item>
          <Form.Item name="slug" label="Đường dẫn (để trống: tự sinh từ tiêu đề)" rules={[{ pattern: /^[a-z0-9]+(-[a-z0-9]+)*$/, message: 'Chỉ chữ thường không dấu, số và dấu gạch ngang.' }]}>
            <Input addonBefore="/tin-tuc/" />
          </Form.Item>
          <Space wrap style={{ width: '100%' }}>
            <Form.Item name="authorName" label="Tác giả"><Input style={{ width: 240 }} /></Form.Item>
            <Form.Item name="category" label="Danh mục"><Input style={{ width: 240 }} /></Form.Item>
            <Form.Item name="tags" label="Thẻ"><Select mode="tags" style={{ width: 300, maxWidth: '100%' }} tokenSeparators={[',']} /></Form.Item>
          </Space>
          <Form.Item name="coverUrl" label="Ảnh đại diện (URL)"><Input placeholder="https://…" /></Form.Item>
          <Form.Item name="summary" label="Tóm tắt" rules={[{ max: 500 }]}><Input.TextArea rows={2} /></Form.Item>
          <Form.Item name="contentHtml" label="Nội dung" rules={[{ required: true, message: 'Vui lòng nhập nội dung.' }]}>
            <RichTextEditor value={form.getFieldValue('contentHtml') ?? ''} onChange={(html) => form.setFieldValue('contentHtml', html)} testId="post-content" />
          </Form.Item>
          <Form.Item name="productIds" label="Sản phẩm gắn kèm (mã sản phẩm, mỗi dòng một mã — bài viết hàng hoá)"><Input.TextArea rows={2} /></Form.Item>
          <Space wrap>
            <Form.Item name="isFeatured" valuePropName="checked"><Checkbox>Nổi bật (trang chủ)</Checkbox></Form.Item>
            <Form.Item name="isBanner" valuePropName="checked"><Checkbox>Banner (trang tin tức)</Checkbox></Form.Item>
            <Form.Item name="commentsEnabled" valuePropName="checked" label="Cho bình luận"><Switch /></Form.Item>
          </Space>
          <Form.Item name="metaTitle" label="SEO: tiêu đề"><Input /></Form.Item>
          <Form.Item name="metaDescription" label="SEO: mô tả"><Input.TextArea rows={2} /></Form.Item>
        </Form>
      )}
    </Modal>
  )
}

const PostsTab = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [kind, setKind] = useState<PostKind | undefined>()
  const [status, setStatus] = useState<PostStatus | undefined>()
  const [search, setSearch] = useState('')
  const [shopPosts, setShopPosts] = useState(false)
  const [page, setPage] = useState({ page: 1, pageSize: 20 })
  const [editing, setEditing] = useState<string | null | undefined>(undefined)
  const list = useQuery({ queryKey: ['admin-posts', kind, status, search, shopPosts, page], queryFn: () => postsApi.list({ kind, status, q: search, shopPosts, ...page }) })
  const remove = useMutation({
    mutationFn: postsApi.remove,
    onSuccess: (r) => { message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['admin-posts'] }) },
    onError: (e) => message.error(e instanceof ApiError ? e.message : 'Không xoá được.'),
  })

  return (
    <>
      <DataTable<PostRow> rowKey="id" testId="posts-table" dataSource={list.data?.items ?? []} loading={list.isLoading} fetching={list.isFetching} error={list.error}
        search={{ value: search, onSearch: (v) => { setSearch(v); setPage((p) => ({ ...p, page: 1 })) }, placeholder: 'Tìm theo tiêu đề / đường dẫn' }}
        filters={(
          <Space wrap>
            <Select allowClear placeholder="Loại" style={{ width: 170 }} value={kind} onChange={setKind} options={Object.entries(KIND_LABEL).map(([value, label]) => ({ value, label }))} />
            <Select allowClear placeholder="Trạng thái" style={{ width: 140 }} value={status} onChange={setStatus} options={Object.entries(STATUS).map(([value, s]) => ({ value, label: s.label }))} />
            <Checkbox checked={shopPosts} onChange={(e) => setShopPosts(e.target.checked)}>Bài của các shop</Checkbox>
          </Space>
        )}
        actions={!shopPosts && <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing(null)} data-testid="post-add">Thêm bài viết</Button>}
        paging={{ ...page, total: list.data?.totalCount, onChange: (p, s) => setPage({ page: p, pageSize: s }) }}
        columns={[
          { title: 'Tiêu đề', dataIndex: 'title', render: (t: string, r) => <a href={`/tin-tuc/${r.slug}`} target="_blank" rel="noopener noreferrer">{t}</a> },
          { title: 'Loại', dataIndex: 'kind', render: (k: PostKind) => KIND_LABEL[k] },
          ...(shopPosts ? [{ title: 'Shop', dataIndex: 'shopName' }] : []),
          { title: 'Trạng thái', key: 'status', render: (_: unknown, r: PostRow) => (
            <Space size={4} wrap>
              <Tag color={STATUS[r.status].color}>{STATUS[r.status].label}</Tag>
              {r.isFeatured && <Tag color="gold">Nổi bật</Tag>}
              {r.isBanner && <Tag color="purple">Banner</Tag>}
            </Space>
          ) },
          { title: 'Xuất bản', dataIndex: 'publishAt', render: (v: string | null) => (v ? formatDateTime(v) : '—') },
          { title: 'Lượt xem', dataIndex: 'viewCount', align: 'right', render: (v: number) => formatNumber(v) },
          { title: 'Bình luận', dataIndex: 'commentCount', align: 'right', render: (v: number) => formatNumber(v) },
          { title: '', key: 'actions', align: 'right', render: (_: unknown, r: PostRow) => r.shopId ? null : (
            <RowActions name={r.title} primary={<Button size="small" icon={<EditOutlined aria-hidden />} onClick={() => setEditing(r.id)}>Sửa</Button>}
              items={[{ key: 'delete', icon: <DeleteOutlined aria-hidden />, label: 'Xoá', danger: true,
                onClick: () => Modal.confirm({ title: `Xoá bài "${r.title}"?`, okText: 'Xoá', okButtonProps: { danger: true }, onOk: () => remove.mutateAsync(r.id) }) }]} />
          ) },
        ]} />
      {editing !== undefined && <PostEditor id={editing} onClose={() => setEditing(undefined)} />}
    </>
  )
}

const CommentsTab = () => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [flaggedOnly, setFlaggedOnly] = useState(false)
  const [page, setPage] = useState({ page: 1, pageSize: 20 })
  const list = useQuery({ queryKey: ['admin-post-comments', flaggedOnly, page], queryFn: () => postsApi.comments({ flaggedOnly, ...page }) })
  const moderate = useMutation({
    mutationFn: (v: { id: string; hidden?: boolean; delete?: boolean }) => postsApi.moderate(v.id, v),
    onSuccess: (r) => { message.success(r.message); void queryClient.invalidateQueries({ queryKey: ['admin-post-comments'] }) },
    onError: (e) => message.error(e instanceof ApiError ? e.message : 'Không thực hiện được.'),
  })
  return (
    <DataTable<CommentRow> rowKey="id" testId="post-comments-table" dataSource={list.data?.items ?? []} loading={list.isLoading} fetching={list.isFetching} error={list.error}
      filters={<Checkbox checked={flaggedOnly} onChange={(e) => setFlaggedOnly(e.target.checked)}>Chỉ bình luận có từ ngữ cấm</Checkbox>}
      paging={{ ...page, total: list.data?.totalCount, onChange: (p, s) => setPage({ page: p, pageSize: s }) }}
      columns={[
        { title: 'Bài viết', dataIndex: 'postTitle' },
        { title: 'Người viết', dataIndex: 'userName' },
        { title: 'Nội dung', dataIndex: 'body', render: (b: string, r) => <span style={{ opacity: r.isHidden ? 0.5 : 1 }}>{b} {r.flagged && <Tag color="red">Từ cấm</Tag>}</span> },
        { title: 'Lúc', dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
        { title: '', key: 'actions', align: 'right', render: (_: unknown, r: CommentRow) => (
          <Space>
            <Button size="small" icon={r.isHidden ? <EyeOutlined aria-hidden /> : <EyeInvisibleOutlined aria-hidden />}
              onClick={() => moderate.mutate({ id: r.id, hidden: !r.isHidden })}>{r.isHidden ? 'Hiện' : 'Ẩn'}</Button>
            <Popconfirm title="Xoá bình luận này?" okText="Xoá" onConfirm={() => moderate.mutate({ id: r.id, delete: true })}>
              <Button size="small" danger icon={<DeleteOutlined aria-hidden />}>Xoá</Button>
            </Popconfirm>
          </Space>
        ) },
      ]} />
  )
}

const PostsPage = () => {
  const [params, setParams] = useSearchParams()
  const tab = params.get('tab') ?? 'posts'
  return (
    <>
      <PageHeader title="Bản tin" description="Tin tức, bài viết hàng hoá, trang chân trang của sàn và kiểm duyệt bình luận." />
      <Tabs destroyInactiveTabPane activeKey={tab} onChange={(k) => setParams(k === 'posts' ? {} : { tab: k })}
        items={[{ key: 'posts', label: 'Bài viết', children: <PostsTab /> }, { key: 'comments', label: 'Bình luận', children: <CommentsTab /> }]} />
    </>
  )
}

export default PostsPage
