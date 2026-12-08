import { useState } from 'react'
import { App as AntApp, Button, Form, Input, Modal, Popconfirm, Select, Space, Switch, Tag } from 'antd'
import { ArrowDownOutlined, ArrowUpOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { catalogApi, type ShopLinkGroup } from '../api/catalog'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'
import DataTable from '../components/DataTable'

type Draft = { id?: string; name: string; isActive: boolean; shops: { id: string; name: string }[] }

/** UC05: link shops of one group so each shop page shows the others; order and on/off per group. */
const ShopLinksPage = ({ canEdit }: { canEdit: boolean }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(20)
  const [draft, setDraft] = useState<Draft | null>(null)
  const [shopSearch, setShopSearch] = useState('')
  const groups = useQuery({ queryKey: ['shop-links', search, page, pageSize], queryFn: () => catalogApi.shopLinks({ q: search, page, pageSize }) })
  const candidates = useQuery({
    queryKey: ['shops', 'pick', shopSearch], enabled: !!draft,
    queryFn: () => catalogApi.shops({ q: shopSearch || undefined, page: 1, pageSize: 20 }),
  })
  const fail = (e: unknown) => void message.error(e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không lưu được.')
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['shop-links'] })
  const save = useMutation({
    mutationFn: (d: Draft) => catalogApi.saveShopLink(d.id, { name: d.name, isActive: d.isActive, shopIds: d.shops.map((s) => s.id) }),
    onSuccess: (r) => { void message.success(r.message); setDraft(null); refresh() },
    onError: fail,
  })
  const remove = useMutation({
    mutationFn: catalogApi.deleteShopLink,
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: fail,
  })
  const move = (i: number, by: number) => setDraft((d) => {
    if (!d) return d
    const shops = [...d.shops]
    const [x] = shops.splice(i, 1)
    shops.splice(i + by, 0, x)
    return { ...d, shops }
  })

  return (
    <>
      <DataTable<ShopLinkGroup>
        header={{ title: 'Shop liên kết', description: 'Nhóm các cửa hàng cùng tập đoàn / hệ thống: mỗi trang shop hiển thị các shop còn lại theo thứ tự cài đặt' }}
        search={{ value: search, onSearch: (v) => { setSearch(v); setPage(1) }, placeholder: 'Tên nhóm hoặc tên shop', width: 260 }}
        actions={canEdit ? <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setDraft({ name: '', isActive: true, shops: [] })}>Thêm nhóm</Button> : undefined}
        onReset={() => { setSearch(''); setPage(1) }}
        rowKey="id"
        loading={groups.isPending}
        fetching={groups.isFetching && !groups.isPending}
        error={groups.error}
        dataSource={groups.data?.items}
        emptyText="Chưa có nhóm liên kết"
        paging={{ page, pageSize, total: groups.data?.totalCount, sizeChanger: true, onChange: (p, s) => { setPage(s !== pageSize ? 1 : p); setPageSize(s) } }}
        columns={[
          { title: 'Nhóm', dataIndex: 'name' },
          { title: 'Cửa hàng (theo thứ tự)', render: (_, g) => <Space size={4} wrap>{g.shops.map((s) => <Tag key={s.id}>{s.name}</Tag>)}</Space> },
          { title: 'Trạng thái', render: (_, g) => (g.isActive ? <Tag color="green">Đang bật</Tag> : <Tag>Tắt</Tag>) },
          { title: 'Tạo lúc', dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, g) => canEdit && (
              <Space>
                <Button size="small" onClick={() => setDraft({ id: g.id, name: g.name, isActive: g.isActive, shops: g.shops.map((s) => ({ id: s.id, name: s.name })) })}>Sửa</Button>
                <Popconfirm title={`Xoá nhóm "${g.name}"?`} okText="Xoá" cancelText="Không" onConfirm={() => remove.mutateAsync(g.id).catch(() => undefined)}>
                  <Button size="small" danger>Xoá</Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]}
      />
      <Modal open={!!draft} width={640} title={draft?.id ? 'Sửa nhóm liên kết' : 'Thêm nhóm liên kết'} onCancel={() => setDraft(null)}
        okText="Lưu" cancelText="Huỷ" okButtonProps={{ loading: save.isPending, disabled: !draft?.name.trim() || (draft?.shops.length ?? 0) < 2 }}
        onOk={() => draft && save.mutate(draft)}>
        {draft && (
          <Form layout="vertical">
            <Form.Item label="Tên nhóm" required><Input value={draft.name} onChange={(e) => setDraft({ ...draft, name: e.target.value })} /></Form.Item>
            <Form.Item label="Bật hiển thị"><Switch checked={draft.isActive} onChange={(v) => setDraft({ ...draft, isActive: v })} /></Form.Item>
            <Form.Item label="Thêm cửa hàng" extra="Ít nhất 2 cửa hàng; mỗi cửa hàng chỉ thuộc một nhóm.">
              <Select showSearch value={null} filterOption={false} onSearch={setShopSearch} loading={candidates.isFetching} placeholder="Tìm tên shop"
                options={(candidates.data?.items ?? []).filter((s) => !draft.shops.some((x) => x.id === s.id)).map((s) => ({ value: s.id, label: s.name }))}
                onChange={(id: string) => {
                  const shop = candidates.data?.items.find((s) => s.id === id)
                  if (shop) setDraft({ ...draft, shops: [...draft.shops, { id: shop.id, name: shop.name }] })
                }} />
            </Form.Item>
            {draft.shops.map((s, i) => (
              <Space key={s.id} style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 4 }}>
                <span>{i + 1}. {s.name}</span>
                <Space size={4}>
                  <Button size="small" icon={<ArrowUpOutlined aria-hidden />} aria-label="Lên" disabled={i === 0} onClick={() => move(i, -1)} />
                  <Button size="small" icon={<ArrowDownOutlined aria-hidden />} aria-label="Xuống" disabled={i === draft.shops.length - 1} onClick={() => move(i, 1)} />
                  <Button size="small" danger data-confirm="local" onClick={() => setDraft({ ...draft, shops: draft.shops.filter((x) => x.id !== s.id) })}>Bỏ</Button>
                </Space>
              </Space>
            ))}
          </Form>
        )}
      </Modal>
    </>
  )
}

export default ShopLinksPage
