import { useState } from 'react'
import { Alert, Checkbox, Form, Input, Modal } from 'antd'
import { sellerApi } from '../api/seller'
import { ApiError } from '../api/http'
import type { AuthResult } from '../stores/auth'

type Step = 'phone' | 'code' | 'account'

/**
 * UC07: one continuous path for a new seller — phone → SMS code → name + password → signed in, then the shop
 * application form (business details, legal papers) opens as for any signed-in user without a shop.
 */
const SignUpModal = ({ open, onClose, onSignedIn }: { open: boolean; onClose: () => void; onSignedIn: (r: AuthResult) => void }) => {
  const [step, setStep] = useState<Step>('phone')
  const [phone, setPhone] = useState('')
  const [code, setCode] = useState('')
  const [ticket, setTicket] = useState('')
  const [fullName, setFullName] = useState('')
  const [password, setPassword] = useState('')
  const [accept, setAccept] = useState(false)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const close = () => {
    setStep('phone'); setPhone(''); setCode(''); setTicket(''); setFullName(''); setPassword(''); setAccept(false); setError('')
    onClose()
  }
  const run = async (action: () => Promise<void>) => {
    setError('')
    setBusy(true)
    try {
      await action()
    } catch (err) {
      setError(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Không thực hiện được.')
    } finally {
      setBusy(false)
    }
  }
  const next = () => {
    if (step === 'phone') return run(async () => { await sellerApi.sendOtp(phone.trim(), 'Register'); setStep('code') })
    if (step === 'code') return run(async () => { setTicket((await sellerApi.verifyOtp(phone.trim(), 'Register', code)).ticket); setStep('account') })
    return run(async () => {
      const result = await sellerApi.register({ target: phone.trim(), ticket, password, fullName: fullName.trim(), acceptTerms: accept })
      close()
      onSignedIn(result)
    })
  }
  const disabled = step === 'phone' ? !phone.trim() : step === 'code' ? code.length !== 6 : !fullName.trim() || !password || !accept

  return (
    <Modal open={open} title="Đăng ký tài khoản bán hàng" onCancel={close} cancelText="Huỷ" onOk={() => void next()}
      okText={step === 'phone' ? 'Gửi mã' : step === 'code' ? 'Xác nhận' : 'Tạo tài khoản'} okButtonProps={{ loading: busy, disabled }} destroyOnClose>
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      <Form layout="vertical" onFinish={() => void next()}>
        {step === 'phone' && (
          <Form.Item label="Số điện thoại người đại diện" extra="Mã xác thực 6 số sẽ được gửi qua SMS.">
            <Input value={phone} onChange={(e) => setPhone(e.target.value)} inputMode="tel" autoFocus aria-label="Số điện thoại" />
          </Form.Item>
        )}
        {step === 'code' && (
          <Form.Item label={`Mã 6 số đã gửi tới ${phone}`}>
            <Input value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))} inputMode="numeric"
              autoComplete="one-time-code" autoFocus aria-label="Mã xác thực" />
          </Form.Item>
        )}
        {step === 'account' && (
          <>
            <Form.Item label="Họ tên người đại diện">
              <Input value={fullName} onChange={(e) => setFullName(e.target.value)} autoFocus aria-label="Họ tên" />
            </Form.Item>
            <Form.Item label="Mật khẩu">
              <Input.Password value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" aria-label="Mật khẩu" />
            </Form.Item>
            <Checkbox checked={accept} onChange={(e) => setAccept(e.target.checked)}>
              Tôi đồng ý với điều khoản sử dụng và việc xử lý dữ liệu cá nhân
            </Checkbox>
          </>
        )}
      </Form>
    </Modal>
  )
}

export default SignUpModal
