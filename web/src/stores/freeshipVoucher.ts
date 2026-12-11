import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';

interface FreeshipVoucherState {
  // The free-shipping code the buyer picked (null = none)
  code: string | null;
  setCode: (code: string | null) => void;
}

/**
 * "Mã miễn phí vận chuyển" of the checkout, kept for the browser session so "Mua ngay" from the voucher wallet (UC43) can carry a
 * freeship code there. A convenience: the server re-checks the code on every quote and at placing.
 */
export const useFreeshipVoucher = create<FreeshipVoucherState>()(
  persist(
    (set) => ({
      code: null,
      setCode: (code) => set({ code }),
    }),
    { name: 'sh-freeship-voucher', storage: createJSONStorage(() => sessionStorage) },
  ),
);
