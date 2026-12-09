import { useEffect, useState } from 'react'
import { Alert, App as AntApp, Form, Input, Modal, Spin } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { catalogApi } from '../api/catalog'
import { ApiError } from '../api/http'

interface Values {
  name: string
  description?: string
  legalName: string
  taxCode?: string
}

interface Props {
  shopId: string | null
  onClose: () => void
}

/** UC04 "Sửa": name, description and business identity (tên pháp lý, MST) of a shop. */
const EditShopModal = ({ shopId, onClose }: Props) => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const [form] = Form.useForm<Values>()
  const [error, setError] = useState('')
  const detail = useQuery({ queryKey: ['shop', shopId], queryFn: () => catalogApi.shop(shopId!), enabled: !!shopId, staleTime: 0, gcTime: 0 })

  useEffect(() => {
    const d = detail.data
    if (!d) return
    setError('')
    form.setFieldsValue({ name: d.name, description: d.description ?? '', legalName: d.kyc?.legalName ?? '', taxCode: d.kyc?.taxCode ?? '' })
  }, [detail.data, form])

  const save = useMutation({
    mutationFn: (v: Values) => catalogApi.updateShop(shopId!, v),
    onSuccess: (r) => {
      void message.success(r.message)
      void queryClient.invalidateQueries({ queryKey: ['shops'] })
      void queryClient.invalidateQueries({ queryKey: ['shop'] })
      onClose()
    },
    onError: (err) => setError(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Lưu thất bại.'),
  })

  return (
    <Modal title="Sửa cửa hàng" open={!!shopId} onCancel={onClose} okText="Lưu" cancelText="Huỷ" width={640}
      okButtonProps={{ loading: save.isPending, disabled: !detail.data, htmlType: 'submit', form: 'edit-shop' }} forceRender>
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      <Spin spinning={detail.isFetching}>
        <Form<Values> id="edit-shop" form={form} layout="vertical" requiredMark={false} onFinish={(v) => { setError(''); save.mutate(v) }}>
          <Form.Item label="Tên cửa hàng" name="name"
            rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên cửa hàng.' }, { min: 3, max: 50, message: 'Tên cửa hàng 3–50 ký tự.' }]}>
            <Input data-testid="shop-name" />
          </Form.Item>
          <Form.Item label="Mô tả" name="description" rules={[{ max: 3000 }]}>
            <Input.TextArea rows={3} />
          </Form.Item>
          <div style={{ display: 'flex', gap: 12 }}>
            <Form.Item label="Tên pháp lý" name="legalName" style={{ flex: 2 }}
              rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập tên pháp lý.' }, { max: 200 }]}>
              <Input />
            </Form.Item>
            <Form.Item label="Mã số thuế" name="taxCode" style={{ flex: 1 }}
              rules={[{ pattern: /^\d{10}(-\d{3})?$/, message: '10 số hoặc 10 số + "-" + 3 số.' }]}>
              <Input />
            </Form.Item>
          </div>
        </Form>
      </Spin>
    </Modal>
  )
}

export default EditShopModal
