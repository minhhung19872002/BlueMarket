import { useState } from 'react'
import { Alert, App, Button, Card, DatePicker, Descriptions, Form, Input, Modal, Popconfirm, Select, Space, Table, Tag, Typography } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import dayjs from 'dayjs'
import { ApiError } from '../api/http'
import { LEGAL_TYPE_LABELS, legalApi, type LegalDocument, type LegalDocumentType } from '../api/legal'
import type { MediaAsset } from '../api/seller'
import UploadBox from '../components/UploadBox'
import { formatDateTime } from '../lib/datetime'

const STATUS = {
  Pending: <Tag color="gold">Chờ duyệt</Tag>,
  Approved: <Tag color="green">Đã duyệt</Tag>,
  Rejected: <Tag color="red">Bị từ chối</Tag>,
}

/** UC08: the shop's legal name and tax code change only after the operator approves the request (Phase 17 item 5). */
const LegalIdentityCard = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<{ legalName: string; taxCode?: string }>()
  const [open, setOpen] = useState(false)
  const identity = useQuery({ queryKey: ['legal-identity', shopId], queryFn: () => legalApi.identity(shopId), staleTime: 0 })
  const ask = useMutation({
    mutationFn: (v: { legalName: string; taxCode?: string }) =>
      legalApi.requestIdentityChange(shopId, { legalName: v.legalName.trim(), taxCode: v.taxCode?.trim() || null }),
    onSuccess: (r) => {
      void message.success(r.message)
      setOpen(false)
      void queryClient.invalidateQueries({ queryKey: ['legal-identity', shopId] })
    },
    onError: (e: unknown) => void message.error(e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không gửi được yêu cầu.'),
  })
  const d = identity.data
  return (
    <Card title="Thông tin pháp lý" loading={identity.isLoading} data-testid="legal-identity"
      extra={<Button onClick={() => { form.setFieldsValue({ legalName: d?.legalName ?? '', taxCode: d?.taxCode ?? '' }); setOpen(true) }}
        data-testid="legal-identity-edit">Đổi thông tin pháp lý</Button>}>
      <Descriptions column={1} size="small">
        <Descriptions.Item label="Tên pháp lý">{d?.legalName || '—'}</Descriptions.Item>
        <Descriptions.Item label="Mã số thuế">{d?.taxCode ?? '—'}</Descriptions.Item>
      </Descriptions>
      {d?.requestedAt && (
        <Alert type="warning" showIcon data-testid="legal-identity-pending"
          message={`Chờ duyệt: ${d.pendingLegalName}${d.pendingTaxCode ? ` · MST ${d.pendingTaxCode}` : ''}`}
          description={`Gửi lúc ${formatDateTime(d.requestedAt)}. Thông tin hiện tại vẫn được dùng cho tới khi Ban tổ chức duyệt.`} />
      )}
      {!d?.requestedAt && d?.rejectReason && <Alert type="error" showIcon message="Yêu cầu đổi thông tin pháp lý bị từ chối" description={d.rejectReason} />}
      <Modal open={open} title="Đổi thông tin pháp lý (chờ duyệt)" okText="Gửi duyệt" cancelText="Huỷ" onCancel={() => setOpen(false)}
        onOk={() => form.submit()} okButtonProps={{ loading: ask.isPending }} forceRender>
        <Typography.Paragraph type="secondary">
          Tên pháp lý và mã số thuế phải khớp giấy chứng nhận đăng ký kinh doanh. Thông tin mới chỉ áp dụng sau khi Ban tổ chức duyệt; mô tả, ảnh
          và giới thiệu shop thì sửa ở "Thiết lập shop", có hiệu lực ngay.
        </Typography.Paragraph>
        <Form form={form} layout="vertical" onFinish={(v) => ask.mutate(v)}>
          <Form.Item name="legalName" label="Tên pháp lý" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên pháp lý' }, { max: 200 }]}>
            <Input />
          </Form.Item>
          <Form.Item name="taxCode" label="Mã số thuế" rules={[{ pattern: /^\d{10}(-\d{3})?$/, message: 'Mã số thuế gồm 10 số hoặc 10 số + "-" + 3 số' }]}>
            <Input maxLength={14} />
          </Form.Item>
        </Form>
      </Modal>
    </Card>
  )
}

type Editing = { doc: LegalDocument | null }
type FormValues = { type: LegalDocumentType; title: string; number?: string; expiresOn?: dayjs.Dayjs | null }

