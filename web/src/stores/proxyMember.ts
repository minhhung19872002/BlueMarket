import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';

export interface ProxyMember {
  userId: string;
  fullName: string;
  maskedPhone: string | null;
  unionName: string | null;
}

interface ProxyMemberState {
  // UC53: the member a union officer is buying for (null = buying for oneself)
  member: ProxyMember | null;
  setMember: (member: ProxyMember | null) => void;
}

/** Kept for the browser session only; the server checks the officer's scope on every quote and at placing. */
export const useProxyMember = create<ProxyMemberState>()(
  persist(
    (set) => ({
      member: null,
      setMember: (member) => set({ member }),
    }),
    { name: 'ct-proxy-member', storage: createJSONStorage(() => sessionStorage) },
  ),
);
