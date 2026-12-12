import { useState } from 'react'
import { Alert, Button, Card, Form, Input, Tabs, Typography } from 'antd'
import { CheckCircleFilled } from '@ant-design/icons'
import { useQueryClient } from '@tanstack/react-query'
import { sellerApi } from '../api/seller'
import { ApiError } from '../api/http'
import Captcha, { captchaChallengeOf, type CaptchaChallenge } from '../components/Captcha'
import TwoFactorStep, { twoFactorTicketOf } from '../components/TwoFactorStep'
import { useAuthStore } from '../stores/auth'
import BrandMark from '../components/BrandMark'
import OtpLoginForm from '../components/OtpLoginForm'
import ForgotPasswordModal from '../components/ForgotPasswordModal'
import SignUpModal from '../components/SignUpModal'

const BENEFITS = [
  'Quản lý đơn hàng, in phiếu giao hàng loạt',
  'Theo dõi doanh thu, giải ngân và rút tiền minh bạch',
  'Mã giảm giá, Flash Sale, combo để tăng đơn',
  'Chat với người mua theo thời gian thực',
]

interface LoginForm {
  identifier: string
  password: string
}

const LoginPage = () => {
  const setSession = useAuthStore((s) => s.setSession)
  // ATTT 2.1b: the server closed the last session after idling — say so on the way back in
  const endedNotice = useAuthStore((s) => s.endedNotice)
  const queryClient = useQueryClient()
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  // ATTT 1.4: after several failures the API asks for a captcha; a fresh widget for every try (tokens are single-use)
  const [challenge, setChallenge] = useState<CaptchaChallenge | null>(null)
  const [captchaToken, setCaptchaToken] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)
  // UC01: the password was right but the account has two-step sign-in on
  const [ticket, setTicket] = useState<string | null>(null)
  const [forgot, setForgot] = useState(false)
  const [signUp, setSignUp] = useState(false)

  const onFinish = async (values: LoginForm) => {
    setError('')
    setBusy(true)
    try {
      setSession(await sellerApi.login(values.identifier.trim(), values.password, captchaToken))
      queryClient.clear()
    } catch (err) {
      const twoFactor = err instanceof ApiError ? twoFactorTicketOf(err.data) : null
      if (twoFactor) {
        setTicket(twoFactor)
        setChallenge(null)
        return
      }
      setError(err instanceof ApiError ? err.message : 'Đăng nhập thất bại.')
      const next = err instanceof ApiError ? captchaChallengeOf(err.data) : null
      if (next || challenge) {
        setChallenge(next ?? challenge)
        setCaptchaToken(null)
        setAttempt((n) => n + 1)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="login-split">
      <aside className="login-hero" aria-label="Giới thiệu Kênh Người Bán">
        <BrandMark inverse size="lg" />
        <div className="login-hero-copy">
          <p className="login-hero-title">Bán hàng dễ dàng, tăng trưởng bền vững</p>
          <ul className="login-hero-list">
            {BENEFITS.map((b) => <li key={b}><CheckCircleFilled aria-hidden="true" /> {b}</li>)}
          </ul>
        </div>
        <small className="login-hero-foot">Một tài khoản Chợ Tết Công đoàn cho cả mua và bán.</small>
      </aside>
      <main className="login-main">
        <Card className="login-card">
          <div className="login-card-brand"><BrandMark /></div>
          <Typography.Title level={1} className="login-title">Đăng nhập Kênh Người Bán</Typography.Title>
          <Typography.Paragraph type="secondary">Đăng nhập bằng tài khoản Chợ Tết Công đoàn của bạn.</Typography.Paragraph>
          {endedNotice && !error && <Alert type="warning" message={endedNotice} showIcon style={{ marginBottom: 16 }} data-testid="session-ended" />}
          {error && <Alert type="error" message={error} showIcon style={{ marginBottom: 16 }} data-testid="login-error" />}
          {ticket ? (
            <TwoFactorStep
              submit={async (code) => {
                setSession(await sellerApi.loginTwoFactor(ticket, code))
                queryClient.clear()
              }}
              restart={(expired) => {
                setTicket(null)
                setError(expired ? 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.' : '')
              }} />
          ) : (
          <Tabs items={[{ key: 'password', label: 'Mật khẩu', children: (
          <Form<LoginForm> layout="vertical" onFinish={onFinish} requiredMark={false}>
            <Form.Item label="Số điện thoại / Email / Tên đăng nhập" name="identifier" rules={[{ required: true, message: 'Vui lòng nhập tên đăng nhập.' }]}>
              <Input autoComplete="username" aria-label="Tên đăng nhập" />
            </Form.Item>
            <Form.Item label="Mật khẩu" name="password" rules={[{ required: true, message: 'Vui lòng nhập mật khẩu.' }]}>
              <Input.Password autoComplete="current-password" aria-label="Mật khẩu" />
            </Form.Item>
            {challenge && <Captcha key={attempt} challenge={challenge} onToken={setCaptchaToken} />}
            <Button type="primary" htmlType="submit" block loading={busy} data-testid="login-submit">Đăng nhập</Button>
            <Button type="link" block onClick={() => setForgot(true)} data-testid="forgot-password">Quên mật khẩu?</Button>
          </Form>
          ) }, { key: 'otp', label: 'Mã OTP qua SMS', children: (
            <OtpLoginForm onError={setError} onTwoFactor={setTicket} onSignedIn={(r) => { setSession(r); queryClient.clear() }} />
          ) }]} onChange={() => setError('')} />
          )}
          <Typography.Paragraph style={{ marginTop: 16, textAlign: 'center' }}>
            Chưa có tài khoản? <Typography.Link onClick={() => setSignUp(true)} data-testid="seller-sign-up">Đăng ký bán hàng</Typography.Link>
          </Typography.Paragraph>
          <ForgotPasswordModal open={forgot} onClose={() => setForgot(false)} />
          <SignUpModal open={signUp} onClose={() => setSignUp(false)} onSignedIn={(r) => { setSession(r); queryClient.clear() }} />
        </Card>
      </main>
    </div>
  )
}

export default LoginPage
