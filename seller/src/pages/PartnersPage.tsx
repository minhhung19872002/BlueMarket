import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import {
  Alert, App, Button, Card, Descriptions, Drawer, Form, Input, InputNumber, Modal, Popconfirm, Select, Space, Switch, Table, Tag, Typography, Upload,
} from 'antd'
import { DownloadOutlined, PlusOutlined, UploadOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/http'
import { sellerApi } from '../api/seller'
import { saveBlob } from '../api/productQr'
import {
  PARTNER_TYPE_LABELS, partnersApi, type PartnerAddress, type PartnerAddressInput, type PartnerFilter, type PartnerImportResult,
  type PartnerInput, type PartnerRow, type PartnerType,
} from '../api/partners'
import { formatDateTime } from '../lib/datetime'
import { formatPrice } from '../lib/money'

const PAGE_SIZES = ['10', '20', '50', '100']
const vnd = (v: number | null) => (v === null ? 'Không giới hạn' : formatPrice(v))
const errorOf = (e: unknown) => (e instanceof ApiError ? e.fieldErrors?.[0]?.message ?? e.message : 'Không lưu được.')

/** UC10: customers / suppliers of the shop — filters and paging in the URL, bulk status / delete, Excel import and export. */
const PartnersPage = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [params, setParams] = useSearchParams()
  const page = Number(params.get('page') ?? 1)
  const pageSize = Number(params.get('pageSize') ?? 20)
  const filter: PartnerFilter = {
    keyword: params.get('q') ?? undefined,
    type: (params.get('type') as PartnerType | null) ?? undefined,
    isActive: params.get('status') ? params.get('status') === 'active' : undefined,
    sort: params.get('sort') ?? undefined,
  }
  const [selected, setSelected] = useState<string[]>([])
  const [editing, setEditing] = useState<PartnerRow | 'new' | null>(null)
  const [viewing, setViewing] = useState<string | null>(null)
  const [importing, setImporting] = useState(false)
  const [importResult, setImportResult] = useState<PartnerImportResult | null>(null)

  const setParam = (patch: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params)
    for (const [k, v] of Object.entries(patch)) if (v) next.set(k, v); else next.delete(k)
    if (!('page' in patch)) next.delete('page')
    setParams(next, { replace: true })
  }

  const key = ['partners', shopId]
  const list = useQuery({ queryKey: [...key, page, pageSize, filter], queryFn: () => partnersApi.list(shopId, filter, page, pageSize) })
  const refresh = () => void queryClient.invalidateQueries({ queryKey: key })
  const done = (r: { message: string }) => { void message.success(r.message); setSelected([]); refresh() }
  const setActive = useMutation({ mutationFn: (v: boolean) => partnersApi.setActive(shopId, selected, v), onSuccess: done, onError: (e) => message.error(errorOf(e)) })
  const remove = useMutation({ mutationFn: () => partnersApi.remove(shopId, selected), onSuccess: done, onError: (e) => message.error(errorOf(e)) })
  const file = async (load: () => Promise<Blob>, name: string) => {
    try { saveBlob(await load(), name) } catch (e) { void message.error(errorOf(e)) }
  }
  const upload = async (f: File) => {
    setImporting(true)
    try {
      const r = await partnersApi.importSheet(shopId, f)
      setImportResult(r.data)
      void message.success(r.message)
      refresh()
    } catch (e) {
      void message.error(errorOf(e))
    } finally {
      setImporting(false)
    }
  }

  return (
    <Card title="Khách hàng / nhà cung cấp" extra={
      <Space wrap>
        <Button icon={<DownloadOutlined aria-hidden />} onClick={() => void file(() => partnersApi.template(shopId), 'mau-khach-hang-nha-cung-cap.xlsx')}>
          Tải file mẫu
        </Button>
        <Upload accept=".xlsx" showUploadList={false} beforeUpload={(f) => { void upload(f); return false }}>
          <Button icon={<UploadOutlined aria-hidden />} loading={importing} data-testid="partner-import">Import Excel</Button>
        </Upload>
        <Button onClick={() => void file(() => partnersApi.exportSheet(shopId, filter), 'khach-hang-nha-cung-cap.xlsx')} data-testid="partner-export">
          Xuất Excel
        </Button>
        <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => setEditing('new')} data-testid="partner-add">Thêm mới</Button>
      </Space>
    }>
      <Space wrap style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder="Tên, mã, SĐT, MST (không dấu)" defaultValue={filter.keyword} style={{ width: 300, maxWidth: '100%' }}
          onSearch={(v) => setParam({ q: v.trim() || undefined })} data-testid="partner-search" />
        <Select allowClear placeholder="Loại" style={{ width: 160 }} value={filter.type} onChange={(v?: string) => setParam({ type: v })}
          options={Object.entries(PARTNER_TYPE_LABELS).map(([value, label]) => ({ value, label }))} />
        <Select allowClear placeholder="Trạng thái" style={{ width: 160 }} value={params.get('status') ?? undefined}
          onChange={(v?: string) => setParam({ status: v })} options={[{ value: 'active', label: 'Hoạt động' }, { value: 'inactive', label: 'Ngừng' }]} />
      </Space>
      {selected.length > 0 && (
        <Space style={{ marginBottom: 12 }}>
          <Typography.Text>Đã chọn {selected.length}</Typography.Text>
          <Button size="small" onClick={() => setActive.mutate(true)}>Kích hoạt</Button>
          <Button size="small" onClick={() => setActive.mutate(false)}>Ngừng</Button>
          <Popconfirm title={`Xoá ${selected.length} đối tác?`} okText="Xoá" cancelText="Không" onConfirm={() => remove.mutate()}>
            <Button size="small" danger>Xoá</Button>
          </Popconfirm>
        </Space>
      )}
      <Table<PartnerRow> scroll={{ x: 'max-content' }} rowKey="id" loading={list.isLoading} dataSource={list.data?.items ?? []}
        rowSelection={{ selectedRowKeys: selected, onChange: (k) => setSelected(k as string[]) }}
        onChange={(_, __, sorter) => {
          const s = Array.isArray(sorter) ? sorter[0] : sorter
          setParam({ sort: s?.order ? `${s.order === 'descend' ? '-' : ''}${String(s.field)}` : undefined })
        }}
        pagination={{
          current: page, pageSize, total: list.data?.totalCount ?? 0, showSizeChanger: true, pageSizeOptions: PAGE_SIZES,
          showTotal: (t) => `${t} đối tác`, onChange: (p, ps) => setParam({ page: String(p), pageSize: String(ps) }),
        }}
        columns={[
          { title: 'Mã', dataIndex: 'code', sorter: true, width: 130 },
          { title: 'Tên', dataIndex: 'name', sorter: true, render: (v: string, r) => <Typography.Link onClick={() => setViewing(r.id)}>{v}</Typography.Link> },
          { title: 'Loại', dataIndex: 'type', render: (v: PartnerType) => PARTNER_TYPE_LABELS[v] },
          { title: 'SĐT', dataIndex: 'phone', render: (v: string | null) => v ?? '—' },
          { title: 'MST', dataIndex: 'taxCode', render: (v: string | null) => v ?? '—' },
          { title: 'Nhóm', dataIndex: 'groupName', render: (v: string | null) => v ?? '—' },
          { title: 'Hạn mức nợ', dataIndex: 'debtLimit', render: vnd },
          { title: 'Trạng thái', dataIndex: 'isActive', render: (v: boolean) => (v ? <Tag color="green">Hoạt động</Tag> : <Tag>Ngừng</Tag>) },
          {
            title: '', align: 'right',
            render: (_, r) => (
              <Space>
                <Button size="small" onClick={() => setViewing(r.id)}>Xem</Button>
                <Button size="small" onClick={() => setEditing(r)}>Sửa</Button>
              </Space>
            ),
          },
        ]} />

      {editing && (
        <PartnerModal shopId={shopId} partner={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onSaved={refresh} />
      )}
      {viewing && <PartnerDrawer shopId={shopId} id={viewing} onClose={() => setViewing(null)} onChanged={refresh} />}
      <Modal open={!!importResult} title="Kết quả import" footer={null} onCancel={() => setImportResult(null)} width={720}>
        {importResult && (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Alert type={importResult.errors.length ? 'warning' : 'success'} showIcon
              message={`${importResult.total} dòng: thêm ${importResult.created}, cập nhật ${importResult.updated}, lỗi ${new Set(importResult.errors.map((e) => e.row)).size}`} />
            {importResult.errors.length > 0 && (
              <Table scroll={{ x: 'max-content' }} size="small" rowKey={(e) => `${e.row}-${e.column}-${e.message}`} dataSource={importResult.errors} pagination={{ pageSize: 10 }}
                columns={[{ title: 'Dòng', dataIndex: 'row', width: 70 }, { title: 'Cột', dataIndex: 'column', width: 160 }, { title: 'Lỗi', dataIndex: 'message' }]} />
            )}
          </Space>
        )}
      </Modal>
    </Card>
  )
}

