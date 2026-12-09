import { useEffect, useState } from 'react'
import { Alert, App as AntApp, Form, Input, Modal } from 'antd'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { adminApi, type AdminUser, type UpdateStaffInput } from '../api/admin'
import { ApiError } from '../api/http'

interface Props {
  user: AdminUser | null
  onClose: () => void
}

/** UC03 "Sửa": name, contact, sign-in name and work details of a staff account. */
const EditStaffModal = ({ user, onClose }: Props) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<UpdateStaffInput>()
  const [error, setError] = useState('')

  useEffect(() => {
    if (!user) return
    setError('')
    form.setFieldsValue({
      fullName: user.fullName, phone: user.phone ?? '', email: user.email ?? '', username: user.username ?? '',
      department: user.department ?? '', position: user.position ?? '',
    })
  }, [user, form])

  const save = useMutation({
    mutationFn: (values: UpdateStaffInput) => adminApi.updateStaff(user!.id, values),
    onSuccess: (r) => {
      void message.success(r.message)
      void queryClient.invalidateQueries({ queryKey: ['users'] })
      onClose()
    },
    onError: (err) => setError(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Lưu thất bại.'),
  })

  return (
    <Modal title={`Sửa nhân viên — ${user?.fullName ?? ''}`} open={!!user} onCancel={onClose} okText="Lưu" cancelText="Huỷ" width={640}
      okButtonProps={{ loading: save.isPending, htmlType: 'submit', form: 'edit-staff' }} forceRender>
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      <Form<UpdateStaffInput> id="edit-staff" form={form} layout="vertical" requiredMark={false}
        onFinish={(v) => { setError(''); save.mutate(v) }}>
        <Form.Item label="Họ tên" name="fullName" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập họ tên.' }, { max: 100 }]}>
          <Input data-testid="staff-fullname" />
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
      </Form>
    </Modal>
  )
}

export default EditStaffModal
