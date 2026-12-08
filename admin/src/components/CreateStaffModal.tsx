import { useState } from 'react'
import { Alert, App as AntApp, Checkbox, Form, Input, Modal, Switch, Typography } from 'antd'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { adminApi, type CreateStaffInput, type Role } from '../api/admin'
import { ApiError } from '../api/http'

interface Props {
  open: boolean
  roles: Role[]
  onClose: () => void
}

/** UC03 "Thêm nhân viên": the account gets a temporary password, changed at the first sign-in. */
const CreateStaffModal = ({ open, roles, onClose }: Props) => {
  const { modal } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<CreateStaffInput>()
  const [error, setError] = useState('')

  const create = useMutation({
    mutationFn: (values: CreateStaffInput) => adminApi.createStaff(values),
    onSuccess: (r) => {
      void queryClient.invalidateQueries({ queryKey: ['users'] })
      form.resetFields()
      onClose()
      // Shown once: it is never stored in clear
      modal.success({
        title: 'Đã tạo tài khoản nhân viên',
        content: (
          <>
            <Typography.Paragraph>
              Mật khẩu tạm (chỉ hiển thị một lần): <Typography.Text code copyable data-testid="staff-temp-password">{r.temporaryPassword}</Typography.Text>
            </Typography.Paragraph>
            <Typography.Paragraph type="secondary">
              {r.sentTo ? `Đã gửi thông tin đăng nhập tới ${r.sentTo}.` : 'Chưa gửi cho nhân viên — hãy chuyển mật khẩu này qua kênh an toàn.'}
              {' '}Nhân viên phải đổi mật khẩu ở lần đăng nhập đầu tiên.
            </Typography.Paragraph>
          </>
        ),
      })
    },
    onError: (err) => setError(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Tạo tài khoản thất bại.'),
  })

  return (
    <Modal title="Thêm nhân viên" open={open} onCancel={onClose} okText="Tạo tài khoản" cancelText="Huỷ" width={640}
      okButtonProps={{ loading: create.isPending, htmlType: 'submit', form: 'create-staff' }} destroyOnClose>
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      <Form<CreateStaffInput> id="create-staff" form={form} layout="vertical" requiredMark={false} preserve={false}
        initialValues={{ sendCredentials: true, roleIds: [] }}
        onFinish={(v) => { setError(''); create.mutate(v) }}>
        <Form.Item label="Họ tên" name="fullName" rules={[{ required: true, message: 'Vui lòng nhập họ tên.' }, { max: 100 }]}>
          <Input />
        </Form.Item>
        <div style={{ display: 'flex', gap: 12 }}>
          <Form.Item label="Email" name="email" style={{ flex: 1 }} rules={[{ type: 'email', message: 'Email không hợp lệ.' }]}>
            <Input />
          </Form.Item>
          <Form.Item label="Số điện thoại" name="phone" style={{ flex: 1 }}>
            <Input />
          </Form.Item>
        </div>
        <Form.Item label="Tên đăng nhập (không bắt buộc)" name="username">
          <Input placeholder="a-z, 0-9, dấu chấm, gạch dưới" />
        </Form.Item>
        <div style={{ display: 'flex', gap: 12 }}>
          <Form.Item label="Phòng ban" name="department" style={{ flex: 1 }} rules={[{ max: 150 }]}>
            <Input />
          </Form.Item>
          <Form.Item label="Chức vụ" name="position" style={{ flex: 1 }} rules={[{ max: 150 }]}>
            <Input />
          </Form.Item>
        </div>
        <Form.Item label="Vai trò" name="roleIds" rules={[{ required: true, type: 'array', min: 1, message: 'Chọn ít nhất một vai trò.' }]}>
          <Checkbox.Group style={{ display: 'flex', flexDirection: 'column', gap: 6 }}
            options={roles.map((r) => ({ value: r.id, label: `${r.name} (${r.code})` }))} />
        </Form.Item>
        <Form.Item label="Gửi thông tin đăng nhập qua email (hoặc SMS nếu không có email)" name="sendCredentials" valuePropName="checked">
          <Switch />
        </Form.Item>
      </Form>
    </Modal>
  )
}

export default CreateStaffModal
