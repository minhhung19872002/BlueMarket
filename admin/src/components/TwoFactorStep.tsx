import { useState } from 'react'
import { Alert, Button, Form, Input, Typography } from 'antd'
import { ApiError } from '../api/http'

/** The ticket the sign-in API returns (as the error's data) when the account has two-step sign-in on (UC01). */
export const twoFactorTicketOf = (data: unknown): string | null => {
  const d = data as { twoFactorRequired?: boolean; twoFactorTicket?: string } | null
  return d?.twoFactorRequired && d.twoFactorTicket ? d.twoFactorTicket : null
}

interface Props {
  /** Sends the code; resolves once signed in. */
  submit: (code: string) => Promise<void>
  /** Back to the password form: the ticket expired (true) or the user gives up (false). */
  restart: (expired: boolean) => void
}

/** Second step of the sign-in: the 6-digit code of the authenticator app. */
const TwoFactorStep = ({ submit, restart }: Props) => {
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [form] = Form.useForm<{ code: string }>()

  const onFinish = async ({ code }: { code: string }) => {
    setError('')
    setBusy(true)
    try {
      await submit(code.trim())
    } catch (err) {
      if (err instanceof ApiError && err.message && /hết hạn|đăng nhập lại/i.test(err.message)) {
        restart(true)
        return
      }
      setError(err instanceof ApiError ? err.message : 'Xác thực thất bại.')
      form.resetFields()
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <Typography.Paragraph>Mở ứng dụng xác thực trên điện thoại và nhập mã 6 số đang hiển thị.</Typography.Paragraph>
      {error && <Alert type="error" message={error} showIcon style={{ marginBottom: 16 }} data-testid="two-factor-error" />}
      <Form form={form} layout="vertical" onFinish={onFinish} requiredMark={false}>
        <Form.Item label="Mã xác thực" name="code" rules={[{ required: true, pattern: /^\d{6}$/, message: 'Mã gồm 6 chữ số.' }]}>
          <Input autoFocus inputMode="numeric" maxLength={6} autoComplete="one-time-code" aria-label="Mã xác thực" data-testid="two-factor-code" />
        </Form.Item>
        <Button type="primary" htmlType="submit" block loading={busy} data-testid="two-factor-submit">Xác nhận</Button>
        <Button type="link" block onClick={() => restart(false)}>Đăng nhập bằng tài khoản khác</Button>
      </Form>
    </>
  )
}

export default TwoFactorStep
