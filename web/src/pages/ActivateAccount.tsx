import { useState, type FormEvent } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { authApi } from '../api/auth';
import { ApiError } from '../api/http';
import { useCaptchaGate } from '../lib/useCaptchaGate';
import { membersApi } from '../api/members';
import { useAuth } from '../context/AuthContext';
import { useCountdown } from '../lib/useCountdown';
import LoginLayout from './LoginLayout';

// UC40: kích hoạt tài khoản đoàn viên đã được Công đoàn nhập sẵn — số điện thoại → mã OTP → mật khẩu + đồng ý xử lý DLCN

type Step = 'phone' | 'code' | 'password';

const ActivateAccount = () => {
  const gate = useCaptchaGate();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const { signIn } = useAuth();
  const [step, setStep] = useState<Step>('phone');
  const [phone, setPhone] = useState(params.get('phone') ?? '');
  const [code, setCode] = useState('');
  const [ticket, setTicket] = useState('');
  const [password, setPassword] = useState('');
  const [acceptTerms, setAcceptTerms] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [resendIn, startResend] = useCountdown();

  const run = async (action: () => Promise<void>) => {
    setError('');
    setBusy(true);
    try {
      await action();
    } catch (err) {
      gate.absorb(err);
      setError(err instanceof ApiError ? err.fieldErrors[0]?.message ?? err.message : 'Đã có lỗi xảy ra, vui lòng thử lại.');
    } finally {
      setBusy(false);
    }
  };

  const sendCode = () =>
    run(async () => {
      const issued = await authApi.sendOtp(phone.trim(), 'Activate', gate.token);
      startResend(issued.resendAfterSeconds);
      setStep('code');
    });

  const submitPhone = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    void sendCode();
  };

  const submitCode = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    void run(async () => {
      setTicket((await authApi.verifyOtp(phone.trim(), 'Activate', code.trim())).ticket);
      setStep('password');
    });
  };

  const submitPassword = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    void run(async () => {
      signIn(await membersApi.activate({ phone: phone.trim(), ticket, password, acceptTerms }));
      navigate('/', { replace: true });
    });
  };

  return (
    <LoginLayout headline="Kích hoạt tài khoản đoàn viên Chợ Tết Công đoàn">
      <h2 className="auth-title">Kích hoạt tài khoản</h2>
      <ol className="auth-steps" aria-label="Các bước kích hoạt">
        <li className={step === 'phone' ? 'active' : ''}>Số điện thoại</li>
        <li className={step === 'code' ? 'active' : ''}>Xác thực</li>
        <li className={step === 'password' ? 'active' : ''}>Mật khẩu</li>
      </ol>
      {error && <div className="auth-error" data-testid="auth-error">{error}</div>}

      {step === 'phone' && (
        <form onSubmit={submitPhone} className="auth-form">
          <div className="auth-info">Dành cho đoàn viên đã được công đoàn cơ sở đăng ký sẵn số điện thoại.</div>
          <input
            type="tel"
            className="auth-input"
            placeholder="Số điện thoại"
            value={phone}
            onChange={(e) => setPhone(e.target.value)}
            aria-label="Số điện thoại"
            autoComplete="tel"
          />
          <button type="submit" className="auth-submit" data-testid="activate-send-otp" disabled={busy || !phone.trim()}>Tiếp theo</button>
          {gate.widget}
        </form>
      )}

      {step === 'code' && (
        <form onSubmit={submitCode} className="auth-form">
          <div className="auth-info">Nếu số điện thoại có trong danh sách đoàn viên, mã xác thực đã được gửi tới {phone}.</div>
          <div className="auth-otp-row">
            <input
              inputMode="numeric"
              maxLength={6}
              className="auth-input"
              placeholder="Mã xác thực 6 số"
              value={code}
              onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))}
              aria-label="Mã xác thực"
              autoComplete="one-time-code"
            />
            <button type="button" className="auth-otp-btn" onClick={sendCode} disabled={busy || resendIn > 0}>
              {resendIn > 0 ? `Gửi lại (${resendIn}s)` : 'Gửi lại'}
            </button>
          </div>
          <button type="submit" className="auth-submit" disabled={busy || code.length !== 6}>Xác nhận</button>
          {gate.widget}
        </form>
      )}

      {step === 'password' && (
        <form onSubmit={submitPassword} className="auth-form">
          <input
            type="password"
            className="auth-input"
            placeholder="Mật khẩu (≥ 8 ký tự, có chữ và số)"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            aria-label="Mật khẩu"
            autoComplete="new-password"
          />
          <label className="auth-consent">
            <input type="checkbox" checked={acceptTerms} onChange={(e) => setAcceptTerms(e.target.checked)} aria-label="Đồng ý điều khoản" />
            <span>
              Tôi đồng ý với Điều khoản sử dụng và Chính sách xử lý dữ liệu cá nhân của Chợ Tết Công đoàn (Nghị định 13/2023/NĐ-CP).
            </span>
          </label>
          <button type="submit" className="auth-submit" data-testid="activate-submit" disabled={busy}>Kích hoạt</button>
        </form>
      )}

      <div className="auth-footer">
        Đã kích hoạt? <Link to="/dang-nhap">Đăng nhập</Link>
      </div>
    </LoginLayout>
  );
};

export default ActivateAccount;
