import { useQuery } from '@tanstack/react-query';
import { Link, useLocation } from 'react-router-dom';
import { accountApi } from '../api/account';
import { useAuth } from '../context/AuthContext';
import { passwordExpiryNotice } from '../lib/passwordExpiry';

/** ATTT 1.3c: a strip under the header while the buyer's password is about to expire, with the way to change it. */
const PasswordExpiryBanner = () => {
  const { isLoggedIn } = useAuth();
  const { pathname } = useLocation();
  const me = useQuery({ queryKey: ['me'], queryFn: accountApi.me, enabled: isLoggedIn });
  const notice = isLoggedIn ? passwordExpiryNotice(me.data?.passwordExpiry) : null;
  if (!notice || pathname === '/tai-khoan/mat-khau') return null;
  return (
    <div className="password-expiry-banner" role="status" data-testid="password-expiry-warning">
      <div className="container password-expiry-inner">
        <span>{notice}</span>
        <Link to="/tai-khoan/mat-khau" className="password-expiry-link">Đổi mật khẩu</Link>
      </div>
    </div>
  );
};

export default PasswordExpiryBanner;
