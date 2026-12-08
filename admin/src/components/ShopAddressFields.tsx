import { Form, Input, Select } from 'antd'
import { useQuery } from '@tanstack/react-query'
import { apiRequest } from '../api/http'

type Division = { code: string; name: string }

const divisions = (parent?: string) =>
  apiRequest<Division[]>(`/admin-divisions${parent ? `?parent=${encodeURIComponent(parent)}` : ''}`)

/** Contact + province / ward (2 levels since 2025) + street of a shop's warehouse or branch, under the form field `name`. */
const ShopAddressFields = ({ name, contactLabel = 'Người liên hệ' }: { name: string; contactLabel?: string }) => {
  const form = Form.useFormInstance()
  const province = Form.useWatch([name, 'provinceCode'], form) as string | undefined
  const provinces = useQuery({ queryKey: ['divisions'], queryFn: () => divisions(), staleTime: Infinity })
  const wards = useQuery({ queryKey: ['divisions', province], queryFn: () => divisions(province), enabled: !!province, staleTime: Infinity })
  const options = (rows?: Division[]) => (rows ?? []).map((d) => ({ value: d.code, label: d.name }))
  return (
    <>
      <Form.Item name={[name, 'contactName']} label={contactLabel} rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập' }]}>
        <Input />
      </Form.Item>
      <Form.Item name={[name, 'phone']} label="Số điện thoại" rules={[{ required: true, message: 'Vui lòng nhập số điện thoại' }]}>
        <Input inputMode="tel" />
      </Form.Item>
      <Form.Item name={[name, 'provinceCode']} label="Tỉnh / thành phố" rules={[{ required: true, message: 'Chọn tỉnh / thành phố' }]}>
        <Select showSearch optionFilterProp="label" loading={provinces.isLoading} options={options(provinces.data)}
          onChange={() => form.setFieldValue([name, 'wardCode'], undefined)} />
      </Form.Item>
      <Form.Item name={[name, 'wardCode']} label="Phường / xã" rules={[{ required: true, message: 'Chọn phường / xã' }]}>
        <Select showSearch optionFilterProp="label" disabled={!province} loading={wards.isLoading} options={options(wards.data)} />
      </Form.Item>
      <Form.Item name={[name, 'street']} label="Địa chỉ chi tiết" rules={[{ required: true, whitespace: true, message: 'Vui lòng nhập địa chỉ' }]}>
        <Input placeholder="Số nhà, đường" />
      </Form.Item>
    </>
  )
}

export default ShopAddressFields
