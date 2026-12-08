import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import * as LocalAuthentication from 'expo-local-authentication';
import { useQueryClient } from '@tanstack/react-query';
import { DEVICE, refreshSession, saveSession, setSignedOutHandler } from './api';
import { auth as authApi } from './endpoints';
import { session } from './session';
import { registerForPush } from './push';
import type { AuthResult } from './types';

type Status = 'checking' | 'locked' | 'signedIn' | 'anonymous';

interface AuthContextValue {
  status: Status;
  signIn: (result: AuthResult) => Promise<void>;
  signOut: () => Promise<void>;
  /** UC39: after the first sign-in, Face ID / vân tay opens the saved session */
  unlock: () => Promise<boolean>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export const biometricAvailable = async () => (await LocalAuthentication.hasHardwareAsync()) && (await LocalAuthentication.isEnrolledAsync());

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<Status>('checking');
  const queryClient = useQueryClient();

  useEffect(() => {
    setSignedOutHandler(() => setStatus('anonymous'));
    void (async () => {
      if (!(await session.getRefresh())) return setStatus('anonymous');
      // A saved session behind biometrics waits for the user; otherwise it is renewed straight away
      if (await session.biometricEnabled()) return setStatus('locked');
      setStatus((await refreshSession()) ? 'signedIn' : 'anonymous');
    })();
  }, []);

  useEffect(() => {
    if (status === 'signedIn') void registerForPush();
  }, [status]);

  const signIn = useCallback(async (result: AuthResult) => {
    await saveSession(result);
    queryClient.clear();
    setStatus('signedIn');
  }, [queryClient]);

  const signOut = useCallback(async () => {
    const token = await session.getRefresh();
    await authApi.logout(token).catch(() => undefined);
    session.accessToken = null;
    await session.clearRefresh();
    await session.setBiometric(false);
    queryClient.clear();
    setStatus('anonymous');
  }, [queryClient]);

  const unlock = useCallback(async () => {
    const r = await LocalAuthentication.authenticateAsync({ promptMessage: 'Đăng nhập Chợ Tết Công đoàn', cancelLabel: 'Dùng mật khẩu' });
    if (!r.success) return false;
    const ok = await refreshSession();
    setStatus(ok ? 'signedIn' : 'anonymous');
    return ok;
  }, []);

  const value = useMemo(() => ({ status, signIn, signOut, unlock }), [status, signIn, signOut, unlock]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const v = useContext(AuthContext);
  if (!v) throw new Error('useAuth outside AuthProvider');
  return v;
}

export { DEVICE };
