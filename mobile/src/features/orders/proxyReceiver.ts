import AsyncStorage from '@react-native-async-storage/async-storage';
import { union } from '@/lib/endpoints';

// M71 (UC53): who receives a proxy order. The checkout API only takes an address id — one of the officer's own addresses
// or one of the member's — so "nhận tại công đoàn cơ sở" and "người khác" are addresses in the officer's address book.
// The last choice is kept on the phone for next time (no phone number stored, only the address id and its label).

export type ReceiverMode = 'member' | 'union' | 'other';
export interface ProxyReceiver { mode: ReceiverMode; addressId: string | null; label: string | null }

const KEY = 'proxy-receiver';
export const DEFAULT_RECEIVER: ProxyReceiver = { mode: 'member', addressId: null, label: null };

export async function loadReceiver(): Promise<ProxyReceiver> {
  try {
    const raw = await AsyncStorage.getItem(KEY);
    const r = raw ? (JSON.parse(raw) as Partial<ProxyReceiver>) : null;
    return r?.mode ? { mode: r.mode, addressId: r.addressId ?? null, label: r.label ?? null } : DEFAULT_RECEIVER;
  } catch {
    return DEFAULT_RECEIVER;
  }
}

export const saveReceiver = (r: ProxyReceiver) => AsyncStorage.setItem(KEY, JSON.stringify(r));

export const RECEIVER_LABEL: Record<ReceiverMode, string> = {
  member: 'Giao tới địa chỉ của đoàn viên',
  union: 'Nhận tại công đoàn cơ sở',
  other: 'Người khác nhận',
};

/** The address id to send for this member: their default address, or the officer's chosen one (null = the officer's default). */
export async function receiverAddressFor(memberId: string, r: ProxyReceiver): Promise<string | null> {
  if (r.mode !== 'member') return r.addressId;
  const list = await union.addresses(memberId);
  return (list.find((a) => a.isDefault) ?? list[0])?.id ?? null;
}
