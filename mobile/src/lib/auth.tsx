import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import * as LocalAuthentication from 'expo-local-authentication';
import { useQueryClient } from '@tanstack/react-query';
import { DEVICE, refreshSession, saveSession, setSignedOutHandler } from './api';
import { auth as authApi } from './endpoints';
import { session } from './session';
import { pushToken, registerForPush } from './push';
import { stopRealtime } from '@/features/comms/realtime';
import type { AuthResult } from './types';
import { t } from '@/i18n';

type Status = 'checking' | 'locked' | 'signedIn' | 'anonymous';

interface AuthContextValue {
  status: Status;
  signIn: (result: AuthResult) => Promise<void>;
  signOut: () => Promise<void>;
  /** UC39: after the first sign-in, Face ID / vân tay opens the saved session */
  unlock: () => Promise<boolean>;
  /** ATTT 2.1: the idle timeout ended the session — biometric users unlock again, others sign in again */
  expire: () => Promise<void>;
  /** Set once a session ended by the idle timeout, so the sign-in screen can say why */
  expired: boolean;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export const biometricAvailable = async () => (await LocalAuthentication.hasHardwareAsync()) && (await LocalAuthentication.isEnrolledAsync());

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<Status>('checking');
  const [expired, setExpired] = useState(false);
  const queryClient = useQueryClient();

  useEffect(() => {
    // Closed by the server after idling: the sign-in screen says so (ATTT 2.1b)
    setSignedOutHandler((idle) => {
      if (idle) setExpired(true);
      setStatus('anonymous');
    });
    void (async () => {
      await session.forgetIfReinstalled().catch(() => false);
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
    setExpired(false);
    setStatus('signedIn');
  }, [queryClient]);

  const signOut = useCallback(async () => {
    const token = await session.getRefresh();
    // The device stops getting this user's pushes before the session is gone (the call needs it)
    const device = pushToken();
    if (device) await authApi.unregisterDevice(device).catch(() => undefined);
    await stopRealtime().catch(() => undefined);
    await authApi.logout(token).catch(() => undefined);
    session.accessToken = null;
    await session.clearRefresh();
    await session.setBiometric(false);
    queryClient.clear();
    setStatus('anonymous');
  }, [queryClient]);

  const unlock = useCallback(async () => {
    const r = await LocalAuthentication.authenticateAsync({ promptMessage: t('common.lock.biometricPrompt'), cancelLabel: t('common.lock.usePassword') });
    if (!r.success) return false;
    // The biometric prompt re-authenticates the user: the server's idle limit does not close this session
    const ok = await refreshSession(true);
    setStatus(ok ? 'signedIn' : 'anonymous');
    return ok;
  }, []);

  const expire = useCallback(async () => {
    session.accessToken = null;
    setExpired(true);
    await stopRealtime().catch(() => undefined);
    // The refresh token stays behind biometrics; without them the session is ended on the server too
    if (await session.biometricEnabled()) return setStatus('locked');
    const token = await session.getRefresh();
    await authApi.logout(token).catch(() => undefined);
    await session.clearRefresh();
    setStatus('anonymous');
  }, []);

  const value = useMemo(() => ({ status, signIn, signOut, unlock, expire, expired }), [status, signIn, signOut, unlock, expire, expired]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const v = useContext(AuthContext);
  if (!v) throw new Error('useAuth outside AuthProvider');
  return v;
}

export { DEVICE };
