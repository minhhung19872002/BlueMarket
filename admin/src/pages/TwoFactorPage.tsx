import { useState } from 'react'
import { Alert, App as AntApp, Button, Card, Form, Input, QRCode, Space, Steps, Tag, Typography } from 'antd'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { adminApi } from '../api/admin'
import { ApiError } from '../api/http'
import { formatDateTime } from '../lib/datetime'

const errorText = (err: unknown, fallback: string) =>
  err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : fallback

const CODE_RULES = [{ required: true, pattern: /^\d{6}$/, message: 'Mã gồm 6 chữ số.' }]

/** UC01: two-step sign-in with an authenticator app (Google Authenticator, Microsoft Authenticator…). */
const TwoFactorPage = () => {
  const { message } = AntApp.useApp()
  const queryClient = useQueryClient()
  const status = useQuery({ queryKey: ['two-factor'], queryFn: adminApi.twoFactorStatus })
  const [setup, setSetup] = useState<{ secret: string; otpAuthUri: string } | null>(null)
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['two-factor'] })

  const begin = useMutation({
    mutationFn: (v: { password: string }) => adminApi.twoFactorSetup(v.password),
    onSuccess: setSetup,
    onError: (err) => void message.error(errorText(err, 'Không bắt đầu được.')),
  })
  const enable = useMutation({
    mutationFn: (v: { code: string }) => adminApi.twoFactorEnable(v.code),
    onSuccess: (r) => {
      void message.success(r.message)
      setSetup(null)
      refresh()
    },
    onError: (err) => void message.error(errorText(err, 'Bật thất bại.')),
  })
  const disable = useMutation({
    mutationFn: (v: { password: string; code: string }) => adminApi.twoFactorDisable(v.password, v.code),
    onSuccess: (r) => {
      void message.success(r.message)
      refresh()
    },
    onError: (err) => void message.error(errorText(err, 'Tắt thất bại.')),
  })

  if (status.isPending) return <Card loading />
  const enabled = status.data?.enabled

  return (
    <Card style={{ maxWidth: 640 }}>
      <Typography.Title level={4}>
        Xác thực 2 lớp {enabled ? <Tag color="green">Đang bật</Tag> : <Tag>Chưa bật</Tag>}
      </Typography.Title>
      <Typography.Paragraph type="secondary">
        Khi bật, mỗi lần đăng nhập cần thêm mã 6 số trong ứng dụng xác thực trên điện thoại (Google Authenticator,
        Microsoft Authenticator…). Mất điện thoại: liên hệ quản trị viên để tắt.
      </Typography.Paragraph>

      {enabled ? (
        <>
          <Alert type="success" showIcon style={{ marginBottom: 16 }}
            message={`Bật từ ${status.data?.enabledAt ? formatDateTime(status.data.enabledAt) : ''}`} />
          <Form layout="vertical" onFinish={(v) => disable.mutate(v)} requiredMark={false}>
            <Form.Item label="Mật khẩu" name="password" rules={[{ required: true, message: 'Vui lòng nhập mật khẩu.' }]}>
              <Input.Password autoComplete="current-password" />
            </Form.Item>
            <Form.Item label="Mã trong ứng dụng" name="code" rules={CODE_RULES}>
              <Input inputMode="numeric" maxLength={6} autoComplete="one-time-code" />
            </Form.Item>
            <Button danger htmlType="submit" loading={disable.isPending}>Tắt xác thực 2 lớp</Button>
          </Form>
        </>
      ) : !setup ? (
        <Form layout="vertical" onFinish={(v) => begin.mutate(v)} requiredMark={false}>
          <Form.Item label="Nhập mật khẩu để bắt đầu" name="password" rules={[{ required: true, message: 'Vui lòng nhập mật khẩu.' }]}>
            <Input.Password autoComplete="current-password" />
          </Form.Item>
          <Button type="primary" htmlType="submit" loading={begin.isPending} data-testid="two-factor-begin">Bắt đầu thiết lập</Button>
        </Form>
      ) : (
        <Space direction="vertical" size="large" style={{ width: '100%' }}>
          <Steps direction="vertical" size="small" current={1} items={[
            { title: 'Cài ứng dụng xác thực trên điện thoại' },
            { title: 'Quét mã QR (hoặc nhập khoá bên dưới)' },
            { title: 'Nhập mã 6 số ứng dụng hiển thị' },
          ]} />
          <Space align="start" size="large" wrap>
            <QRCode value={setup.otpAuthUri} size={180} />
            <div>
              <Typography.Text type="secondary">Khoá thiết lập</Typography.Text>
              <Typography.Paragraph copyable code style={{ wordBreak: 'break-all' }} data-testid="two-factor-secret">
                {setup.secret}
              </Typography.Paragraph>
            </div>
          </Space>
          <Form layout="inline" onFinish={(v) => enable.mutate(v)}>
            <Form.Item name="code" rules={CODE_RULES}>
              <Input placeholder="Mã 6 số" inputMode="numeric" maxLength={6} autoComplete="one-time-code" data-testid="two-factor-code" />
            </Form.Item>
            <Button type="primary" htmlType="submit" loading={enable.isPending}>Bật</Button>
            <Button onClick={() => setSetup(null)} data-confirm="local">Huỷ</Button>
          </Form>
        </Space>
      )}
    </Card>
  )
}

export default TwoFactorPage
