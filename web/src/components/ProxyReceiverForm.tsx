import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { accountApi } from '../api/account';
import SearchSelect from './ui/SearchSelect';

/** UC53 / Q45: checkout `receiver` of a proxy order, typed in and never saved to an address book (the server checks it like an address). */
export interface TypedReceiver {
  receiverName: string;
  phone: string;
  provinceCode: string;
  wardCode: string;
  street: string;
}

/** "+84 912 345 678" / "0912.345.678" → "0912345678" */
export const normalisePhone = (raw: string) => {
  const digits = raw.replace(/\D/g, '');
  return digits.startsWith('84') && digits.length === 11 ? `0${digits.slice(2)}` : digits;
};

/** The first thing to fix before the receiver can be used, or null (same rules as the app's ReceiverForm) */
export const receiverProblem = (r: TypedReceiver): string | null => {
  if (!r.receiverName.trim()) return 'Nhập họ tên người nhận.';
  if (!/^0\d{9}$/.test(normalisePhone(r.phone))) return 'Số điện thoại người nhận không hợp lệ.';
  if (!r.provinceCode || !r.wardCode) return 'Chọn Tỉnh/Thành phố và Phường/Xã.';
  if (!r.street.trim()) return 'Nhập địa chỉ cụ thể.';
  return null;
};

/** The body field the server takes, cleaned up */
export const receiverBody = (r: TypedReceiver): TypedReceiver => ({
  receiverName: r.receiverName.trim(), phone: normalisePhone(r.phone), provinceCode: r.provinceCode, wardCode: r.wardCode, street: r.street.trim(),
});

const EMPTY: TypedReceiver = { receiverName: '', phone: '', provinceCode: '', wardCode: '', street: '' };

/** "Nhập người nhận khác" at checkout (UC53 "Thay đổi thông tin người mua hộ, nhận hộ"): name, phone, two-level address. */
export const ProxyReceiverForm = ({ initial, onDone, onCancel }: {
  initial: TypedReceiver | null; onDone: (r: TypedReceiver) => void; onCancel: () => void;
}) => {
  const [form, setForm] = useState<TypedReceiver>(initial ?? EMPTY);
  const [shown, setShown] = useState('');
  const set = <K extends keyof TypedReceiver>(key: K, value: TypedReceiver[K]) => setForm((f) => ({ ...f, [key]: value }));
  const provinces = useQuery({ queryKey: ['divisions', ''], queryFn: () => accountApi.divisions(), staleTime: Infinity });
  const wards = useQuery({
    queryKey: ['divisions', form.provinceCode],
    queryFn: () => accountApi.divisions(form.provinceCode),
    enabled: Boolean(form.provinceCode),
    staleTime: Infinity,
  });

  const submit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const problem = receiverProblem(form);
    setShown(problem ?? '');
    if (!problem) onDone(receiverBody(form));
  };

  return (
    <form className="account-form address-form checkout-proxy-receiver" onSubmit={submit} data-testid="proxy-receiver-form">
      <h3 className="account-card-title">Người nhận hộ khác</h3>
      <p className="checkout-proxy-note">Chỉ dùng cho đơn này, không lưu vào sổ địa chỉ.</p>
      <div className="address-grid">
        <input className="account-input" placeholder="Họ và tên người nhận" value={form.receiverName} maxLength={100}
          onChange={(e) => set('receiverName', e.target.value)} aria-label="Tên người nhận hộ" data-testid="proxy-receiver-name" />
        <input className="account-input" placeholder="Số điện thoại" value={form.phone} inputMode="tel"
          onChange={(e) => set('phone', e.target.value)} aria-label="Số điện thoại người nhận hộ" data-testid="proxy-receiver-phone" />
      </div>
      <div className="address-grid">
        <SearchSelect label="Tỉnh/Thành phố" placeholder="Tỉnh/Thành phố" value={form.provinceCode} testId="proxy-receiver-province"
          options={(provinces.data ?? []).map((p) => ({ value: p.code, label: p.name }))}
          onChange={(v) => setForm((f) => ({ ...f, provinceCode: v, wardCode: '' }))} />
        <SearchSelect label="Phường/Xã" placeholder="Phường/Xã" value={form.wardCode} testId="proxy-receiver-ward" disabled={!form.provinceCode}
          options={(wards.data ?? []).map((w) => ({ value: w.code, label: w.name }))} onChange={(v) => set('wardCode', v)} />
      </div>
      <input className="account-input" placeholder="Địa chỉ cụ thể (số nhà, tên đường, thôn/xóm)" value={form.street} maxLength={255}
        onChange={(e) => set('street', e.target.value)} aria-label="Địa chỉ cụ thể người nhận hộ" data-testid="proxy-receiver-street" />
      {shown && <div className="account-error" role="alert">{shown}</div>}
      <div className="account-actions">
        <button type="submit" className="account-btn" data-testid="proxy-receiver-save">Giao tới người nhận này</button>
        <button type="button" className="account-btn-outline" onClick={onCancel} data-confirm="local">Huỷ</button>
      </div>
    </form>
  );
};
