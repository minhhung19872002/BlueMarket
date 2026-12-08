import { Platform } from 'react-native';
import { API_BASE } from './config';
import { session } from './session';
import type { AuthResult } from './types';

// Same envelope as the web: { success, data, message, errors }

export interface FieldError {
  field: string;
  message: string;
}

export class ApiError extends Error {
  constructor(readonly status: number, message: string, readonly fieldErrors: FieldError[] = [], readonly data: unknown = null) {
    super(message);
  }
}

interface Envelope<T> {
  success: boolean;
  data: T;
  message: string;
  errors?: FieldError[];
}

type Options = { method?: 'GET' | 'POST' | 'PUT' | 'DELETE'; body?: unknown; headers?: Record<string, string>; auth?: boolean; form?: FormData };

export const DEVICE = `Ứng dụng ${Platform.OS === 'ios' ? 'iOS' : 'Android'}`;

let onSignedOut: (() => void) | null = null;
export const setSignedOutHandler = (fn: () => void) => { onSignedOut = fn; };

async function send<T>(path: string, o: Options, retried: boolean): Promise<Envelope<T>> {
  const headers: Record<string, string> = { Accept: 'application/json', ...o.headers };
  if (o.body !== undefined) headers['Content-Type'] = 'application/json';
  if (o.auth !== false && session.accessToken) headers.Authorization = `Bearer ${session.accessToken}`;
  let res: Response;
  try {
    res = await fetch(`${API_BASE}${path}`, {
      method: o.method ?? (o.body !== undefined || o.form ? 'POST' : 'GET'),
      headers,
      body: o.form ?? (o.body !== undefined ? JSON.stringify(o.body) : undefined),
    });
  } catch {
    throw new ApiError(0, 'Không kết nối được máy chủ. Vui lòng kiểm tra mạng và thử lại.');
  }
  if (res.status === 401 && o.auth !== false && !retried && (await refreshSession())) return send<T>(path, o, true);
  const body = (await res.json().catch(() => null)) as Envelope<T> | null;
  if (!res.ok || !body?.success) {
    throw new ApiError(res.status, body?.message || (res.status === 429 ? 'Bạn thao tác quá nhanh, vui lòng thử lại sau.' : 'Đã có lỗi, vui lòng thử lại.'),
      body?.errors ?? [], body?.data ?? null);
  }
  return body;
}

export const api = async <T>(path: string, o: Options = {}) => (await send<T>(path, o, false)).data;
export const command = async <T = null>(path: string, o: Options = {}) => {
  const r = await send<T>(path, o, false);
  return { data: r.data, message: r.message };
};

let refreshing: Promise<boolean> | null = null;

/** Rotate the refresh token kept in SecureStore; parallel callers share one request. */
export function refreshSession(): Promise<boolean> {
  refreshing ??= (async () => {
    try {
      const token = await session.getRefresh();
      if (!token) return false;
      const result = await api<AuthResult>('/auth/refresh', { body: { refreshToken: token, device: DEVICE }, auth: false });
      await saveSession(result);
      return true;
    } catch (e) {
      // Only a refused token signs out; no network keeps the session for later
      if (e instanceof ApiError && e.status > 0) {
        session.accessToken = null;
        await session.clearRefresh();
        onSignedOut?.();
      }
      return false;
    } finally {
      refreshing = null;
    }
  })();
  return refreshing;
}

export async function saveSession(result: AuthResult) {
  session.accessToken = result.accessToken;
  await session.setRefresh(result.refreshToken);
}
