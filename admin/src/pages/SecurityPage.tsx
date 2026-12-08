import { useState } from 'react'
import { Alert, App as AntApp, Button, Form, Input, Modal, Popconfirm, Space, Switch, Table, Tabs, Tag, Typography } from 'antd'
import { DeleteOutlined, EditOutlined, PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { adminApi, type AdminIpRule } from '../api/admin'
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
          description="Quy tắc mật khẩu, không trùng mật khẩu cũ, hạn mật khẩu, khoá khi đăng nhập sai, hết phiên khi không thao tác, OTP. Mỗi lần sửa được ghi nhật ký." />
      ),
    },
    ...(can(permissions, P.SecurityManage)
      ? [{ key: 'ip', label: 'Địa chỉ IP quản trị', children: <IpRulesPanel /> }]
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
      <Table<AdminIpRule> rowKey="id" loading={rules.isPending} dataSource={rules.data?.items ?? []} pagination={false}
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

export default SecurityPage
