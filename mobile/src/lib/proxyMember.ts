import { useSyncExternalStore } from 'react';

// UC53: the member a union officer is buying for (null = buying for oneself). Kept in memory for the app session;
// the server checks the officer's scope on every quote and when placing.
export interface ProxyMember {
  userId: string;
  fullName: string;
  maskedPhone: string | null;
  unionName: string | null;
}

let current: ProxyMember | null = null;
const listeners = new Set<() => void>();

export const proxyMember = {
  get: () => current,
  set: (member: ProxyMember | null) => {
    current = member;
    listeners.forEach((l) => l());
  },
  subscribe: (l: () => void) => {
    listeners.add(l);
    return () => { listeners.delete(l); };
  },
};

export const useProxyMember = () => useSyncExternalStore(proxyMember.subscribe, proxyMember.get, proxyMember.get);
