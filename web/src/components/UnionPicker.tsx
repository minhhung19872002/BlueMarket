import { useEffect, useState } from 'react';
import { accountApi, type AdminDivision } from '../api/account';
import { membersApi, type MembershipInput, type UnionOrganization } from '../api/members';

// UC40: tỉnh / xã nơi ở + công đoàn cơ sở (tìm theo tên hoặc mã, lọc theo tỉnh) + mã đoàn viên

interface Props {
  value: MembershipInput;
  onChange: (value: MembershipInput) => void;
  // Name of the unit already chosen (profile page), shown until the member searches again
  unionLabel?: string | null;
  errors?: Record<string, string>;
}

const UnionPicker = ({ value, onChange, unionLabel, errors = {} }: Props) => {
  const [provinces, setProvinces] = useState<AdminDivision[]>([]);
  const [wards, setWards] = useState<AdminDivision[]>([]);
  const [q, setQ] = useState('');
  const [results, setResults] = useState<UnionOrganization[]>([]);
  const [chosen, setChosen] = useState<string | null>(unionLabel ?? null);

  useEffect(() => {
    accountApi.divisions().then(setProvinces).catch(() => setProvinces([]));
  }, []);

  useEffect(() => {
    if (!value.provinceCode) {
      setWards([]);
      return;
    }
    accountApi.divisions(value.provinceCode).then(setWards).catch(() => setWards([]));
  }, [value.provinceCode]);

  useEffect(() => {
    const keyword = q.trim();
    if (keyword.length < 2) {
      setResults([]);
      return;
    }
    const timer = window.setTimeout(() => {
      membersApi.unions({ q: keyword, provinceCode: value.provinceCode }).then(setResults).catch(() => setResults([]));
    }, 300);
    return () => window.clearTimeout(timer);
  }, [q, value.provinceCode]);

  const set = (patch: Partial<MembershipInput>) => onChange({ ...value, ...patch });

  return (
    <div className="union-picker" data-testid="union-picker">
      <select
        className="auth-input"
        aria-label="Tỉnh / thành phố"
        value={value.provinceCode ?? ''}
        onChange={(e) => set({ provinceCode: e.target.value || null, wardCode: null })}
      >
        <option value="">Tỉnh / thành phố</option>
        {provinces.map((p) => <option key={p.code} value={p.code}>{p.name}</option>)}
      </select>
      <select
        className="auth-input"
        aria-label="Xã / phường"
        value={value.wardCode ?? ''}
        disabled={!value.provinceCode}
        onChange={(e) => set({ wardCode: e.target.value || null })}
      >
        <option value="">Xã / phường</option>
        {wards.map((w) => <option key={w.code} value={w.code}>{w.name}</option>)}
      </select>
      {errors['member.wardCode'] && <div className="auth-field-error">{errors['member.wardCode']}</div>}
      <input
        type="search"
        className="auth-input"
        placeholder="Tìm công đoàn cơ sở (tên hoặc mã)"
        aria-label="Tìm công đoàn cơ sở"
        value={q}
        onChange={(e) => setQ(e.target.value)}
      />
      {results.length > 0 && (
        <ul className="union-results" role="listbox" aria-label="Kết quả công đoàn">
          {results.map((u) => (
            <li key={u.id}>
              <button
                type="button"
                className={u.id === value.unionOrganizationId ? 'active' : ''}
                onClick={() => {
                  set({ unionOrganizationId: u.id });
                  setChosen(u.name);
                  setQ('');
                }}
              >
                {u.name} <small>{u.code}</small>
              </button>
            </li>
          ))}
        </ul>
      )}
      {value.unionOrganizationId && chosen && (
        <div className="union-chosen" data-testid="union-chosen">
          Công đoàn: <strong>{chosen}</strong>
          <button type="button" className="auth-link-btn" onClick={() => { set({ unionOrganizationId: null }); setChosen(null); }}>
            Bỏ chọn
          </button>
        </div>
      )}
      {errors['member.unionOrganizationId'] && <div className="auth-field-error">{errors['member.unionOrganizationId']}</div>}
      <input
        type="text"
        className="auth-input"
        placeholder="Mã đoàn viên (nếu có)"
        aria-label="Mã đoàn viên"
        value={value.memberCode ?? ''}
        onChange={(e) => set({ memberCode: e.target.value || null })}
      />
    </div>
  );
};

export default UnionPicker;
