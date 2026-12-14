import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import {
  App, Button, Card, ColorPicker, Form, Input, InputNumber, Modal, Popconfirm, Select, Space, Switch, Table, Tag, Typography,
} from 'antd'
import { DatabaseOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import { logisticsApi } from '../api/logistics'
import { masterDataApi, type MasterItem, type MasterItemInput, type MasterKind, type SystemMasterItem } from '../api/masterData'

const META: Record<MasterKind, { title: string; hint: string }> = {
  color: { title: 'Danh mục màu', hint: 'Màu dùng cho biến thể sản phẩm: tên + mã HEX.' },
  size: { title: 'Danh mục size', hint: 'Size theo nhóm (quần áo, giày dép, trẻ em…).' },
  unit: { title: 'Danh mục đơn vị tính', hint: 'Đơn vị bán và quy đổi, VD 1 thùng = 24 lon.' },
  shelf: { title: 'Danh mục kệ hàng', hint: 'Kệ trong từng chi nhánh / kho, dùng khi nhập – xuất hàng.' },
}

const PAGE_SIZES = ['10', '20', '50', '100']

const errorOf = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không lưu được.')

/** UC13 – UC16: one screen shape for the shop's colours, sizes, units and shelves. Filters live in the URL. */
const MasterDataPage = ({ shopId, kind }: { shopId: string; kind: MasterKind }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const page = Number(params.get('page') ?? 1)
  const pageSize = Number(params.get('pageSize') ?? 20)
  const keyword = params.get('q') ?? ''
  const status = params.get('status') ?? ''
  const isActive = status === '' ? undefined : status === 'active'
  const [selected, setSelected] = useState<string[]>([])
  const [editing, setEditing] = useState<MasterItem | 'new' | null>(null)
  const [picking, setPicking] = useState(false)

  const key = ['master', shopId, kind]
  const list = useQuery({
    queryKey: [...key, page, pageSize, keyword, status],
    queryFn: () => masterDataApi.list(shopId, kind, { page, pageSize, keyword: keyword || undefined, isActive }),
  })
  const refresh = () => {
    setSelected([])
    void queryClient.invalidateQueries({ queryKey: key })
  }
  const setFilter = (patch: Record<string, string>) => {
    const next = new URLSearchParams(params)
    Object.entries(patch).forEach(([k, v]) => (v ? next.set(k, v) : next.delete(k)))
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }

  const bulk = useMutation({
    mutationFn: (action: 'on' | 'off' | 'delete') =>
      action === 'delete' ? masterDataApi.remove(shopId, kind, selected) : masterDataApi.setActive(shopId, kind, selected, action === 'on'),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorOf(e)),
  })
  const toggle = useMutation({
    mutationFn: (item: MasterItem) => masterDataApi.setActive(shopId, kind, [item.id], !item.isActive),
    onSuccess: refresh,
    onError: (e) => void message.error(errorOf(e)),
  })

  const columns = [
    { title: 'Mã', dataIndex: 'code', width: 110, render: (v: string | null) => v ?? '—' },
    {
      title: 'Tên', dataIndex: 'name',
      render: (_: unknown, x: MasterItem) => (
        <Space>
          {kind === 'color' && x.hex && <span className="color-swatch" style={{ background: x.hex }} aria-hidden />}
          <span>{x.name}</span>
          {x.fromSystem && <Tag>Từ hệ thống</Tag>}
        </Space>
      ),
    },
    ...(kind === 'color' ? [{ title: 'HEX', dataIndex: 'hex', width: 100 }] : []),
    ...(kind === 'size' ? [{ title: 'Nhóm', dataIndex: 'group', render: (v: string | null) => v ?? '—' }] : []),
    ...(kind === 'unit'
      ? [{ title: 'Quy đổi', render: (_: unknown, x: MasterItem) => (x.conversionFactor ? `1 ${x.name} = ${x.conversionFactor} ${x.baseUnit}` : '—') }]
      : []),
    ...(kind === 'shelf'
      ? [
          { title: 'Chi nhánh / kho', dataIndex: 'warehouseName', render: (v: string | null) => v ?? '—' },
          { title: 'Vị trí', dataIndex: 'location', render: (v: string | null) => v ?? '—' },
        ]
      : []),
    {
      title: 'Hoạt động', width: 110,
      render: (_: unknown, x: MasterItem) => (
        <Switch size="small" checked={x.isActive} loading={toggle.isPending && toggle.variables?.id === x.id} onChange={() => toggle.mutate(x)} />
      ),
    },
    {
      title: '', width: 160, align: 'right' as const,
      render: (_: unknown, x: MasterItem) => (
        <Space>
          <Button size="small" onClick={() => setEditing(x)}>Xem / sửa</Button>
          <Popconfirm title={`Xoá "${x.name}"?`} okText="Xoá" cancelText="Không"
            onConfirm={() => masterDataApi.remove(shopId, kind, [x.id]).then((r) => { void message.success(r.message); refresh() }, (e) => void message.error(errorOf(e)))}>
            <Button size="small" danger>Xoá</Button>
          </Popconfirm>
        </Space>
      ),
    },
  ]

  return (
    <Card
      title={META[kind].title}
      extra={
        <Space>
          <Button icon={<DatabaseOutlined aria-hidden />} onClick={() => setPicking(true)} data-testid="master-from-system">Thêm từ dữ liệu hệ thống</Button>
          <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing('new')} data-testid="master-add">Thêm mới</Button>
        </Space>
      }
    >
      <Typography.Paragraph type="secondary">{META[kind].hint}</Typography.Paragraph>
      <Space wrap style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder="Tìm theo tên hoặc mã" defaultValue={keyword} onSearch={(v) => setFilter({ q: v.trim() })} style={{ width: 260 }} />
        <Select value={status} style={{ width: 170 }} onChange={(v) => setFilter({ status: v })}
          options={[{ value: '', label: 'Tất cả trạng thái' }, { value: 'active', label: 'Hoạt động' }, { value: 'inactive', label: 'Ngừng hoạt động' }]} />
        {selected.length > 0 && (
          <>
            <Typography.Text>Đã chọn {selected.length}</Typography.Text>
            <Button size="small" onClick={() => bulk.mutate('on')}>Bật hoạt động</Button>
            <Button size="small" onClick={() => bulk.mutate('off')}>Ngừng hoạt động</Button>
            <Popconfirm title={`Xoá ${selected.length} mục đã chọn?`} okText="Xoá" cancelText="Không" onConfirm={() => bulk.mutate('delete')}>
              <Button size="small" danger>Xoá</Button>
            </Popconfirm>
          </>
        )}
      </Space>
      <Table<MasterItem> scroll={{ x: 'max-content' }}
        rowKey="id"
        loading={list.isLoading}
        dataSource={list.data?.items ?? []}
        columns={columns}
        rowSelection={{ selectedRowKeys: selected, onChange: (keys) => setSelected(keys as string[]) }}
        locale={{ emptyText: 'Chưa có mục nào' }}
        pagination={{
          current: page, pageSize, total: list.data?.totalCount ?? 0, showSizeChanger: true, pageSizeOptions: PAGE_SIZES,
          showTotal: (t) => `${t} mục`,
          onChange: (p, s) => setFilter({ page: p > 1 ? String(p) : '', pageSize: s !== 20 ? String(s) : '' }),
        }}
      />
      {editing && (
        <MasterItemModal shopId={shopId} kind={kind} item={editing === 'new' ? null : editing}
          onClose={() => setEditing(null)} onSaved={() => { setEditing(null); refresh() }} />
      )}
      {picking && <SystemPickerModal shopId={shopId} kind={kind} onClose={() => setPicking(false)} onAdded={() => { setPicking(false); refresh() }} />}
    </Card>
  )
}

