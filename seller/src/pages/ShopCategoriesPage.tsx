import { useMemo, useState } from 'react'
import { App, Button, Card, Input, InputNumber, Modal, Popconfirm, Space, Switch, Table, TreeSelect, Typography } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { ApiError } from '../api/http'
import { designApi, type ShopCategory } from '../api/design'
import { sellerApi, type CategoryNode } from '../api/seller'
import ProductPicker, { type PickedProduct } from '../components/ProductPicker'

const MAX_PRODUCTS = 500

type Draft = { id?: string; name: string; sortOrder: number; isVisible: boolean; parentId: string | null; platformCategoryId: string | null }
type Row = ShopCategory & { children?: Row[] }

/** UC11: flat rows → tree (rows whose parent is filtered out stay at the top). */
const toTree = (rows: ShopCategory[]): Row[] => {
  const byId = new Map<string, Row>(rows.map((r) => [r.id, { ...r }]))
  const roots: Row[] = []
  for (const r of byId.values()) {
    const parent = r.parentId ? byId.get(r.parentId) : undefined
    if (parent) (parent.children ??= []).push(r)
    else roots.push(r)
  }
  return roots
}

type TreeOption = { value: string; title: string; disabled?: boolean; children?: TreeOption[] }
const platformTree = (nodes: CategoryNode[]): TreeOption[] =>
  nodes.map((n) => ({ value: n.id, title: n.name, children: n.children.length ? platformTree(n.children) : undefined }))

/** Parent choices: the shop's tree without the edited category's own branch. */
const parentTree = (rows: Row[], exclude?: string): TreeOption[] =>
  rows.filter((r) => r.id !== exclude).map((r) => ({ value: r.id, title: r.name, children: r.children ? parentTree(r.children, exclude) : undefined }))