const PartnerModal = ({ shopId, partner, onClose, onSaved }: { shopId: string; partner: PartnerRow | null; onClose: () => void; onSaved: () => void }) => {
  const { message } = App.useApp()
  const [form] = Form.useForm<PartnerInput>()
  const save = useMutation({
    mutationFn: (v: PartnerInput) => (partner ? partnersApi.update(shopId, partner.id, v) : partnersApi.create(shopId, v)),
    onSuccess: (r) => { void message.success(r.message); onSaved(); onClose() },
    onError: (e) => void message.error(errorOf(e)),
  })
  return (
    <Modal open title={partner ? `Sửa ${partner.code}` : 'Thêm khách hàng / nhà cung cấp'} onCancel={onClose} cancelText="Huỷ" okText="Lưu"
      onOk={() => form.submit()} confirmLoading={save.isPending} width={640}>
      <Form<PartnerInput> form={form} layout="vertical" onFinish={(v) => save.mutate({ ...v, isActive: v.isActive ?? true })}
        initialValues={partner ?? { type: 'Customer', isActive: true }}>
        <Space.Compact block>
          <Form.Item name="code" label="Mã" style={{ flex: 1 }} extra="Để trống để tự sinh"><Input maxLength={30} /></Form.Item>
          <Form.Item name="type" label="Loại" style={{ flex: 1 }}>
            <Select options={Object.entries(PARTNER_TYPE_LABELS).map(([value, label]) => ({ value, label }))} />
          </Form.Item>
        </Space.Compact>
        <Form.Item name="name" label="Tên" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên' }]}><Input maxLength={200} /></Form.Item>
        <Space.Compact block>
          <Form.Item name="taxCode" label="Mã số thuế" style={{ flex: 1 }}><Input maxLength={14} /></Form.Item>
          <Form.Item name="phone" label="Số điện thoại" style={{ flex: 1 }}><Input maxLength={20} inputMode="tel" /></Form.Item>
        </Space.Compact>
        <Space.Compact block>
          <Form.Item name="email" label="Email" style={{ flex: 1 }}><Input maxLength={200} /></Form.Item>
          <Form.Item name="contactName" label="Người liên hệ" style={{ flex: 1 }}><Input maxLength={100} /></Form.Item>
        </Space.Compact>
        <Space.Compact block>
          <Form.Item name="groupName" label="Nhóm" style={{ flex: 1 }}><Input maxLength={100} /></Form.Item>
          <Form.Item name="debtLimit" label="Hạn mức công nợ (₫)" style={{ flex: 1 }}>
            <InputNumber<number> min={0} step={1_000_000} style={{ width: '100%' }} placeholder="Không giới hạn" />
          </Form.Item>
        </Space.Compact>
        <Form.Item name="note" label="Ghi chú"><Input.TextArea rows={2} maxLength={1000} /></Form.Item>
        <Form.Item name="isActive" label="Hoạt động" valuePropName="checked"><Switch /></Form.Item>
      </Form>
    </Modal>
  )
}

