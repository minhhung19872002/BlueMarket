import { useState } from 'react'
import { Alert, App as AntApp, Button, Form, Input, Modal, Popconfirm, Space, Switch, Table, Tabs, Tag, Typography } from 'antd'
import { DeleteOutlined, EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { adminApi, type AdminIpRule, type SecretSetting } from '../api/admin'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'
import { P, can } from '../permissions'
import ParametersPage from './ParametersPage'

/**
 * ATTT cấp độ 2 (QĐ 742/QĐ-BTTTT): one screen for every security setting — password rules, history and expiry,
 * failed sign-ins, idle timeout (SECURITY + AUTH parameters) and the admin address whitelist (mục 2.2).
 */
const SecurityPage = ({ permissions }: { permissions: string[] }) => {
  const tabs = [
    {
      key: 'policy',
      label: 'Mật khẩu, đăng nhập & phiên',
      children: (
        <ParametersPage permissions={permissions} groupsOnly={['SECURITY', 'AUTH']} title="Chính sách bảo mật"
          description="Quy tắc mật khẩu, không trùng mật khẩu cũ, thời gian yêu cầu thay đổi mật khẩu, thời gian mật khẩu hợp lệ, khoá khi đăng nhập sai, hết phiên khi không thao tác, OTP. Mỗi lần sửa được ghi nhật ký." />
      ),
    },
    ...(can(permissions, P.SecurityManage)
      ? [
          { key: 'ip', label: 'Địa chỉ IP quản trị', children: <IpRulesPanel /> },
          { key: 'secrets', label: 'Khoá bí mật', children: <SecretsPanel /> },
        ]
      : []),
  ]
  return <Tabs items={tabs} destroyInactiveTabPane />
}

const IpRulesPanel = () => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [editing, setEditing] = useState<AdminIpRule | 'new' | null>(null)
  const [form] = Form.useForm<{ cidr: string; note: string; isActive: boolean }>()
  const rules = useQuery({ queryKey: ['ip-rules'], queryFn: adminApi.ipRules })

  const save = useMutation({
    mutationFn: (v: { cidr: string; note: string; isActive: boolean }) =>
      adminApi.saveIpRule(editing === 'new' || !editing ? null : editing.id, { cidr: v.cidr, note: v.note || null, isActive: v.isActive }),
    onSuccess: (r) => {
      void message.success(r.message)
      setEditing(null)
      void queryClient.invalidateQueries({ queryKey: ['ip-rules'] })
    },
    onError: (err) => {
      if (err instanceof ApiError && err.fieldErrors.length > 0)
        form.setFields(err.fieldErrors.map((f) => ({ name: f.field as 'cidr' | 'note', errors: [f.message] })))
      else void message.error(err instanceof Error ? err.message : 'Lưu thất bại.')
    },
  })
  const remove = useMutation({
    mutationFn: (id: string) => adminApi.deleteIpRule(id),
    onSuccess: (r) => {
      void message.success(r.message)
      void queryClient.invalidateQueries({ queryKey: ['ip-rules'] })
    },
    onError: (err) => void message.error(err instanceof Error ? err.message : 'Xoá thất bại.'),
  })

  const open = (rule: AdminIpRule | 'new') => {
    setEditing(rule)
    form.setFieldsValue(rule === 'new' ? { cidr: '', note: '', isActive: true } : { cidr: rule.cidr, note: rule.note ?? '', isActive: rule.isActive })
  }
  const active = rules.data?.items.filter((r) => r.isActive).length ?? 0

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Alert type={active > 0 ? 'info' : 'warning'} showIcon
        message={active > 0
          ? `Phân hệ quản trị chỉ nhận truy cập từ ${active} địa chỉ / dải mạng đang bật.`
          : 'Chưa giới hạn: phân hệ quản trị nhận truy cập từ mọi địa chỉ.'}
        description={<>Địa chỉ của bạn: <Typography.Text code>{rules.data?.yourIp ?? 'không xác định'}</Typography.Text>
          {rules.data && !rules.data.yourIpAllowed && <Tag color="red" style={{ marginLeft: 8 }}>không nằm trong danh sách</Tag>}.
          {' '}Hệ thống không cho lưu thay đổi làm chặn chính địa chỉ bạn đang dùng.</>} />
      <Space style={{ justifyContent: 'space-between', width: '100%' }}>
        <Typography.Title level={5} style={{ margin: 0 }}>Danh sách địa chỉ được phép</Typography.Title>
        <Button type="primary" icon={<PlusOutlined aria-hidden />} onClick={() => open('new')} data-testid="add-ip-rule">Thêm địa chỉ</Button>
      </Space>
      <Table<AdminIpRule> scroll={{ x: 'max-content' }} rowKey="id" loading={rules.isPending} dataSource={rules.data?.items ?? []} pagination={false}
        locale={{ emptyText: 'Chưa có địa chỉ nào' }}
        columns={[
          { title: 'Địa chỉ / dải mạng (CIDR)', dataIndex: 'cidr', render: (v: string) => <Typography.Text code>{v}</Typography.Text> },
          { title: 'Ghi chú', dataIndex: 'note', render: (v: string | null) => v ?? '—' },
          { title: 'Trạng thái', dataIndex: 'isActive', render: (v: boolean) => (v ? <Tag color="green">Đang bật</Tag> : <Tag>Tắt</Tag>) },
          { title: 'Thêm lúc', dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, r) => (
              <Space>
                <Button size="small" icon={<EditOutlined aria-hidden />} onClick={() => open(r)}>Sửa</Button>
                <Popconfirm title="Xoá địa chỉ này?" okText="Xoá" cancelText="Huỷ" onConfirm={() => remove.mutate(r.id)}>
                  <Button size="small" danger icon={<DeleteOutlined aria-hidden />} aria-label={`Xoá ${r.cidr}`} />
                </Popconfirm>
              </Space>
            ),
          },
        ]} />
      <Modal title={editing === 'new' ? 'Thêm địa chỉ được phép' : 'Sửa địa chỉ'} open={!!editing} onCancel={() => setEditing(null)}
        okText="Lưu" cancelText="Huỷ" onOk={() => form.submit()} okButtonProps={{ loading: save.isPending }} destroyOnClose>
        <Form form={form} layout="vertical" onFinish={(v) => save.mutate(v)}>
          <Form.Item name="cidr" label="Địa chỉ IP hoặc dải mạng" extra="Ví dụ: 203.113.10.5 hoặc 10.0.0.0/8"
            rules={[{ required: true, message: 'Vui lòng nhập địa chỉ.' }]}>
            <Input autoFocus />
          </Form.Item>
          <Form.Item name="note" label="Ghi chú" rules={[{ max: 200, message: 'Tối đa 200 ký tự.' }]}>
            <Input placeholder="VD: Văn phòng TLĐ, VPN vận hành" />
          </Form.Item>
          <Form.Item name="isActive" label="Đang bật" valuePropName="checked">
            <Switch />
          </Form.Item>
        </Form>
      </Modal>
    </Space>
  )
}