/** Thiết lập shop → Danh mục của shop: the shop's own tabs on its page, with the products in each. */
const ShopCategoriesPage = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const q = params.get('q') ?? ''
  const list = useQuery({ queryKey: ['shop-categories', shopId, q], queryFn: () => designApi.categories(shopId, q || undefined) })
  const platform = useQuery({ queryKey: ['categories'], queryFn: sellerApi.categories, staleTime: Infinity })
  const [draft, setDraft] = useState<Draft | null>(null)
  const [members, setMembers] = useState<{ category: ShopCategory; products: PickedProduct[] } | null>(null)

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['shop-categories', shopId] })
  const fail = (e: unknown) => message.error(e instanceof ApiError ? e.message : 'Không lưu được.')
  const save = useMutation({
    mutationFn: (d: Draft) => {
      const body = { name: d.name.trim(), sortOrder: d.sortOrder, isVisible: d.isVisible, parentId: d.parentId, platformCategoryId: d.platformCategoryId }
      return d.id ? designApi.updateCategory(shopId, d.id, body) : designApi.createCategory(shopId, body)
    },
    onSuccess: (r) => { message.success(r.message); setDraft(null); void refresh() },
    onError: fail,
  })
  const remove = useMutation({
    mutationFn: (id: string) => designApi.deleteCategory(shopId, id),
    onSuccess: (r) => { message.success(r.message); void refresh() },
    onError: fail,
  })
  const setProducts = useMutation({
    mutationFn: ({ id, ids }: { id: string; ids: string[] }) => designApi.setMembers(shopId, id, ids),
    onSuccess: (r) => { message.success(r.message); setMembers(null); void refresh() },
    onError: fail,
  })

  const openMembers = async (category: ShopCategory) => {
    try {
      const placed = await designApi.members(shopId, category.id)
      setMembers({ category, products: placed.map((p) => ({ id: p.id, name: p.name, imageUrl: p.imageUrl })) })
    } catch (e) {
      fail(e)
    }
  }

  const flat = list.data ?? []
  const rows = useMemo(() => toTree(flat), [flat])
  const toggle = (c: ShopCategory, isVisible: boolean) => save.mutate({
    id: c.id, name: c.name, sortOrder: c.sortOrder, isVisible, parentId: c.parentId ?? null, platformCategoryId: c.platformCategoryId ?? null,
  })
  const edit = (c: ShopCategory) => setDraft({
    id: c.id, name: c.name, sortOrder: c.sortOrder, isVisible: c.isVisible, parentId: c.parentId ?? null, platformCategoryId: c.platformCategoryId ?? null,
  })
  return (
    <Card
      title="Danh mục của shop"
      extra={<Button type="primary" data-testid="shop-category-add"
        onClick={() => setDraft({ name: '', sortOrder: (flat.at(-1)?.sortOrder ?? 0) + 1, isVisible: true, parentId: null, platformCategoryId: null })}>
        Thêm danh mục</Button>}
    >
      <Typography.Paragraph type="secondary">
        Mỗi danh mục đang hiển thị và có sản phẩm đang bán là một tab trên trang shop, theo thứ tự nhỏ → lớn.
      </Typography.Paragraph>
      <Input.Search allowClear placeholder="Tìm loại hàng" defaultValue={q} style={{ maxWidth: 320, marginBottom: 12 }} data-testid="shop-category-search"
        onSearch={(v) => setParams(v.trim() ? { q: v.trim() } : {}, { replace: true })} />
      <Table<Row> scroll={{ x: 'max-content' }}
        rowKey="id"
        loading={list.isLoading}
        dataSource={rows}
        pagination={false}
        expandable={{ defaultExpandAllRows: true }}
        locale={{ emptyText: 'Chưa có danh mục nào' }}
        columns={[
          { title: 'Thứ tự', dataIndex: 'sortOrder', width: 80 },
          { title: 'Tên danh mục', dataIndex: 'name' },
          { title: 'Danh mục sàn', dataIndex: 'platformCategoryName', render: (v: string | null) => v ?? '—' },
          { title: 'Sản phẩm', dataIndex: 'productCount', width: 100 },
          {
            title: 'Hoạt động', width: 110,
            render: (_, c) => <Switch size="small" checked={c.isVisible} aria-label={`Hiển thị ${c.name}`} onChange={(v) => toggle(c, v)} />,
          },
          {
            title: '',
            width: 260,
            render: (_, c) => (
              <Space>
                <Button size="small" onClick={() => void openMembers(c)} data-testid="shop-category-products">Sản phẩm</Button>
                {/* UC11 Xem chi tiết + Sửa: one form shows every field */}
                <Button size="small" onClick={() => edit(c)}>Xem / sửa</Button>
                <Popconfirm title={`Xoá danh mục "${c.name}"? Sản phẩm vẫn còn, chỉ bỏ khỏi danh mục.`} okText="Xoá" cancelText="Không"
                  onConfirm={() => remove.mutate(c.id)}>
                  <Button size="small" danger>Xoá</Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]}
      />

      <Modal open={draft !== null} title={draft?.id ? 'Sửa danh mục' : 'Thêm danh mục'} okText="Lưu" cancelText="Huỷ"
        confirmLoading={save.isPending} onCancel={() => setDraft(null)} onOk={() => draft && save.mutate(draft)}
        okButtonProps={{ disabled: !draft?.name.trim() }} destroyOnClose>
        {draft && (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Input placeholder="Tên danh mục (tối đa 40 ký tự)" maxLength={40} value={draft.name} autoFocus data-testid="shop-category-name"
              onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
            <Space>
              <span>Thứ tự</span>
              <InputNumber min={0} max={999} value={draft.sortOrder} onChange={(v) => setDraft({ ...draft, sortOrder: v ?? 0 })} />
              <span>Hiển thị</span>
              <Switch checked={draft.isVisible} onChange={(v) => setDraft({ ...draft, isVisible: v })} />
            </Space>
            <TreeSelect allowClear treeDefaultExpandAll style={{ width: '100%' }} placeholder="Danh mục cha (để trống = cấp 1)" aria-label="Danh mục cha"
              value={draft.parentId ?? undefined} treeData={parentTree(rows, draft.id)} onChange={(v?: string) => setDraft({ ...draft, parentId: v ?? null })} />
            <TreeSelect allowClear showSearch treeNodeFilterProp="title" style={{ width: '100%' }} placeholder="Ánh xạ tới danh mục của sàn"
              aria-label="Danh mục của sàn" value={draft.platformCategoryId ?? undefined} treeData={platformTree(platform.data ?? [])}
              onChange={(v?: string) => setDraft({ ...draft, platformCategoryId: v ?? null })} />
          </Space>
        )}
      </Modal>

      {members && (
        <ProductPicker shopId={shopId} open title={`Sản phẩm của "${members.category.name}"`} value={members.products} max={MAX_PRODUCTS}
          onClose={() => setMembers(null)}
          onPick={(picked) => setProducts.mutate({ id: members.category.id, ids: picked.map((p) => p.id) })} />
      )}
    </Card>
  )
}

export default ShopCategoriesPage