const AddressModal = ({ shopId, partnerId, address, onClose, onSaved }: {
  shopId: string; partnerId: string; address: PartnerAddress | null; onClose: () => void; onSaved: () => void
}) => {
  const { message } = App.useApp()
  const [form] = Form.useForm<PartnerAddressInput>()
  const province = Form.useWatch('provinceCode', form) ?? address?.provinceCode
  const provinces = useQuery({ queryKey: ['div', ''], queryFn: () => sellerApi.divisions(), staleTime: Infinity })
  const wards = useQuery({ queryKey: ['div', province], queryFn: () => sellerApi.divisions(province), enabled: !!province, staleTime: Infinity })
  const save = useMutation({
    mutationFn: (v: PartnerAddressInput) =>
      address ? partnersApi.updateAddress(shopId, partnerId, address.id, v) : partnersApi.addAddress(shopId, partnerId, v),
    onSuccess: (r) => { void message.success(r.message); onSaved(); onClose() },
    onError: (e) => void message.error(errorOf(e)),
  })
  return (
    <Modal open title={address ? 'Sửa địa chỉ' : 'Thêm địa chỉ'} onCancel={onClose} cancelText="Huỷ" okText="Lưu" onOk={() => form.submit()}
      confirmLoading={save.isPending}>
      <Form<PartnerAddressInput> form={form} layout="vertical" onFinish={(v) => save.mutate(v)} initialValues={address ?? { label: 'Địa chỉ' }}>
        <Form.Item name="label" label="Tên gợi nhớ"><Input maxLength={50} /></Form.Item>
        <Space.Compact block>
          <Form.Item name="contactName" label="Người nhận" style={{ flex: 1 }}><Input maxLength={100} /></Form.Item>
          <Form.Item name="phone" label="SĐT" style={{ flex: 1 }}><Input maxLength={20} /></Form.Item>
        </Space.Compact>
        <Form.Item name="provinceCode" label="Tỉnh / thành" rules={[{ required: true, message: 'Chọn tỉnh/thành' }]}>
          <Select showSearch optionFilterProp="label" options={(provinces.data ?? []).map((d) => ({ value: d.code, label: d.name }))}
            onChange={() => form.setFieldValue('wardCode', undefined)} />
        </Form.Item>
        <Form.Item name="wardCode" label="Xã / phường" rules={[{ required: true, message: 'Chọn xã/phường' }]}>
          <Select showSearch optionFilterProp="label" disabled={!province} options={(wards.data ?? []).map((d) => ({ value: d.code, label: d.name }))} />
        </Form.Item>
        <Form.Item name="street" label="Địa chỉ chi tiết" rules={[{ required: true, whitespace: true, message: 'Nhập địa chỉ chi tiết' }]}>
          <Input maxLength={255} />
        </Form.Item>
      </Form>
    </Modal>
  )
}

