import { useEffect, useState } from 'react'
import { Alert, App as AntApp, Modal, Select, Space, Spin, Tag, Typography } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { adminApi } from '../api/admin'
import { ApiError } from '../api/http'

interface Props {
  user: { id: string; fullName: string } | null
  onClose: () => void
}

/**
 * UC02 "Phân quyền cho người dùng": permissions granted to or withdrawn from one user on top of their roles.
 * Effective = role permissions + granted − denied; the user signs in again to receive them.
 */
const UserPermissionsModal = ({ user, onClose }: Props) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [granted, setGranted] = useState<string[]>([])
  const [denied, setDenied] = useState<string[]>([])
  const catalogue = useQuery({ queryKey: ['permissions'], queryFn: adminApi.permissions, enabled: !!user })
  const current = useQuery({ queryKey: ['user-permissions', user?.id], queryFn: () => adminApi.userPermissions(user!.id), enabled: !!user })

  useEffect(() => {
    setGranted(current.data?.granted ?? [])
    setDenied(current.data?.denied ?? [])
  }, [current.data])

  const save = useMutation({
    mutationFn: () => adminApi.setUserPermissions(user!.id, granted, denied),
    onSuccess: (r) => {
      void message.success(r.message)
      void queryClient.invalidateQueries({ queryKey: ['user-permissions', user?.id] })
      onClose()
    },
    onError: (err) => void message.error(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Lưu thất bại.'),
  })

  const options = (exclude: string[]) => (catalogue.data ?? [])
    .filter((p) => !exclude.includes(p.code))
    .map((p) => ({ value: p.code, label: `${p.module} — ${p.name}`, title: p.code }))
  const fromRoles = current.data?.fromRoles ?? []

  return (
    <Modal title={`Quyền riêng của ${user?.fullName ?? ''}`} open={!!user} onCancel={onClose} width={640}
      okText="Lưu" cancelText="Huỷ" onOk={() => save.mutate()} okButtonProps={{ loading: save.isPending }} destroyOnClose>
      {current.isPending ? <Spin /> : (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Alert type="info" showIcon message="Quyền hiệu lực = quyền từ vai trò + quyền cấp thêm − quyền loại trừ. Người dùng cần đăng nhập lại để nhận quyền mới." />
          <div>
            <Typography.Text strong>Vai trò: </Typography.Text>
            {(current.data?.roleCodes ?? []).length > 0
              ? current.data!.roleCodes.map((r) => <Tag key={r}>{r}</Tag>)
              : <Typography.Text type="secondary">chưa có</Typography.Text>}
            <Typography.Text type="secondary"> · {fromRoles.includes('*') ? 'toàn quyền' : `${fromRoles.length} quyền từ vai trò`}</Typography.Text>
          </div>
          <div>
            <Typography.Text strong>Cấp thêm</Typography.Text>
            <Select mode="multiple" style={{ width: '100%' }} placeholder="Chọn quyền cấp thêm" value={granted} onChange={setGranted}
              options={options([...denied, '*', ...fromRoles])} optionFilterProp="label" data-testid="granted-permissions" />
          </div>
          <div>
            <Typography.Text strong>Loại trừ</Typography.Text>
            <Select mode="multiple" style={{ width: '100%' }} placeholder="Chọn quyền loại trừ (thắng quyền của vai trò)" value={denied}
              onChange={setDenied} options={options([...granted, '*'])} optionFilterProp="label" data-testid="denied-permissions" />
          </div>
        </Space>
      )}
    </Modal>
  )
}

export default UserPermissionsModal
