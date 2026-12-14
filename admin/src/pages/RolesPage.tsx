import { useDeferredValue, useState } from 'react'
import { App as AntApp, Button, Form, Input, Modal, Popconfirm, Space, Table, Tag, Typography } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { adminApi, type Role } from '../api/admin'
import { ApiError } from '../api/http'
import { P, can } from '../permissions'
import { ToneTag } from '../components/StatusTag'
import PermissionMatrix from '../components/PermissionMatrix'

interface RoleForm {
  code: string
  name: string
  description: string
  permissions: string[]
}

const RolesPage = ({ permissions }: { permissions: string[] }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const catalog = useQuery({ queryKey: ['permissions'], queryFn: adminApi.permissions })
  const [editing, setEditing] = useState<Role | 'new' | null>(null)
  const [viewing, setViewing] = useState<Role | null>(null)
  const [query, setQuery] = useState('')
  // UC02 Tìm kiếm: searched on the server (no diacritics needed), as the user types
  const search = useDeferredValue(query.trim())
  const roles = useQuery({ queryKey: ['roles', search], queryFn: () => adminApi.roles(search), placeholderData: (prev) => prev })
  const [form] = Form.useForm<RoleForm>()
  const canManage = can(permissions, P.RoleManage)

  const refresh = (text: string) => {
    void message.success(text)
    void queryClient.invalidateQueries({ queryKey: ['roles'] })
  }
  const fail = (err: unknown) => void message.error(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Thao tác thất bại.')

  const save = useMutation({
    mutationFn: (values: RoleForm) => {
      const body = { ...values, description: values.description ?? '', permissions: values.permissions ?? [] }
      return editing && editing !== 'new' ? adminApi.updateRole(editing.id, body) : adminApi.createRole(body)
    },
    onSuccess: (r) => {
      setEditing(null)
      refresh(r.message)
    },
    onError: fail,
  })
  const remove = useMutation({ mutationFn: adminApi.deleteRole, onSuccess: (r) => refresh(r.message), onError: fail })

  const open = (role: Role | 'new') => {
    setEditing(role)
    form.setFieldsValue(role === 'new'
      ? { code: '', name: '', description: '', permissions: [] }
      : { code: role.code, name: role.name, description: role.description, permissions: role.permissions })
  }

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Space style={{ justifyContent: 'space-between', width: '100%' }}>
        <Typography.Title level={3} style={{ margin: 0 }}>Vai trò &amp; quyền</Typography.Title>
        {canManage && <Button type="primary" onClick={() => open('new')}>Thêm vai trò</Button>}
      </Space>
      <Input.Search allowClear placeholder="Tìm theo mã, tên, mô tả" style={{ maxWidth: 360 }} value={query}
        onChange={(e) => setQuery(e.target.value)} data-testid="role-search" />
      <Table<Role> scroll={{ x: 'max-content' }}
        rowKey="id"
        loading={roles.isPending}
        dataSource={roles.data ?? []}
        pagination={false}
        columns={[
          { title: 'Mã', dataIndex: 'code', render: (c: string, r) => <Space>{c}{r.isSystem && <Tag>Hệ thống</Tag>}</Space> },
          { title: 'Tên', dataIndex: 'name' },
          {
            title: 'Quyền',
            dataIndex: 'permissions',
            render: (ps: string[]) => (ps.includes('*') ? <ToneTag tone="warning">Toàn quyền</ToneTag> : `${ps.length} quyền`),
          },
          { title: 'Số người', dataIndex: 'userCount' },
          {
            title: '',
            render: (_, r) => (
              <Space>
                {/* UC02 Xem chi tiết: read-only, for anyone who may see roles */}
                <Button size="small" onClick={() => setViewing(r)}>Chi tiết</Button>
                {canManage && <Button size="small" onClick={() => open(r)}>Sửa</Button>}
                {canManage && !r.isSystem && (
                  <Popconfirm title="Xoá vai trò này?" okText="Xoá" cancelText="Huỷ" onConfirm={() => remove.mutate(r.id)}>
                    <Button size="small" danger>Xoá</Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />

      <Modal title={`Chi tiết vai trò ${viewing?.code ?? ''}`} open={!!viewing} width={1100} onCancel={() => setViewing(null)}
        footer={<Button onClick={() => setViewing(null)}>Đóng</Button>}>
        {viewing && (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Typography.Text strong>{viewing.name}</Typography.Text>
            {viewing.description && <Typography.Text type="secondary">{viewing.description}</Typography.Text>}
            <Typography.Text>Số người đang có vai trò: {viewing.userCount}</Typography.Text>
            <PermissionMatrix catalog={catalog.data ?? []} value={viewing.permissions} disabled />
          </Space>
        )}
      </Modal>

      <Modal title={editing === 'new' ? 'Thêm vai trò' : 'Sửa vai trò'} open={!!editing} width={1100} onCancel={() => setEditing(null)}
        okText="Lưu" cancelText="Huỷ" onOk={() => form.submit()} okButtonProps={{ loading: save.isPending }}>
        <Form<RoleForm> form={form} layout="vertical" onFinish={(v) => save.mutate(v)} requiredMark={false}>
          <Form.Item label="Mã vai trò" name="code" rules={[{ required: true, message: 'Vui lòng nhập mã.' }]}>
            <Input disabled={editing !== 'new'} placeholder="VD: KIEM_DUYET" />
          </Form.Item>
          <Form.Item label="Tên" name="name" rules={[{ required: true, message: 'Vui lòng nhập tên.' }]}>
            <Input />
          </Form.Item>
          <Form.Item label="Mô tả" name="description">
            <Input.TextArea rows={2} />
          </Form.Item>
          {/* UC02: chức năng × hành động; tick a module (row), an action (column) or everything at once */}
          <Form.Item label="Phân quyền cho nhóm quyền" name="permissions">
            <PermissionMatrix catalog={catalog.data ?? []} />
          </Form.Item>
        </Form>
      </Modal>
    </Space>
  )
}

export default RolesPage
