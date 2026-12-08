import { useState } from 'react'
import { Alert, Form, Input, Modal } from 'antd'
import { sellerApi } from '../api/seller'
import { ApiError } from '../api/http'

type Step = 'target' | 'code' | 'password' | 'done'

/** UC06 / UC07: forgot password — e-mail or phone → 6-digit code → new password (every session is ended). */
const ForgotPasswordModal = ({ open, onClose }: { open: boolean; onClose: () => void }) => {
  const [step, setStep] = useState<Step>('target')
  const [target, setTarget] = useState('')
  const [code, setCode] = useState('')
  const [ticket, setTicket] = useState('')
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const close = () => {
    setStep('target'); setTarget(''); setCode(''); setTicket(''); setPassword(''); setConfirm(''); setError('')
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
    if (step === 'target') return run(async () => { await sellerApi.forgotPassword(target.trim()); setStep('code') })
    if (step === 'code') return run(async () => { setTicket((await sellerApi.verifyOtp(target.trim(), 'ResetPassword', code.trim())).ticket); setStep('password') })
    if (step === 'password') {
      if (password !== confirm) { setError('Mật khẩu nhập lại không khớp.'); return }
      return run(async () => { await sellerApi.resetPassword(target.trim(), ticket, password); setStep('done') })
    }
    close()
  }
  const disabled = step === 'target' ? !target.trim() : step === 'code' ? code.length !== 6 : step === 'password' ? !password || !confirm : false

  return (
    <Modal open={open} title="Quên mật khẩu" onCancel={close} cancelText="Huỷ" onOk={() => void next()}
      okText={step === 'target' ? 'Gửi mã' : step === 'code' ? 'Xác nhận' : step === 'password' ? 'Đặt mật khẩu' : 'Đăng nhập lại'}
      okButtonProps={{ loading: busy, disabled }} destroyOnClose>
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      <Form layout="vertical" onFinish={() => void next()}>
        {step === 'target' && (
          <Form.Item label="Email hoặc số điện thoại của tài khoản">
            <Input value={target} onChange={(e) => setTarget(e.target.value)} autoFocus aria-label="Email hoặc số điện thoại" />
          </Form.Item>
        )}
        {step === 'code' && (
          <Form.Item label={`Mã 6 số đã gửi tới ${target}`} extra="Nếu tài khoản tồn tại, mã xác thực đã được gửi.">
            <Input value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 6))} inputMode="numeric"
              autoComplete="one-time-code" autoFocus aria-label="Mã xác thực" />
          </Form.Item>
        )}
        {step === 'password' && (
          <>
            <Form.Item label="Mật khẩu mới">
              <Input.Password value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" aria-label="Mật khẩu mới" />
            </Form.Item>
            <Form.Item label="Nhập lại mật khẩu mới">
              <Input.Password value={confirm} onChange={(e) => setConfirm(e.target.value)} autoComplete="new-password" aria-label="Nhập lại mật khẩu" />
            </Form.Item>
          </>
        )}
        {step === 'done' && <Alert type="success" showIcon message="Đã đặt lại mật khẩu. Vui lòng đăng nhập bằng mật khẩu mới." />}
      </Form>
    </Modal>
  )
}

export default ForgotPasswordModal
