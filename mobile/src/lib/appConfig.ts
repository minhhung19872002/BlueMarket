import Constants from 'expo-constants';
import { useQuery } from '@tanstack/react-query';
import { api } from './api';
import { t } from '@/i18n';

// SPEC_MOBILE 3: GET /api/app/config, read at start-up (kept in the offline cache so a weak network still opens the app)

export interface PasswordRules {
  minLength: number;
  requireUpper: boolean;
  requireLower: boolean;
  requireDigit: boolean;
  requireSpecial: boolean;
}

export interface AppConfig {
  minVersion: string;
  latestVersion: string;
  appStoreUrl: string | null;
  googlePlayUrl: string | null;
  idleTimeoutMinutes: number;
  passwordRules: PasswordRules;
  captcha: { provider: string; siteKey: string | null };
  hotline: string;
  supportEmail: string;
  zaloOaId: string | null;
  features: string[];
  homeBlocks: string[];
}

export type Feature = 'image-search' | 'qr-scan' | 'chat' | 'flash-sale' | 'proxy-order';
export type HomeBlock = 'banners' | 'gift' | 'categories' | 'flash-sale' | 'vouchers' | 'featured' | 'posts' | 'recommendations';

export const APP_VERSION = Constants.expoConfig?.version ?? '0.0.0';

/** -1 / 0 / 1 like a comparer, on "1.2.3" versions (missing parts = 0, junk = 0). */
export function compareVersions(a: string, b: string): number {
  const pa = a.split('.').map((x) => Number.parseInt(x, 10) || 0);
  const pb = b.split('.').map((x) => Number.parseInt(x, 10) || 0);
  for (let i = 0; i < Math.max(pa.length, pb.length); i++) {
    const d = (pa[i] ?? 0) - (pb[i] ?? 0);
    if (d !== 0) return d < 0 ? -1 : 1;
  }
  return 0;
}

export const fetchAppConfig = () => api<AppConfig>('/app/config', { auth: false });

export const useAppConfig = () => useQuery({ queryKey: ['app-config'], queryFn: fetchAppConfig, staleTime: 10 * 60_000 });

/** Feature on unless the server config says otherwise (no config yet = everything on). */
export function useFeature(feature: Feature): boolean {
  const { data } = useAppConfig();
  return data ? data.features.includes(feature) : true;
}

/** Each rule with whether the typed password meets it (the sign-up form ticks them green). */
export function passwordChecks(rules: PasswordRules | undefined, password: string): { label: string; ok: boolean }[] {
  const r = rules ?? { minLength: 8, requireUpper: true, requireLower: true, requireDigit: true, requireSpecial: false };
  const list = [{ label: t('common.passwordRules.minLength', { count: r.minLength }), ok: password.length >= r.minLength }];
  if (r.requireUpper) list.push({ label: t('common.passwordRules.upper'), ok: /\p{Lu}/u.test(password) });
  if (r.requireLower) list.push({ label: t('common.passwordRules.lower'), ok: /\p{Ll}/u.test(password) });
  if (r.requireDigit) list.push({ label: t('common.passwordRules.digit'), ok: /\d/.test(password) });
  if (r.requireSpecial) list.push({ label: t('common.passwordRules.special'), ok: /[^\p{L}\p{N}]/u.test(password) });
  return list;
}