const SOURCE = {
  database: <Tag color="green">Đã nhập (mã hoá)</Tag>,
  environment: <Tag color="blue">Biến môi trường</Tag>,
}

/** ATTT 4.4: provider credentials typed here are stored AES-256-GCM encrypted and never shown again. */
const SecretsPanel = () => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const secrets = useQuery({ queryKey: ['secrets'], queryFn: adminApi.secrets })
  const [editing, setEditing] = useState<SecretSetting | null>(null)
  const [value, setValue] = useState('')
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['secrets'] })
  const fail = (err: unknown) => void message.error(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Thao tác thất bại.')

  const save = useMutation({
    mutationFn: () => adminApi.setSecret(editing!.key, value),
    onSuccess: (r) => {
      void message.success(r.message)
      setEditing(null)
      setValue('')
      refresh()
    },
    onError: fail,
  })
  const clear = useMutation({
    mutationFn: (key: string) => adminApi.clearSecret(key),
    onSuccess: (r) => {
      void message.success(r.message)
      refresh()
    },
    onError: fail,
  })

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Alert type="info" showIcon message="Khoá nghiệp vụ của nhà cung cấp dịch vụ (SMS, email, captcha, đăng nhập Google, cổng thanh toán VNPay / MoMo / ZaloPay) nhập tại đây được mã hoá AES-256 trước khi lưu và không bao giờ hiển thị lại; có hiệu lực trong vòng 1 phút, không cần triển khai lại. Khoá nhập ở đây được ưu tiên hơn biến môi trường; mỗi lần thay đổi được ghi nhật ký (không ghi giá trị). Khoá hạ tầng (CSDL, Redis, MinIO, khoá ký phiên) chỉ đặt bằng biến môi trường / Kubernetes Secret." />
      <Table<SecretSetting> scroll={{ x: 'max-content' }} rowKey="key" loading={secrets.isPending} dataSource={secrets.data ?? []} pagination={false}
        columns={[
          { title: 'Khoá', render: (_, s) => <><span className="cell-main">{s.label}</span><span className="cell-sub">{s.description}</span></> },
          { title: 'Trạng thái', render: (_, s) => s.source ? <>{SOURCE[s.source]}{s.hint && <Typography.Text code>{s.hint}</Typography.Text>}</> : <Tag>Chưa có</Tag> },
          { title: 'Biến môi trường', dataIndex: 'environmentVariable', render: (v: string) => <Typography.Text code>{v}</Typography.Text> },
          { title: 'Cập nhật', dataIndex: 'updatedAt', render: (v: string | null) => (v ? formatDateTime(v) : '—') },
          {
            title: '', key: 'actions', align: 'right',
            render: (_, s) => (
              <Space>
                <Button size="small" icon={<EditOutlined aria-hidden />} onClick={() => { setEditing(s); setValue('') }}>Nhập khoá</Button>
                {s.source === 'database' && (
                  <Popconfirm title="Xoá khoá đã nhập? Hệ thống sẽ dùng biến môi trường (nếu có)." okText="Xoá" cancelText="Không"
                    onConfirm={() => clear.mutateAsync(s.key).catch(() => undefined)}>
                    <Button size="small" danger icon={<DeleteOutlined aria-hidden />}>Xoá</Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]} />
      <Modal title={editing?.label} open={!!editing} onCancel={() => setEditing(null)} okText="Lưu" cancelText="Huỷ"
        okButtonProps={{ disabled: !value.trim(), loading: save.isPending }} onOk={() => save.mutate()} destroyOnClose>
        <Typography.Paragraph type="secondary">Giá trị mới thay thế giá trị cũ. Sau khi lưu sẽ không xem lại được.</Typography.Paragraph>
        <Input.Password autoComplete="new-password" value={value} onChange={(e) => setValue(e.target.value)} data-testid="secret-value" />
      </Modal>
    </Space>
  )
}

export default SecurityPage
