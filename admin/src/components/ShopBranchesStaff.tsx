import { useState } from 'react'
import { App as AntApp, Button, Form, Input, Modal, Space, Table, Tag, Typography } from 'antd'
import { PlusOutlined } from '@ant-design/icons'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { catalogApi, type ShopAddressInput, type ShopBranch, type ShopStaffMember } from '../api/catalog'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'
import ShopAddressFields from './ShopAddressFields'

const ROLE: Record<string, string> = { Owner: 'Chủ shop', Manager: 'Quản lý', CustomerService: 'CSKH', Warehouse: 'Kho' }

/** UC04 in the shop drawer: its branches (with "Thêm shop chi nhánh") and its staff. */
const ShopBranchesStaff = ({ shopId, canEdit }: { shopId: string; canEdit: boolean }) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [adding, setAdding] = useState(false)
  const [form] = Form.useForm<{ name: string; address: ShopAddressInput }>()
  const branches = useQuery({ queryKey: ['shop-branches', shopId], queryFn: () => catalogApi.shopBranches(shopId) })
  const staff = useQuery({ queryKey: ['shop-staff', shopId], queryFn: () => catalogApi.shopStaff(shopId) })
  const add = useMutation({
    mutationFn: (v: { name: string; address: ShopAddressInput }) => catalogApi.addShopBranch(shopId, v),
    onSuccess: (r) => {
      void message.success(r.message)
      setAdding(false)
      form.resetFields()
      void queryClient.invalidateQueries({ queryKey: ['shop-branches', shopId] })
    },
    onError: (e) => void message.error(e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không lưu được.'),
  })

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Space style={{ justifyContent: 'space-between', width: '100%' }}>
        <Typography.Title level={5} style={{ margin: 0 }}>Chi nhánh</Typography.Title>
        {canEdit && <Button size="small" icon={<PlusOutlined aria-hidden />} onClick={() => setAdding(true)}>Thêm chi nhánh</Button>}
      </Space>
      <Table<ShopBranch> scroll={{ x: 'max-content' }} rowKey="id" size="small" pagination={false} loading={branches.isPending} dataSource={branches.data ?? []}
        columns={[
          { title: 'Tên', render: (_, b) => <>{b.name} {b.isPickupDefault && <Tag>Mặc định</Tag>}</> },
          { title: 'Quản lý', render: (_, b) => <><span className="cell-main">{b.contactName}</span><span className="cell-sub">{b.phone}</span></> },
          { title: 'Địa chỉ', dataIndex: 'address' },
        ]} />
      <Typography.Title level={5} style={{ margin: 0 }}>Nhân viên của cửa hàng</Typography.Title>
      <Table<ShopStaffMember> scroll={{ x: 'max-content' }} rowKey="userId" size="small" pagination={false} loading={staff.isPending} dataSource={staff.data ?? []}
        columns={[
          { title: 'Họ tên', render: (_, s) => <><span className="cell-main">{s.fullName}</span><span className="cell-sub">{s.phoneMasked ?? s.email}</span></> },
          { title: 'Vai trò', dataIndex: 'role', render: (v: string) => ROLE[v] ?? v },
          { title: 'Trạng thái', dataIndex: 'isLocked', render: (v: boolean) => (v ? <Tag color="red">Khoá</Tag> : <Tag color="green">Hoạt động</Tag>) },
          { title: 'Tham gia', dataIndex: 'joinedAt', render: (v: string) => formatDateTime(v) },
        ]} />
      <Modal open={adding} title="Thêm shop chi nhánh" onCancel={() => setAdding(false)} okText="Thêm" cancelText="Huỷ"
        onOk={() => form.submit()} okButtonProps={{ loading: add.isPending }} forceRender>
        <Form form={form} layout="vertical" onFinish={(v) => add.mutate(v)}>
          <Form.Item name="name" label="Tên chi nhánh" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên' }]}><Input /></Form.Item>
          <ShopAddressFields name="address" contactLabel="Người quản lý" />
        </Form>
      </Modal>
    </Space>
  )
}

export default ShopBranchesStaff
