import { useState } from 'react'
import { Alert, App as AntApp, Form, Input, Modal, Radio, Typography } from 'antd'
import { useMutation } from '@tanstack/react-query'
import { catalogApi, type CreateShopInput, type CreateShopResult } from '../api/catalog'
import { ApiError } from '../api/http'
import ShopAddressFields from './ShopAddressFields'

/** UC04: the operator creates an approved shop; a new owner account gets a temporary password (shown once, also sent). */
const CreateShopModal = ({ open, onClose, onCreated }: { open: boolean; onClose: () => void; onCreated: () => void }) => {
  const { message } = AntApp.useApp()
  const [form] = Form.useForm<CreateShopInput>()
  const [done, setDone] = useState<CreateShopResult | null>(null)
  const type = Form.useWatch('type', form)
  const create = useMutation({
    mutationFn: catalogApi.createShop,
    onSuccess: (r) => { setDone(r.data); onCreated() },
    onError: (e) => void message.error(e instanceof ApiError ? e.fieldErrors[0]?.message ?? e.message : 'Không tạo được cửa hàng.'),
  })
  const close = () => { setDone(null); form.resetFields(); onClose() }

  if (done) {
    return (
      <Modal open={open} title="Đã tạo cửa hàng" onCancel={close} onOk={close} okText="Xong" cancelButtonProps={{ hidden: true }}>
        {done.newAccount ? (
          <Alert type="success" showIcon message="Đã tạo tài khoản chủ cửa hàng"
            description={<>
              <div>Mật khẩu tạm (chỉ hiện một lần): <Typography.Text code copyable>{done.temporaryPassword}</Typography.Text></div>
              {done.sentTo && <div>Đã gửi thông tin đăng nhập tới {done.sentTo}.</div>}
              <div>Chủ cửa hàng phải đổi mật khẩu ở lần đăng nhập đầu tiên.</div>
            </>} />
        ) : (
          <Alert type="info" showIcon message="Số điện thoại / email đã có tài khoản: tài khoản đó trở thành chủ cửa hàng, mật khẩu giữ nguyên." />
        )}
      </Modal>
    )
  }
  return (
    <Modal open={open} width={720} title="Tạo cửa hàng" onCancel={close} okText="Tạo cửa hàng" cancelText="Huỷ"
      onOk={() => form.submit()} okButtonProps={{ loading: create.isPending }} destroyOnClose>
      <Form<CreateShopInput> form={form} layout="vertical" initialValues={{ type: 'Business' }} onFinish={(v) => create.mutate(v)}>
        <Form.Item name="name" label="Tên cửa hàng" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên' }, { max: 60 }]}><Input /></Form.Item>
        <Form.Item name="type" label="Loại">
          <Radio.Group options={[{ value: 'Business', label: 'Doanh nghiệp' }, { value: 'Personal', label: 'Hộ kinh doanh / cá nhân' }]} />
        </Form.Item>
        <Form.Item name="legalName" label="Tên pháp lý" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên pháp lý' }]}><Input /></Form.Item>
        <Form.Item name="taxCode" label="Mã số thuế" rules={[
          { required: type !== 'Personal', message: 'Doanh nghiệp cần mã số thuế' },
          { pattern: /^\d{10}(-\d{3})?$/, message: '10 số hoặc 10 số-3 số' },
        ]}><Input /></Form.Item>
        <Typography.Title level={5}>Chủ cửa hàng</Typography.Title>
        <Form.Item name="ownerFullName" label="Họ tên" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập họ tên' }]}><Input /></Form.Item>
        <Form.Item name="ownerPhone" label="Số điện thoại"><Input inputMode="tel" /></Form.Item>
        <Form.Item name="ownerEmail" label="Email" extra="Cần ít nhất SĐT hoặc email; thông tin đăng nhập gửi qua email (ưu tiên) hoặc SMS."
          rules={[{ type: 'email', message: 'Email không hợp lệ' }]}><Input /></Form.Item>
        <Typography.Title level={5}>Cửa hàng / kho chính</Typography.Title>
        <ShopAddressFields name="warehouse" />
        <Form.Item name="description" label="Giới thiệu"><Input.TextArea rows={3} /></Form.Item>
      </Form>
    </Modal>
  )
}

export default CreateShopModal
