import { useEffect, useState } from 'react'
import { Button, Form, Input, Space } from 'antd'
import { sellerApi } from '../api/seller'
import { ApiError } from '../api/http'
import type { AuthResult } from '../stores/auth'
import { twoFactorTicketOf } from './TwoFactorStep'

/** UC06: sign in with a 6-digit SMS code instead of the password. */
const OtpLoginForm = ({ onSignedIn, onError, onTwoFactor }: {
  onSignedIn: (r: AuthResult) => void; onError: (text: string) => void; onTwoFactor: (ticket: string) => void
}) => {
  const [phone, setPhone] = useState('')
  const [code, setCode] = useState('')
  const [sent, setSent] = useState(false)
  const [wait, setWait] = useState(0)
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    if (wait <= 0) return
    const t = setTimeout(() => setWait((w) => w - 1), 1000)
    return () => clearTimeout(t)
  }, [wait])

  const fail = (err: unknown) => onError(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Không thực hiện được.')
  const send = async () => {
    onError('')
    setBusy(true)
    try {
      const issued = await sellerApi.sendOtp(phone.trim(), 'Login')
      setSent(true)
      setWait(issued.resendAfterSeconds)
    } catch (err) {
      fail(err)
    } finally {
      setBusy(false)
    }
  }
  const submit = async () => {
    onError('')
    setBusy(true)
    try {
      onSignedIn(await sellerApi.loginOtp(phone.trim(), code.trim()))
    } catch (err) {
      // UC01: two-step sign-in is on for this account — the authenticator code comes next
      const twoFactor = err instanceof ApiError ? twoFactorTicketOf(err.data) : null
      if (twoFactor) onTwoFactor(twoFactor)
      else fail(err)
    } finally {
      setBusy(false)
    }
  }

  return (
    <Form layout="vertical" requiredMark={false} onFinish={() => void (sent ? submit() : send())}>
      <Form.Item label="Số điện thoại">
        <Input value={phone} onChange={(e) => setPhone(e.target.value)} inputMode="tel" autoComplete="tel" aria-label="Số điện thoại" />
      </Form.Item>
      {sent && (
        <Form.Item label="Mã xác thực (6 số)">
          <Space.Compact style={{ width: '100%' }}>
            <Input value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))} inputMode="numeric"
              autoComplete="one-time-code" aria-label="Mã xác thực" />
            <Button disabled={wait > 0 || busy} onClick={() => void send()}>{wait > 0 ? `Gửi lại (${wait}s)` : 'Gửi lại'}</Button>
          </Space.Compact>
        </Form.Item>
      )}
      <Button type="primary" htmlType="submit" block loading={busy} disabled={sent ? code.length !== 6 : !phone.trim()} data-testid="otp-login-submit">
        {sent ? 'Đăng nhập' : 'Gửi mã'}
      </Button>
    </Form>
  )
}

export default OtpLoginForm
