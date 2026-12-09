import { useCallback, useEffect, useState } from 'react';
import { Alert } from 'react-native';
import { router } from 'expo-router';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { errorMessage } from '@/components/ui';
import { t } from '@/i18n';
import { discovery } from './api';

/** Current time, ticking every `ms` (countdowns). The offset aligns the phone clock with the server's. */
export function useNow(ms = 1000, offset = 0): number {
  const [now, setNow] = useState(() => Date.now() + offset);
  useEffect(() => {
    setNow(Date.now() + offset);
    const timer = setInterval(() => setNow(Date.now() + offset), ms);
    return () => clearInterval(timer);
  }, [ms, offset]);
  return now;
}

const pad = (n: number) => String(n).padStart(2, '0');

/** "02:15:09" until the given time (hours can exceed 24), "00:00:00" once passed */
export function countdown(iso: string, now: number): string {
  const s = Math.max(0, Math.floor((new Date(iso).getTime() - now) / 1000));
  return `${pad(Math.floor(s / 3600))}:${pad(Math.floor((s % 3600) / 60))}:${pad(s % 60)}`;
}

/** HH:mm of a time, Vietnam time whatever the phone's zone */
export function clock(iso: string): string {
  const d = new Date(new Date(iso).getTime() + 7 * 3600_000);
  return `${pad(d.getUTCHours())}:${pad(d.getUTCMinutes())}`;
}

/** Sends a signed-out user to the sign-in screen; true when they may go on */
export function useRequireSignIn() {
  const { status } = useAuth();
  return useCallback(() => {
    if (status === 'signedIn') return true;
    router.push('/dang-nhap');
    return false;
  }, [status]);
}

/** UC50: wishlist state of the signed-in buyer (ids) and the heart toggle */
export function useWishlist() {
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const ids = useQuery({ queryKey: ['wishlist-ids'], queryFn: discovery.wishlistIds, enabled: signedIn, staleTime: 5 * 60_000 });
  const toggle = useMutation({
    mutationFn: ({ productId, on }: { productId: string; on: boolean }) => discovery.like(productId, on),
    onMutate: ({ productId, on }) => {
      // Flip the heart straight away; the server answer (or an error) settles it
      queryClient.setQueryData<string[]>(['wishlist-ids'], (old = []) => (on ? [...old.filter((x) => x !== productId), productId] : old.filter((x) => x !== productId)));
    },
    onError: (e) => {
      Alert.alert(t('discovery.common.updateFailed'), errorMessage(e));
      void queryClient.invalidateQueries({ queryKey: ['wishlist-ids'] });
    },
    onSettled: () => void queryClient.invalidateQueries({ queryKey: ['wishlist'] }),
  });
  const has = (productId: string) => !!ids.data?.includes(productId);
  return { signedIn, has, toggle, ready: !!ids.data };
}

/** UC35: "Lấy mã" — saves a voucher in the buyer's wallet */
export function useClaimVoucher(invalidateKey: readonly unknown[]) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (voucherId: string) => discovery.claimVoucher(voucherId),
    onSuccess: (r) => {
      Alert.alert(t('discovery.voucher.alertTitle'), r.message || t('discovery.voucher.saved'));
      void queryClient.invalidateQueries({ queryKey: invalidateKey });
    },
    onError: (e) => Alert.alert(t('discovery.voucher.claimFailed'), errorMessage(e)),
  });
}

// ---------- search history (M24): on the server when signed in, on the phone otherwise ----------

const LOCAL_HISTORY = 'search-history';
const MAX_HISTORY = 10;

async function readLocal(): Promise<string[]> {
  try {
    const raw = await AsyncStorage.getItem(LOCAL_HISTORY);
    const list: unknown = raw ? JSON.parse(raw) : [];
    return Array.isArray(list) ? list.filter((x): x is string => typeof x === 'string') : [];
  } catch {
    return [];
  }
}

export function useSearchHistory() {
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const key = ['search-history', signedIn] as const;
  const list = useQuery({ queryKey: key, queryFn: () => (signedIn ? discovery.history() : readLocal()) });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: key });

  const record = async (keyword: string) => {
    const k = keyword.trim();
    if (!k) return;
    if (signedIn) await discovery.recordHistory(k).catch(() => undefined);
    else await AsyncStorage.setItem(LOCAL_HISTORY, JSON.stringify([k, ...(await readLocal()).filter((x) => x !== k)].slice(0, MAX_HISTORY)));
    refresh();
  };
  const remove = async (keyword?: string) => {
    if (signedIn) await discovery.clearHistory(keyword).catch(() => undefined);
    else if (keyword) await AsyncStorage.setItem(LOCAL_HISTORY, JSON.stringify((await readLocal()).filter((x) => x !== keyword)));
    else await AsyncStorage.removeItem(LOCAL_HISTORY);
    refresh();
  };
  return { items: list.data ?? [], record, remove };
}

/** Value after `ms` without changes (typing → suggestions) */
export function useDebounced<T>(value: T, ms = 300): T {
  const [v, setV] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setV(value), ms);
    return () => clearTimeout(timer);
  }, [value, ms]);
  return v;
}
