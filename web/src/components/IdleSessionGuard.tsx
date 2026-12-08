import { useQuery } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { accountApi } from '../api/account';
import { useAuth } from '../context/AuthContext';
import { useIdleTimeout } from '../lib/useIdleTimeout';
import { toast } from '../lib/toast';
import { ConfirmDialog } from './ConfirmDialog';

/**
 * ATTT cấp độ 2, mục 2.1: a signed-in buyer who stops using the site for SECURITY.IDLE_TIMEOUT_MINUTES is signed
 * out, after a one-minute warning. Mounted once inside the router.
 */
const IdleSessionGuard = () => {
  const navigate = useNavigate();
  const { isLoggedIn, logout } = useAuth();
  const me = useQuery({ queryKey: ['me'], queryFn: accountApi.me, enabled: isLoggedIn });
  const idle = useIdleTimeout(isLoggedIn ? me.data?.idleTimeoutMinutes : undefined, () => {
    void logout().then(() => {
      toast.error('Phiên đăng nhập đã kết thúc do không thao tác. Vui lòng đăng nhập lại.');
      navigate('/dang-nhap');
    });
  });

  if (!isLoggedIn || !idle.warning) return null;
  return (
    <ConfirmDialog
      message={<>Bạn đã không thao tác một thời gian. Phiên đăng nhập sẽ tự đóng sau <b>{idle.secondsLeft}</b> giây. Tiếp tục mua sắm?</>}
      confirmLabel="Tiếp tục"
      onConfirm={idle.stay}
      onCancel={() => void logout().then(() => navigate('/'))}
    />
  );
};

export default IdleSessionGuard;