const PartnerDrawer = ({ shopId, id, onClose, onChanged }: { shopId: string; id: string; onClose: () => void; onChanged: () => void }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const detail = useQuery({ queryKey: ['partner', shopId, id], queryFn: () => partnersApi.get(shopId, id) })
  const [address, setAddress] = useState<PartnerAddress | 'new' | null>(null)
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ['partner', shopId, id] }); onChanged() }
  const act = useMutation({
    mutationFn: (a: { kind: 'default' | 'delete'; addressId: string }) =>
      a.kind === 'default' ? partnersApi.defaultAddress(shopId, id, a.addressId) : partnersApi.removeAddress(shopId, id, a.addressId),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: (e) => void message.error(errorOf(e)),
  })
  const p = detail.data
  return (
    <Drawer open width={720} title={p ? `${p.code} — ${p.name}` : 'Đối tác'} onClose={onClose} loading={detail.isLoading}>
      {p && (
        <Space direction="vertical" style={{ width: '100%' }} size="large">
          <Descriptions column={2} size="small" bordered>
            <Descriptions.Item label="Loại">{PARTNER_TYPE_LABELS[p.type]}</Descriptions.Item>
            <Descriptions.Item label="Trạng thái">{p.isActive ? 'Hoạt động' : 'Ngừng'}</Descriptions.Item>
            <Descriptions.Item label="MST">{p.taxCode ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="SĐT">{p.phone ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Email">{p.email ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Người liên hệ">{p.contactName ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Nhóm">{p.groupName ?? '—'}</Descriptions.Item>
            <Descriptions.Item label="Hạn mức công nợ">{vnd(p.debtLimit)}</Descriptions.Item>
            <Descriptions.Item label="Tạo lúc">{formatDateTime(p.createdAt)}</Descriptions.Item>
            <Descriptions.Item label="Cập nhật">{p.updatedAt ? formatDateTime(p.updatedAt) : '—'}</Descriptions.Item>
            <Descriptions.Item label="Ghi chú" span={2}>{p.note ?? '—'}</Descriptions.Item>
          </Descriptions>
          <Card size="small" title="Địa chỉ" extra={<Button size="small" icon={<PlusOutlined aria-hidden />} onClick={() => setAddress('new')}
            data-testid="partner-address-add">Thêm địa chỉ</Button>}>
            <Table<PartnerAddress> scroll={{ x: 'max-content' }} rowKey="id" size="small" pagination={false} dataSource={p.addresses} locale={{ emptyText: 'Chưa có địa chỉ' }}
              columns={[
                { title: 'Tên', render: (_, a) => <>{a.label} {a.isDefault && <Tag color="blue">Mặc định</Tag>}</> },
                { title: 'Địa chỉ', render: (_, a) => [a.street, a.wardName, a.provinceName].filter(Boolean).join(', ') },
                { title: 'Liên hệ', render: (_, a) => [a.contactName, a.phone].filter(Boolean).join(' · ') || '—' },
                {
                  title: '', align: 'right',
                  render: (_, a) => (
                    <Space size={4}>
                      {!a.isDefault && <Button size="small" onClick={() => act.mutate({ kind: 'default', addressId: a.id })}>Đặt mặc định</Button>}
                      <Button size="small" onClick={() => setAddress(a)}>Sửa</Button>
                      <Popconfirm title="Xoá địa chỉ này?" okText="Xoá" cancelText="Không" onConfirm={() => act.mutate({ kind: 'delete', addressId: a.id })}>
                        <Button size="small" danger>Xoá</Button>
                      </Popconfirm>
                    </Space>
                  ),
                },
              ]} />
          </Card>
        </Space>
      )}
      {address && (
        <AddressModal shopId={shopId} partnerId={id} address={address === 'new' ? null : address} onClose={() => setAddress(null)} onSaved={refresh} />
      )}
    </Drawer>
  )
}

export default PartnersPage
