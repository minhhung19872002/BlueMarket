import { useState, type FormEvent } from 'react';
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { walletApi, type WalletVoucher } from '../api/commerce';
import { ApiError } from '../api/http';
import { useAuth } from '../context/AuthContext';
import Countdown from '../components/Countdown';
import QueryState from '../components/QueryState';
import { Ticket, VoucherStub } from '../components/ui/Ticket';
import { formatDate } from '../lib/datetime';
import { usePageTitle } from '../lib/pageTitle';
import { describeVoucher } from '../lib/vouchers';
import './VoucherHubPage.css';

// UC35 Voucher: every running public voucher of the platform and the shops — search, time left, "Lấy mã", "Mua ngay"

type Owner = 'all' | 'Platform' | 'Shop';
const DAY_MS = 86_400_000;

/** Where "Mua ngay" leads: the one product it covers, the shop, or the whole market. */
const buyNowPath = (w: WalletVoucher) => {
  if (w.voucher.productIds?.length === 1) return `/san-pham/${w.voucher.productIds[0]}`;
  if (w.voucher.owner === 'Shop' && w.shopSlug) return `/shop/${w.shopSlug}`;
  return '/tim-kiem';
};

const TimeLeft = ({ endAt }: { endAt: string }) => {
  const left = new Date(endAt).getTime() - Date.now();
  if (left > DAY_MS) return <span className="vh-left">Còn {Math.floor(left / DAY_MS)} ngày · HSD {formatDate(endAt)}</span>;
  return <span className="vh-left vh-left-soon">Sắp hết hạn: <Countdown endAt={endAt} skewMs={0} /></span>;
};

const VoucherHubPage = () => {
  usePageTitle('Mã giảm giá');
  const { isLoggedIn } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const queryClient = useQueryClient();
  const [params, setParams] = useSearchParams();
  const q = params.get('q') ?? '';
  const owner = (params.get('loai') as Owner | null) ?? 'all';
  const [draft, setDraft] = useState(q);
  const [message, setMessage] = useState('');
  const vouchers = useQuery({ queryKey: ['voucher-hub', q, isLoggedIn], queryFn: () => walletApi.hub(q || undefined), staleTime: 30_000 });

  const setParam = (key: string, value: string | null) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value);
    else next.delete(key);
    setParams(next, { replace: true });
  };

  const search = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setParam('q', draft.trim() || null);
  };

  const claim = async (id: string) => {
    if (!isLoggedIn) {
      navigate('/dang-nhap', { state: { from: `${location.pathname}${location.search}` } });
      return;
    }
    try {
      setMessage((await walletApi.claim(id)).message);
      void queryClient.invalidateQueries({ queryKey: ['voucher-hub'] });
      void queryClient.invalidateQueries({ queryKey: ['wallet'] });
    } catch (e) {
      setMessage(e instanceof ApiError ? e.message : 'Không lưu được voucher.');
    }
  };

  return (
    <div className="container voucher-hub" data-testid="voucher-hub">
      <div className="vh-head">
        <h1 className="vh-title">Mã giảm giá</h1>
        <form className="vh-search" onSubmit={search} role="search">
          <input value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="Tìm voucher theo tên, mã hoặc tên shop" aria-label="Tìm voucher" />
          <button type="submit">Tìm</button>
        </form>
      </div>
      <div className="vh-tabs" role="tablist" aria-label="Loại voucher">
        {([['all', 'Tất cả'], ['Platform', 'Voucher của sàn'], ['Shop', 'Voucher của shop']] as const).map(([key, label]) => (
          <button key={key} type="button" role="tab" aria-selected={owner === key} className={owner === key ? 'active' : ''}
            onClick={() => setParam('loai', key === 'all' ? null : key)}>
            {label}
          </button>
        ))}
      </div>
      {message && <div className="vh-message" role="status">{message}</div>}
      <QueryState query={vouchers} isEmpty={(list) => list.filter((w) => owner === 'all' || w.voucher.owner === owner).length === 0}
        emptyText="Chưa có voucher phù hợp.">
        {(list) => (
          <div className="vh-grid">
            {list.filter((w) => owner === 'all' || w.voucher.owner === owner).map((w) => (
              <Ticket key={w.voucher.id} testId="vh-voucher" freeship={w.voucher.type === 'FreeShipping'}
                stub={<VoucherStub type={w.voucher.type} label={w.voucher.owner === 'Shop' ? (w.voucher.shopName ?? 'Shop') : 'Chợ Tết'} />}
                action={(
                  <div className="vh-actions">
                    <button type="button" disabled={w.claimed} onClick={() => void claim(w.voucher.id)} data-testid="vh-claim">
                      {w.claimed ? 'Đã lưu' : 'Lấy mã'}
                    </button>
                    <Link to={buyNowPath(w)} className="vh-buy" data-testid="vh-buy">Mua ngay</Link>
                  </div>
                )}>
                <strong>{w.voucher.name}</strong>
                <span>{describeVoucher(w.voucher)}</span>
                <span className="vh-code">Mã: {w.voucher.code}</span>
                {w.voucher.totalQuota != null && (
                  <span className="vh-quota">Đã dùng {Math.min(100, Math.round((w.voucher.usedCount / Math.max(1, w.voucher.totalQuota)) * 100))}%</span>
                )}
                <TimeLeft endAt={w.voucher.endAt} />
                {w.problem && <span className="vh-problem">{w.problem}</span>}
              </Ticket>
            ))}
          </div>
        )}
      </QueryState>
    </div>
  );
};

export default VoucherHubPage;
