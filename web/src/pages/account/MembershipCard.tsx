import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../../api/http';
import { membersApi, VERIFICATION_LABEL, type MembershipInput } from '../../api/members';
import UnionPicker from '../../components/UnionPicker';
import QueryState from '../../components/QueryState';

// UC41: thông tin đoàn viên — công đoàn cơ sở, nơi ở, mã đoàn viên và trạng thái xác minh (UC40)

const EMPTY: MembershipInput = { unionOrganizationId: null, provinceCode: null, wardCode: null, memberCode: null };

const MembershipCard = () => {
  const queryClient = useQueryClient();
  const membership = useQuery({ queryKey: ['union-membership'], queryFn: membersApi.myMembership });
  const [value, setValue] = useState<MembershipInput>(EMPTY);
  const [errors, setErrors] = useState<Record<string, string>>({});

  useEffect(() => {
    const m = membership.data;
    if (m) setValue({ unionOrganizationId: m.unionOrganizationId, provinceCode: m.provinceCode, wardCode: m.wardCode, memberCode: m.memberCode });
  }, [membership.data]);

  const save = useMutation({
    mutationFn: () => membersApi.updateMembership(value),
    onMutate: () => setErrors({}),
    onSuccess: (data) => queryClient.setQueryData(['union-membership'], data),
    onError: (err) => {
      if (err instanceof ApiError) setErrors(Object.fromEntries(err.fieldErrors.map((f) => [f.field, f.message])));
    },
  });

  const m = membership.data;
  return (
    <div className="account-card" data-testid="membership-card">
      <div className="account-card-head">
        <h2 className="account-card-title">Thông tin đoàn viên</h2>
        <p className="account-card-sub">Công đoàn cơ sở dùng thông tin này để xác minh đoàn viên và phát phiếu quà tặng</p>
      </div>
      <QueryState query={membership} isEmpty={(d) => d === null} emptyText="Chưa có thông tin đoàn viên — hãy chọn công đoàn cơ sở.">
        {(d) => d && (
          <div className={`account-notice member-status member-status-${d.verification.toLowerCase()}`} role="status">
            {VERIFICATION_LABEL[d.verification]}
            {d.verification === 'Rejected' && d.rejectReason ? ` — ${d.rejectReason}` : ''}
            {d.unionPath ? <div className="member-union-path">{d.unionPath}</div> : null}
          </div>
        )}
      </QueryState>
      <form
        className="account-form member-form"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <UnionPicker key={m?.unionOrganizationId ?? 'none'} value={value} onChange={setValue} unionLabel={m?.unionPath?.split(' › ').pop()} errors={errors} />
        {save.isError && !Object.keys(errors).length && (
          <div className="account-error">{save.error instanceof ApiError ? save.error.message : 'Đã có lỗi xảy ra.'}</div>
        )}
        {save.isSuccess && <div className="account-notice" role="status">Đã cập nhật thông tin đoàn viên.</div>}
        <button type="submit" className="account-btn-primary" disabled={save.isPending} data-testid="membership-save">
          Lưu thông tin đoàn viên
        </button>
      </form>
    </div>
  );
};

export default MembershipCard;
