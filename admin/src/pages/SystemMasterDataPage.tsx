import { useState } from 'react'
import { App as AntApp, Button, ColorPicker, Form, Input, InputNumber, Modal, Popconfirm, Space, Switch, Table, Tabs, Tag } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { adminApi, type MasterKind, type SystemMasterItem, type SystemMasterInput } from '../api/admin'
import { ApiError } from '../api/http'

const KINDS: { key: MasterKind; label: string }[] = [
  { key: 'color', label: 'Màu sắc' },
  { key: 'size', label: 'Size' },
  { key: 'unit', label: 'Đơn vị tính' },
  { key: 'shelf', label: 'Kệ hàng mẫu' },
]

const errorOf = (e: unknown) => (e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không lưu được.')

/** The platform's shared lists shops copy from with "Thêm mới từ dữ liệu có sẵn của hệ thống" (UC13 – UC16). */
const SystemMasterDataPage = () => (
  <Tabs destroyInactiveTabPane items={KINDS.map((k) => ({ key: k.key, label: k.label, children: <KindPanel kind={k.key} /> }))} />
)

type FormValues = Omit<SystemMasterInput, 'hex'> & { hex?: string | { toHexString: () => string } | null }

const KindPanel = ({ kind }: { kind: MasterKind }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [keyword, setKeyword] = useState('')
  const [editing, setEditing] = useState<SystemMasterItem | 'new' | null>(null)
  const [form] = Form.useForm<FormValues>()
  const list = useQuery({ queryKey: ['system-master', kind, keyword], queryFn: () => adminApi.systemMaster(kind, keyword || undefined) })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['system-master', kind] })
  const save = useMutation({
    mutationFn: (v: FormValues) => {
      const hex = typeof v.hex === 'string' || v.hex == null ? v.hex : v.hex.toHexString()
      const body: SystemMasterInput = { ...v, hex: hex ? hex.slice(0, 7).toUpperCase() : null }
      return editing && editing !== 'new' ? adminApi.updateSystemMaster(kind, editing.id, body) : adminApi.createSystemMaster(kind, body)
    },
    onSuccess: (r) => { void message.success(r.message); setEditing(null); refresh() },
    onError: (e) => void message.error(errorOf(e)),
  })
  const remove = useMutation({
    mutationFn: (id: string) => adminApi.deleteSystemMaster(kind, id),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorOf(e)),
  })

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Space wrap>
        <Input.Search allowClear placeholder="Tìm theo tên" onSearch={(v) => setKeyword(v.trim())} style={{ width: 260, maxWidth: '100%' }} />
        <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => { form.resetFields(); setEditing('new') }}>Thêm mới</Button>
      </Space>
      <Table<SystemMasterItem> scroll={{ x: 'max-content' }} rowKey="id" loading={list.isPending} dataSource={list.data ?? []} pagination={{ pageSize: 20, showSizeChanger: true }}
        columns={[
          {
            title: 'Tên',
            render: (_, x) => <Space>{x.hex && <span className="color-swatch" style={{ background: x.hex }} aria-hidden />}{x.name}</Space>,
          },
          ...(kind === 'color' ? [{ title: 'HEX', dataIndex: 'hex' }] : []),
          ...(kind === 'size' ? [{ title: 'Nhóm', dataIndex: 'group' }] : []),
          ...(kind === 'unit' ? [{ title: 'Quy đổi', render: (_: unknown, x: SystemMasterItem) => (x.conversionFactor ? `= ${x.conversionFactor} ${x.baseUnit}` : '—') }] : []),
          ...(kind === 'shelf' ? [{ title: 'Mã', dataIndex: 'code' }, { title: 'Vị trí', dataIndex: 'location' }] : []),
          { title: 'Trạng thái', render: (_, x) => (x.isActive ? <Tag color="green">Hoạt động</Tag> : <Tag>Ngừng</Tag>) },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, x) => (
              <Space>
                <Button size="small" onClick={() => { form.setFieldsValue(x); setEditing(x) }}>Sửa</Button>
                <Popconfirm title={`Xoá "${x.name}"? Bản đã chép sang các shop vẫn giữ nguyên.`} okText="Xoá" cancelText="Không"
                  onConfirm={() => remove.mutateAsync(x.id).catch(() => undefined)}>
                  <Button size="small" danger>Xoá</Button>
                </Popconfirm>
              </Space>
            ),
          },
        ]} />
      <Modal open={!!editing} title={editing === 'new' ? 'Thêm mới' : editing?.name} onCancel={() => setEditing(null)} okText="Lưu" cancelText="Huỷ"
        onOk={() => form.submit()} okButtonProps={{ loading: save.isPending }} forceRender>
        <Form<FormValues> form={form} layout="vertical" onFinish={(v) => save.mutate(v)} initialValues={{ isActive: true, sortOrder: 0 }}>
          <Form.Item name="code" label="Mã"><Input /></Form.Item>
          <Form.Item name="name" label="Tên" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên' }]}><Input /></Form.Item>
          {kind === 'color' && <Form.Item name="hex" label="Màu" rules={[{ required: true, message: 'Vui lòng chọn màu' }]}><ColorPicker showText disabledAlpha format="hex" /></Form.Item>}
          {kind === 'size' && <Form.Item name="group" label="Nhóm"><Input /></Form.Item>}
          {kind === 'unit' && (
            <Space>
              <Form.Item name="conversionFactor" label="Hệ số quy đổi"><InputNumber min={0.0001} /></Form.Item>
              <Form.Item name="baseUnit" label="Đơn vị gốc"><Input /></Form.Item>
            </Space>
          )}
          {kind === 'shelf' && <Form.Item name="location" label="Vị trí"><Input /></Form.Item>}
          <Space>
            <Form.Item name="sortOrder" label="Thứ tự"><InputNumber min={0} /></Form.Item>
            <Form.Item name="isActive" label="Hoạt động" valuePropName="checked"><Switch /></Form.Item>
          </Space>
        </Form>
      </Modal>
    </Space>
  )
}

export default SystemMasterDataPage