/** UC07 / UC08: the shop's legal papers; a new or replaced paper waits for the operator's review again. */
const LegalDocumentsPage = ({ shopId }: { shopId: string }) => {
  const { message } = App.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<FormValues>()
  const [editing, setEditing] = useState<Editing | null>(null)
  const [file, setFile] = useState<MediaAsset | null>(null)
  const list = useQuery({ queryKey: ['legal', shopId], queryFn: () => legalApi.list(shopId), staleTime: 0 })
  const fail = (e: unknown) => void message.error(e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không lưu được.')
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['legal', shopId] })

  const save = useMutation({
    mutationFn: (v: FormValues) => {
      const body = { type: v.type, title: v.title.trim(), number: v.number?.trim() || null, expiresOn: v.expiresOn ? v.expiresOn.format('YYYY-MM-DD') : null, assetId: file!.id }
      return editing?.doc ? legalApi.replace(shopId, editing.doc.id, body) : legalApi.add(shopId, body)
    },
    onSuccess: (r) => { void message.success(r.message); setEditing(null); refresh() },
    onError: fail,
  })
  const remove = useMutation({
    mutationFn: (id: string) => legalApi.remove(shopId, id),
    onSuccess: (r) => { void message.success(r.message); refresh() },
    onError: fail,
  })
  const open = (doc: LegalDocument | null) => {
    setFile(null)
    form.setFieldsValue(doc
      ? { type: doc.type, title: doc.title, number: doc.number ?? undefined, expiresOn: doc.expiresOn ? dayjs(doc.expiresOn) : null }
      : { type: 'BusinessLicense', title: LEGAL_TYPE_LABELS.BusinessLicense, number: undefined, expiresOn: null })
    setEditing({ doc })
  }

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
    <LegalIdentityCard shopId={shopId} />
    <Card title="Hồ sơ pháp lý" extra={<Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => open(null)} data-testid="legal-add">Thêm giấy tờ</Button>}>
      <Typography.Paragraph type="secondary">
        Giấy chứng nhận đăng ký kinh doanh, giấy chứng nhận an toàn thực phẩm… Mỗi giấy tờ mới hoặc bản thay thế sẽ được Ban tổ chức duyệt lại.
      </Typography.Paragraph>
      <Table<LegalDocument> scroll={{ x: 'max-content' }} rowKey="id" loading={list.isLoading} dataSource={list.data ?? []} pagination={false}
        locale={{ emptyText: 'Chưa có giấy tờ nào' }}
        columns={[
          { title: 'Loại', dataIndex: 'type', render: (v: LegalDocumentType) => LEGAL_TYPE_LABELS[v] },
          { title: 'Tên / số hiệu', render: (_, d) => <><div>{d.title}</div>{d.number && <Typography.Text type="secondary">{d.number}</Typography.Text>}</> },
          { title: 'Hết hạn', dataIndex: 'expiresOn', render: (v: string | null) => (v ? dayjs(v).format('DD/MM/YYYY') : '—') },
          {
            title: 'Trạng thái',
            render: (_, d) => <>{STATUS[d.status]}{d.rejectReason && <div><Typography.Text type="danger">{d.rejectReason}</Typography.Text></div>}</>,
          },
          { title: 'Cập nhật', dataIndex: 'uploadedAt', render: (v: string) => formatDateTime(v) },
          {
            title: '', align: 'right',
            render: (_, d) => (
              <Space>
                {d.fileUrl && <Button size="small" href={d.fileUrl} target="_blank" rel="noreferrer">Xem tệp</Button>}
                <Button size="small" onClick={() => open(d)}>Tải bản mới</Button>
                {d.status !== 'Approved' && (
                  <Popconfirm title={`Xoá "${d.title}"?`} okText="Xoá" cancelText="Không" onConfirm={() => remove.mutate(d.id)}>
                    <Button size="small" danger>Xoá</Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]} />
      <Modal open={!!editing} title={editing?.doc ? 'Tải bản mới (chờ duyệt lại)' : 'Thêm giấy tờ'} onCancel={() => setEditing(null)}
        okText="Gửi duyệt" cancelText="Huỷ" onOk={() => form.submit()} okButtonProps={{ loading: save.isPending, disabled: !file }} forceRender>
        <Form<FormValues> form={form} layout="vertical" onFinish={(v) => save.mutate(v)}>
          <Form.Item name="type" label="Loại giấy tờ">
            <Select disabled={!!editing?.doc} options={Object.entries(LEGAL_TYPE_LABELS).map(([value, label]) => ({ value, label }))}
              onChange={(v: LegalDocumentType) => form.setFieldValue('title', LEGAL_TYPE_LABELS[v])} />
          </Form.Item>
          <Form.Item name="title" label="Tên giấy tờ" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên' }, { max: 200 }]}><Input /></Form.Item>
          <Form.Item name="number" label="Số hiệu"><Input maxLength={50} /></Form.Item>
          <Form.Item name="expiresOn" label="Ngày hết hạn"><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item label="Tệp (ảnh hoặc PDF)" required>
            <UploadBox purpose="kyc" label="Tải tệp" accept="image/*,application/pdf" value={file} onChange={setFile} testId="legal-file" />
          </Form.Item>
        </Form>
      </Modal>
    </Card>
    </Space>
  )
}

export default LegalDocumentsPage
