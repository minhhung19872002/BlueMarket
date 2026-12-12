import { useState, type FormEvent, type ReactNode } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { accountApi } from '../api/account';
import { ApiError, refreshSession } from '../api/http';
import { useAuth } from '../context/AuthContext';
import { passwordGateReason } from '../lib/passwordGate';
import { usePageTitle } from '../lib/pageTitle';
import LoginLayout from '../pages/LoginLayout';

/**
 * ATTT 1.3a, 1.3đ-e: while the account must change its password (expired, or issued by the system) the server answers
 * 403 to everything but the change; the buyer's site shows only the change screen instead of pages that would fail.
 * Mounted around the whole site, so the header, the chat and the pages call nothing until the password is changed.
 */
const PasswordChangeGate = ({ children }: { children: ReactNode }) => {
  const { user } = useAuth();
  if (!user?.mustChangePassword) return <>{children}</>;
  return <ForcedPasswordChange />;
};

const ForcedPasswordChange = () => {
  usePageTitle('Đổi mật khẩu');
  const { logout } = useAuth();
  const queryClient = useQueryClient();
  const me = useQuery({ queryKey: ['me'], queryFn: accountApi.me });
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [confirm, setConfirm] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  const reason = me.data ? passwordGateReason(me.data) : null;

  const onSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError('');
    if (next !== confirm) {
      setError('Mật khẩu xác nhận không khớp.');
      return;
    }
    setBusy(true);
    try {
      await accountApi.changePassword(current, next);
      // The access token still says "must change": this session takes a fresh one and goes on, no new sign-in
      await refreshSession();
      queryClient.clear();
    } catch (err) {
      setError(err instanceof ApiError
        ? err.field('currentPassword') ?? err.field('newPassword') ?? err.message
        : 'Đổi mật khẩu thất bại.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <LoginLayout headline="Bảo vệ tài khoản của bạn">
      <div data-testid="forced-password">
        <h2 className="auth-title">Đổi mật khẩu</h2>
        <div className="auth-info" role="status">
          {reason === 'expired'
            ? 'Mật khẩu của bạn đã hết hạn. Vui lòng đặt mật khẩu mới để tiếp tục mua sắm.'
            : 'Bạn đang dùng mật khẩu do hệ thống cấp. Vui lòng đặt mật khẩu mới để tiếp tục mua sắm.'}
        </div>
        {error && <div className="auth-error" data-testid="auth-error">{error}</div>}
        <form className="auth-form" onSubmit={onSubmit}>
          <input type="password" className="auth-input" placeholder="Mật khẩu hiện tại" aria-label="Mật khẩu hiện tại"
            autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} required />
          <input type="password" className="auth-input" placeholder="Mật khẩu mới" aria-label="Mật khẩu mới"
            autoComplete="new-password" value={next} onChange={(e) => setNext(e.target.value)} required />
          <input type="password" className="auth-input" placeholder="Xác nhận mật khẩu mới" aria-label="Xác nhận mật khẩu mới"
            autoComplete="new-password" value={confirm} onChange={(e) => setConfirm(e.target.value)} required />
          <button type="submit" className="auth-submit" disabled={busy} data-testid="forced-password-submit">Đổi mật khẩu</button>
        </form>
        <div className="auth-footer">
          <button type="button" className="auth-link-btn" onClick={() => void logout()}>Đăng xuất</button>
        </div>
      </div>
    </LoginLayout>
  );
};

export default PasswordChangeGate;