type FormValues = Omit<MasterItemInput, 'hex'> & { hex?: string | { toHexString: () => string } | null }

const MasterItemModal = ({ shopId, kind, item, onClose, onSaved }: {
  shopId: string; kind: MasterKind; item: MasterItem | null; onClose: () => void; onSaved: () => void
}) => {
  const { message } = App.useApp()
  const [form] = Form.useForm<FormValues>()
  const warehouses = useQuery({ queryKey: ['logistics', shopId], queryFn: () => logisticsApi.get(shopId), enabled: kind === 'shelf' })
  const save = useMutation({
    mutationFn: (v: FormValues) => {
      const hex = typeof v.hex === 'string' || v.hex == null ? v.hex : v.hex.toHexString()
      const body: MasterItemInput = { ...v, hex: hex ? hex.slice(0, 7).toUpperCase() : null, name: v.name.trim() }
      return item ? masterDataApi.update(shopId, kind, item.id, body) : masterDataApi.create(shopId, kind, body)
    },
    onSuccess: (r) => { void message.success(r.message); onSaved() },
    onError: (e) => void message.error(errorOf(e)),
  })
  return (
    <Modal open title={item ? item.name : `Thêm – ${META[kind].title.toLowerCase()}`} onCancel={onClose} okText="Lưu" cancelText="Huỷ"
      onOk={() => form.submit()} okButtonProps={{ loading: save.isPending }} destroyOnClose>
      <Form<FormValues> form={form} layout="vertical" onFinish={(v) => save.mutate(v)}
        initialValues={item ?? { isActive: true, sortOrder: 0 }}>
        <Form.Item name="code" label={kind === 'shelf' ? 'Mã kệ' : 'Mã'} rules={[{ max: 30, message: 'Tối đa 30 ký tự' }]}>
          <Input />
        </Form.Item>
        <Form.Item name="name" label="Tên" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên' }, { max: 100, message: 'Tối đa 100 ký tự' }]}>
          <Input />
        </Form.Item>
        {kind === 'color' && (
          <Form.Item name="hex" label="Màu" rules={[{ required: true, message: 'Vui lòng chọn màu' }]}>
            <ColorPicker showText disabledAlpha format="hex" />
          </Form.Item>
        )}
        {kind === 'size' && (
          <Form.Item name="group" label="Nhóm"><Input placeholder="Quần áo / Giày dép / Trẻ em…" /></Form.Item>
        )}
        {kind === 'unit' && (
          <Space align="start">
            <Form.Item name="conversionFactor" label="Hệ số quy đổi"><InputNumber min={0.0001} placeholder="24" /></Form.Item>
            <Form.Item name="baseUnit" label="Đơn vị gốc" dependencies={['conversionFactor']}
              rules={[({ getFieldValue }) => ({
                validator: (_, v) => (getFieldValue('conversionFactor') && !v ? Promise.reject(new Error('Cần đơn vị gốc')) : Promise.resolve()),
              })]}>
              <Input placeholder="Lon" />
            </Form.Item>
          </Space>
        )}
        {kind === 'shelf' && (
          <>
            <Form.Item name="warehouseId" label="Chi nhánh / kho">
              <Select allowClear loading={warehouses.isLoading}
                options={(warehouses.data?.warehouses ?? []).map((w) => ({ value: w.id, label: w.name }))} />
            </Form.Item>
            <Form.Item name="location" label="Vị trí"><Input placeholder="Dãy A, tầng 2" /></Form.Item>
          </>
        )}
        <Space>
          <Form.Item name="sortOrder" label="Thứ tự"><InputNumber min={0} /></Form.Item>
          <Form.Item name="isActive" label="Hoạt động" valuePropName="checked"><Switch /></Form.Item>
        </Space>
      </Form>
    </Modal>
  )
}

