import AsyncStorage from '@react-native-async-storage/async-storage';
import { union } from '@/lib/endpoints';
import { t } from '@/i18n';

// M71 (UC53): who receives a proxy order: one of the officer's own addresses, one of the member's, or (Q45) a receiver typed in
// at checkout and never saved to an address book. The last address choice is kept on the phone for next time (only the address id
// and its label); a typed receiver lives in memory for the session only (a third person's phone number is not written to disk).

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

/** Q45: checkout `receiver` — validated by the server like an address (ward of the province, phone, lengths) */
export interface TypedReceiver {
  receiverName: string;
  phone: string;
  provinceCode: string;
  wardCode: string;
  street: string;
  /** Display only */
  provinceName: string | null;
  wardName: string | null;
}

let typed: TypedReceiver | null = null;
export const typedReceiver = {
  get: () => typed,
  set: (r: TypedReceiver | null) => { typed = r; },
};

/** The body field the server takes (display names left out) */
export const receiverBody = (r: TypedReceiver) =>
  ({ receiverName: r.receiverName, phone: r.phone, provinceCode: r.provinceCode, wardCode: r.wardCode, street: r.street });

export const RECEIVER_MODES: ReceiverMode[] = ['member', 'union', 'other'];
/** Translated at call time so a language switch applies */
export const receiverLabel = (mode: ReceiverMode): string => t(`orders.receiver.${mode}`);

/** The address id to send for this member: their default address, or the officer's chosen one (null = the officer's default). */
export async function receiverAddressFor(memberId: string, r: ProxyReceiver): Promise<string | null> {
  if (r.mode !== 'member') return r.addressId;
  const list = await union.addresses(memberId);
  return (list.find((a) => a.isDefault) ?? list[0])?.id ?? null;
}
