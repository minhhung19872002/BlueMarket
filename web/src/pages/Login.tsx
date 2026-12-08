import { useState, type FormEvent } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { authApi } from '../api/auth';
import { ApiError } from '../api/http';
import Captcha, { captchaChallengeOf, type CaptchaChallenge } from '../components/Captcha';
import { useAuth } from '../context/AuthContext';
import { useCountdown } from '../lib/useCountdown';
import GoogleSignIn from '../components/GoogleSignIn';
import LoginLayout from './LoginLayout';

type Mode = 'password' | 'otp';

const Login = () => {
  const navigate = useNavigate();
  const location = useLocation();
  const { signIn } = useAuth();
  const [mode, setMode] = useState<Mode>('password');
  const [identifier, setIdentifier] = useState('');
  const [password, setPassword] = useState('');
  const [phone, setPhone] = useState('');
  const [code, setCode] = useState('');
  const [error, setError] = useState('');
  const [info, setInfo] = useState('');
  const [busy, setBusy] = useState(false);
  // ATTT 1.4: after several failures the API asks for a captcha; a fresh widget for every try (tokens are single-use)
  const [challenge, setChallenge] = useState<CaptchaChallenge | null>(null);
  const [captchaToken, setCaptchaToken] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);
  // UC01: first step passed, the account has two-step sign-in on
  const [ticket, setTicket] = useState<string | null>(null);
  const [appCode, setAppCode] = useState('');
  const [resendIn, startResend] = useCountdown();

  const redirectTo = (location.state as { from?: string } | null)?.from ?? '/';

  const run = async (action: () => Promise<void>) => {
    setError('');
    setInfo('');
    setBusy(true);
    try {
      await action();
    } catch (err) {
      const data = err instanceof ApiError ? (err.data as { twoFactorRequired?: boolean; twoFactorTicket?: string } | null) : null;
      if (data?.twoFactorRequired && data.twoFactorTicket) {
        setTicket(data.twoFactorTicket);
        setAppCode('');
        return;
      }
      // An expired ticket, or too many wrong codes: back to the first step
      if (err instanceof ApiError && /đăng nhập lại/.test(err.message)) setTicket(null);
      setError(err instanceof ApiError ? err.message : 'Đã có lỗi xảy ra, vui lòng thử lại.');
      const next = err instanceof ApiError ? captchaChallengeOf(err.data) : null;
      if (next || challenge) {
        setChallenge(next ?? challenge);
        setCaptchaToken(null);
        setAttempt((n) => n + 1);
      }
    } finally {
      setBusy(false);
    }
  };

  const submitPassword = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!identifier.trim() || !password) {
      setError('Vui lòng nhập tên đăng nhập và mật khẩu');
      return;
    }
    void run(async () => {
      signIn(await authApi.login(identifier.trim(), password, captchaToken));
      navigate(redirectTo, { replace: true });
    });
  };

  const submitTwoFactor = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!ticket) return;
    void run(async () => {
      signIn(await authApi.loginTwoFactor(ticket, appCode.trim()));
      navigate(redirectTo, { replace: true });
    });
  };

  const sendCode = () =>
    run(async () => {
      const issued = await authApi.sendOtp(phone.trim(), 'Login', captchaToken);
      startResend(issued.resendAfterSeconds);
      setInfo('Nếu số điện thoại đã đăng ký, mã xác thực đã được gửi qua SMS.');
    });

  const submitOtp = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    void run(async () => {
      signIn(await authApi.loginWithOtp(phone.trim(), code.trim()));
      navigate(redirectTo, { replace: true });
    });
  };

  return (
    <LoginLayout headline="Mua sắm thông minh hơn cùng Chợ Tết Công đoàn">
      <h2 className="auth-title">Đăng nhập</h2>
      <div className="auth-tabs" role="tablist">
        <button
          type="button"
          role="tab"
          aria-selected={mode === 'password'}
          className={`auth-tab ${mode === 'password' ? 'active' : ''}`}
          onClick={() => setMode('password')}
        >
          Mật khẩu
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={mode === 'otp'}
          className={`auth-tab ${mode === 'otp' ? 'active' : ''}`}
          onClick={() => setMode('otp')}
          data-testid="login-otp-tab"
        >
          Mã SMS
        </button>
      </div>

      {error && <div className="auth-error" data-testid="auth-error">{error}</div>}
      {info && <div className="auth-info">{info}</div>}

      {ticket ? (
        <form onSubmit={submitTwoFactor} className="auth-form">
          <p>Mở ứng dụng xác thực trên điện thoại và nhập mã 6 số đang hiển thị.</p>
          <input
            type="text"
            inputMode="numeric"
            maxLength={6}
            className="auth-input"
            placeholder="Mã xác thực 6 số"
            value={appCode}
            onChange={(e) => setAppCode(e.target.value.replace(/\D/g, ''))}
            aria-label="Mã xác thực"
            autoComplete="one-time-code"
            data-testid="two-factor-code"
          />
          <button type="submit" className="auth-submit" disabled={busy || appCode.length !== 6}>Xác nhận</button>
          <button type="button" className="auth-link-btn" onClick={() => { setTicket(null); setError(''); }}>Đăng nhập lại</button>
        </form>
      ) : mode === 'password' ? (
        <form onSubmit={submitPassword} className="auth-form">
          <input
            type="text"
            className="auth-input"
            placeholder="Số điện thoại / Email / Mã đoàn viên"
            value={identifier}
            onChange={(e) => setIdentifier(e.target.value)}
            aria-label="Tên đăng nhập"
            autoComplete="username"
          />
          <input
            type="password"
            className="auth-input"
            placeholder="Mật khẩu"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            aria-label="Mật khẩu"
            autoComplete="current-password"
          />
          {challenge && <Captcha key={attempt} challenge={challenge} onToken={setCaptchaToken} />}
          <button type="submit" className="auth-submit" data-testid="login-submit" disabled={busy}>
            {busy ? 'Đang đăng nhập…' : 'Đăng nhập'}
          </button>
        </form>
      ) : (
        <form onSubmit={submitOtp} className="auth-form">
          <input
            type="tel"
            className="auth-input"
            placeholder="Số điện thoại"
            value={phone}
            onChange={(e) => setPhone(e.target.value)}
            aria-label="Số điện thoại"
            autoComplete="tel"
          />
          <div className="auth-otp-row">
            <input
              type="text"
              inputMode="numeric"
              maxLength={6}
              className="auth-input"
              placeholder="Mã xác thực 6 số"
              value={code}
              onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))}
              aria-label="Mã xác thực"
              autoComplete="one-time-code"
            />
            <button type="button" className="auth-otp-btn" onClick={sendCode} disabled={busy || resendIn > 0 || !phone.trim()}>
              {resendIn > 0 ? `Gửi lại (${resendIn}s)` : 'Gửi mã'}
            </button>
          </div>
          {challenge && <Captcha key={attempt} challenge={challenge} onToken={setCaptchaToken} />}
          <button type="submit" className="auth-submit" disabled={busy || code.length !== 6}>
            Đăng nhập
          </button>
        </form>
      )}

      <div className="auth-links">
        <Link to="/quen-mat-khau">Quên mật khẩu</Link>
        <Link to="/kich-hoat" data-testid="login-activate">Kích hoạt tài khoản đoàn viên</Link>
      </div>
      <GoogleSignIn text="signin_with" onSignedIn={(r) => { signIn(r); navigate(redirectTo, { replace: true }); }} />
      <div className="auth-footer">
        Bạn mới biết đến Chợ Tết Công đoàn? <Link to="/dang-ky">Đăng ký</Link>
      </div>
    </LoginLayout>
  );
};

export default Login;