const SystemPickerModal = ({ shopId, kind, onClose, onAdded }: { shopId: string; kind: MasterKind; onClose: () => void; onAdded: () => void }) => {
  const { message } = App.useApp()
  const [keyword, setKeyword] = useState('')
  const [picked, setPicked] = useState<string[]>([])
  const [warehouseId, setWarehouseId] = useState<string>()
  const system = useQuery({ queryKey: ['master-system', shopId, kind, keyword], queryFn: () => masterDataApi.system(shopId, kind, keyword || undefined) })
  // UC15: shelves copied from the system list are put in one branch of the shop (L261)
  const warehouses = useQuery({ queryKey: ['logistics', shopId], queryFn: () => logisticsApi.get(shopId), enabled: kind === 'shelf' })
  const add = useMutation({
    mutationFn: () => masterDataApi.fromSystem(shopId, kind, picked, warehouseId),
    onSuccess: (r) => { void message.success(r.message); onAdded() },
    onError: (e) => void message.error(errorOf(e)),
  })
  return (
    <Modal open width={720} title="Thêm từ dữ liệu có sẵn của hệ thống" onCancel={onClose} cancelText="Huỷ"
      okText={`Thêm ${picked.length || ''} mục`} okButtonProps={{ disabled: picked.length === 0 || (kind === 'shelf' && !warehouseId), loading: add.isPending }}
      onOk={() => add.mutate()}>
      {kind === 'shelf' && (
        <Select placeholder="Chọn chi nhánh / kho đặt các kệ" style={{ width: '100%', marginBottom: 12 }} value={warehouseId} onChange={setWarehouseId}
          loading={warehouses.isLoading} aria-label="Chi nhánh / kho" data-testid="master-system-warehouse"
          options={(warehouses.data?.warehouses ?? []).map((w) => ({ value: w.id, label: w.name }))} />
      )}
      <Input.Search allowClear placeholder="Tìm" onSearch={(v) => setKeyword(v.trim())} style={{ marginBottom: 12 }} />
      <Table<SystemMasterItem> scroll={{ x: 'max-content' }}
        rowKey="id" size="small" loading={system.isLoading} dataSource={system.data ?? []} pagination={{ pageSize: 10 }}
        rowSelection={{
          selectedRowKeys: picked, onChange: (keys) => setPicked(keys as string[]),
          getCheckboxProps: (x) => ({ disabled: x.alreadyAdded }),
        }}
        columns={[
          {
            title: 'Tên',
            render: (_, x) => (
              <Space>
                {x.hex && <span className="color-swatch" style={{ background: x.hex }} aria-hidden />}
                {x.name}
                {x.alreadyAdded && <Tag color="green">Đã có</Tag>}
              </Space>
            ),
          },
          ...(kind === 'size' ? [{ title: 'Nhóm', dataIndex: 'group' }] : []),
          ...(kind === 'unit' ? [{ title: 'Quy đổi', render: (_: unknown, x: SystemMasterItem) => (x.conversionFactor ? `= ${x.conversionFactor} ${x.baseUnit}` : '—') }] : []),
          ...(kind === 'shelf' ? [{ title: 'Mã', dataIndex: 'code' }, { title: 'Vị trí', dataIndex: 'location' }] : []),
        ]}
      />
    </Modal>
  )
}

export default MasterDataPage
