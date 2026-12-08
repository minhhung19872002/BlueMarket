import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { giftApi, unionApi, type MyGiftVoucher, type UnionMember } from '../../api/gift';
import { cartApi, checkoutApi } from '../../api/commerce';
import { CART_KEY } from '../../context/CartContext';
import { placeProxyBatch, tickedLines, type BatchMember, type BatchResult } from '../../lib/proxyBatch';
import { formatPrice } from '../../lib/money';
import { formatDate, formatDateTime } from '../../lib/datetime';
import { usePageTitle } from '../../lib/pageTitle';
import { useProxyMember } from '../../stores/proxyMember';
import QueryState from '../../components/QueryState';

const DAY = 86_400_000;

/** "Còn 3 ngày" / "Còn 5 giờ" / "Đã hết hạn" (UC43 xem thời gian còn lại). */
export const timeLeft = (expiresAt: string, now = Date.now()): string => {
  const ms = new Date(expiresAt).getTime() - now;
  if (ms <= 0) return 'Đã hết hạn';
  if (ms >= DAY) return `Còn ${Math.floor(ms / DAY)} ngày`;
  const hours = Math.floor(ms / 3_600_000);
  return hours > 0 ? `Còn ${hours} giờ` : `Còn ${Math.max(1, Math.floor(ms / 60_000))} phút`;
};

const statusLabel = (v: MyGiftVoucher) =>
  v.usable ? timeLeft(v.expiresAt) : v.status === 'Revoked' ? 'Đã thu hồi' : v.status === 'Used' ? 'Đã dùng hết' : 'Hết hạn / chưa đến hạn';

const GiftHistory = ({ id }: { id: string }) => {
  const history = useQuery({ queryKey: ['gift-history', id], queryFn: () => giftApi.history(id) });
  return (
    <QueryState query={history} isEmpty={(d) => d.length === 0} emptyText={<p className="account-empty">Chưa sử dụng.</p>}>
      {(rows) => (
        <ul className="gift-history">
          {rows.map((t) => (
            <li key={t.id}>
              {formatDateTime(t.createdAt)} · {t.kind === 'Spend' ? '−' : '+'}{formatPrice(t.amount)} · {t.note}
              {t.shopName && ` · ${t.shopName}`}
              {t.placedByOfficer && ' · cán bộ công đoàn đặt hộ'}
            </li>
          ))}
        </ul>
      )}
    </QueryState>
  );
};

/** UC43: phiếu quà tặng Công đoàn in the voucher wallet: balance, time left, history, "Mua ngay". */
export const GiftVoucherSection = () => {
  const mine = useQuery({ queryKey: ['gift-vouchers'], queryFn: giftApi.mine });
  const [open, setOpen] = useState<string | null>(null);
  return (
    <section className="gift-section" data-testid="gift-vouchers">
      <h3 className="account-subtitle">Phiếu quà tặng Công đoàn</h3>
      <QueryState query={mine} isEmpty={(d) => d.items.length === 0} emptyText={<p className="account-empty">Bạn chưa có phiếu quà tặng Công đoàn.</p>}>
        {(data) => (
          <>
            <p className="gift-summary">Số dư dùng được: <strong>{formatPrice(data.usableBalance)}</strong> ({data.usableCount} phiếu)</p>
            <div className="voucher-list">
              {data.items.map((v) => (
                <div key={v.id} className={`voucher-ticket gift-ticket ${v.usable ? '' : 'gift-ticket--off'}`} data-testid="gift-voucher-item">
                  <div className="voucher-ticket-side">Công đoàn</div>
                  <div className="voucher-ticket-body">
                    <strong>{v.batchName} · {formatPrice(v.balance)} / {formatPrice(v.faceValue)}</strong>
                    <span>Mã {v.code} · HSD {formatDate(v.expiresAt)} · {statusLabel(v)}</span>
                    <span>
                      {v.multiUse ? 'Dùng nhiều lần đến hết số dư' : 'Dùng một lần'} · {v.shopCount === 0 ? 'Áp dụng mọi cửa hàng tham gia' : `Áp dụng ${v.shopCount} cửa hàng${v.shopNames.length ? `: ${v.shopNames.join(', ')}` : ''}`}
                    </span>
                    <button type="button" className="account-link-btn" onClick={() => setOpen(open === v.id ? null : v.id)}>
                      {open === v.id ? 'Ẩn lịch sử' : 'Lịch sử sử dụng'}
                    </button>
                    {open === v.id && <GiftHistory id={v.id} />}
                  </div>
                  {v.usable && <Link className="account-btn" to="/" data-testid="gift-buy-now">Mua ngay</Link>}
                </div>
              ))}
            </div>
          </>
        )}
      </QueryState>
    </section>
  );
};

/** UC53: cán bộ công đoàn chọn đoàn viên để mua hộ, nhận hộ; danh sách đơn đã đặt hộ. */
export const UnionBuyPage = () => {
  usePageTitle('Mua hộ đoàn viên');
  const navigate = useNavigate();
  const setProxy = useProxyMember((st) => st.setMember);
  const current = useProxyMember((st) => st.member);
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const me = useQuery({ queryKey: ['union-me'], queryFn: unionApi.me });
  const members = useQuery({
    queryKey: ['union-members', search, page], queryFn: () => unionApi.members(search, page), enabled: me.data?.isOfficer === true,
    placeholderData: keepPreviousData,
  });
  const orders = useQuery({ queryKey: ['union-orders'], queryFn: () => unionApi.orders(1), enabled: me.data?.isOfficer === true });
  // UC53 "đặt hộ gộp": the members ticked across pages, each getting one COD order of the lines ticked in the cart
  const queryClient = useQueryClient();
  const [picked, setPicked] = useState<Record<string, UnionMember>>({});
  const [batchRunning, setBatchRunning] = useState(false);
  const [batchError, setBatchError] = useState<string | null>(null);
  const [batchResults, setBatchResults] = useState<BatchResult[]>([]);
  const pickedList = Object.values(picked);
  const togglePick = (m: UnionMember) =>
    setPicked((cur) => { const next = { ...cur }; if (next[m.userId]) delete next[m.userId]; else next[m.userId] = m; return next; });
  const runBatch = async () => {
    setBatchError(null);
    setBatchResults([]);
    const lines = tickedLines(await cartApi.get());
    if (lines.length === 0) { setBatchError('Giỏ hàng chưa có sản phẩm nào được chọn. Hãy thêm và tick sản phẩm cần mua cho mỗi đoàn viên.'); return; }
    if (!window.confirm(`Đặt ${pickedList.length} đơn (mỗi đoàn viên một đơn, thanh toán khi nhận hàng) với các sản phẩm đang chọn trong giỏ?`)) return;
    setProxy(null);
    setBatchRunning(true);
    try {
      await placeProxyBatch(pickedList.map((m) => ({ userId: m.userId, fullName: m.fullName })), lines, `union-batch-${Date.now()}`, {
        cart: cartApi.get,
        add: cartApi.add,
        update: cartApi.update,
        quote: checkoutApi.quote,
        place: (key, request, total) => checkoutApi.place(key, request, total),
        // Ship to the member's own default address when they have one, else to the officer ("nhận hộ")
        addressFor: async (m: BatchMember) => {
          const addresses = await unionApi.addresses(m.userId);
          return (addresses.find((a) => a.isDefault) ?? addresses[0])?.id ?? null;
        },
      }, setBatchResults);
    } finally {
      setBatchRunning(false);
      void queryClient.invalidateQueries({ queryKey: CART_KEY });
      void queryClient.invalidateQueries({ queryKey: ['union-orders'] });
    }
  };

  if (me.data && !me.data.isOfficer)
    return (
      <div className="account-card">
        <h2 className="account-title">Mua hộ, nhận hộ</h2>
        <p className="account-empty">Chức năng dành cho cán bộ công đoàn cơ sở. Liên hệ quản trị để được chỉ định.</p>
      </div>
    );

  return (
    <div className="account-card" data-testid="union-buy-page">
      <h2 className="account-title">Mua hộ, nhận hộ cho đoàn viên</h2>
      {me.data && <p>Đơn vị: <strong>{me.data.unionName}</strong> · {me.data.memberCount} đoàn viên (gồm đơn vị cấp dưới)</p>}
      {current && (
        <div className="account-message" role="status">
          Đang mua hộ cho <strong>{current.fullName}</strong>. Thêm sản phẩm vào giỏ rồi thanh toán;{' '}
          <button type="button" className="account-link-btn" onClick={() => setProxy(null)}>Thôi mua hộ</button>
        </div>
      )}
      <form className="union-search" onSubmit={(e) => { e.preventDefault(); setPage(1); setSearch(keyword.trim()); }}>
        <input value={keyword} onChange={(e) => setKeyword(e.target.value)} placeholder="Tên, số điện thoại hoặc mã đoàn viên" aria-label="Tìm đoàn viên" />
        <button type="submit" className="account-btn">Tìm</button>
      </form>
      <QueryState query={members} isEmpty={(d) => d.items.length === 0} emptyText={<p className="account-empty">Không tìm thấy đoàn viên.</p>}>
        {(data) => (
          <>
            <table className="account-table">
              <thead><tr><th aria-label="Chọn để đặt gộp" /><th>Đoàn viên</th><th>Đơn vị</th><th>Phiếu quà tặng</th><th /></tr></thead>
              <tbody>
                {data.items.map((m) => (
                  <tr key={m.userId} data-testid="union-member">
                    <td><input type="checkbox" checked={!!picked[m.userId]} onChange={() => togglePick(m)} aria-label={`Chọn ${m.fullName} để đặt gộp`} data-testid="union-pick" /></td>
                    <td>{m.fullName}<br /><small>{m.maskedPhone}{m.memberCode && ` · ${m.memberCode}`}</small></td>
                    <td>{m.unionName}</td>
                    <td>{m.giftCount > 0 ? `${formatPrice(m.giftBalance)} (${m.giftCount} phiếu)` : 'Không có'}</td>
                    <td>
                      <button type="button" className="account-btn" data-testid="union-buy-for"
                        onClick={() => { setProxy({ userId: m.userId, fullName: m.fullName, maskedPhone: m.maskedPhone, unionName: m.unionName }); navigate('/gio-hang'); }}>
                        Mua hộ
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            {data.totalCount > data.pageSize && (
              <div className="account-pager">
                <button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)}>Trước</button>
                <span>Trang {page} / {Math.ceil(data.totalCount / data.pageSize)}</span>
                <button type="button" disabled={page * data.pageSize >= data.totalCount} onClick={() => setPage(page + 1)}>Sau</button>
              </div>
            )}
          </>
        )}
      </QueryState>

      {pickedList.length > 0 && (
        <div className="account-message union-batch" role="region" aria-label="Đặt hộ gộp" data-testid="union-batch">
          <p>
            Đã chọn <strong>{pickedList.length}</strong> đoàn viên: {pickedList.map((m) => m.fullName).join(', ')}.
            Mỗi người sẽ có một đơn riêng gồm các sản phẩm đang được chọn trong <Link to="/gio-hang">giỏ hàng</Link>, thanh toán khi nhận hàng.
            Muốn dùng phiếu quà tặng của đoàn viên thì mua hộ từng người (cần OTP của chính họ).
          </p>
          <button type="button" className="account-btn" disabled={batchRunning} onClick={() => void runBatch()} data-testid="union-batch-place">
            {batchRunning ? `Đang đặt ${batchResults.length + 1}/${pickedList.length}…` : `Đặt hộ gộp ${pickedList.length} đơn`}
          </button>{' '}
          <button type="button" className="account-link-btn" disabled={batchRunning} onClick={() => { setPicked({}); setBatchResults([]); }}>Bỏ chọn</button>
          {batchError && <p className="account-error" role="alert">{batchError}</p>}
          {batchResults.length > 0 && (
            <ul data-testid="union-batch-results">
              {batchResults.map((r) => (
                <li key={r.member.userId}>
                  {r.member.fullName}: {r.ok ? <>đã đặt {r.codes.join(', ')} ({formatPrice(r.total)})</> : <span className="account-error">{r.error}</span>}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}

      <h3 className="account-subtitle">Đơn đã đặt hộ</h3>
      <QueryState query={orders} isEmpty={(d) => d.items.length === 0} emptyText={<p className="account-empty">Chưa có đơn mua hộ.</p>}>
        {(data) => (
          <table className="account-table">
            <thead><tr><th>Mã đơn</th><th>Đoàn viên</th><th>Shop</th><th>Tổng tiền</th><th>Ngày đặt</th></tr></thead>
            <tbody>
              {data.items.map((o) => (
                <tr key={o.id}>
                  <td><Link to={`/tai-khoan/don-mua/${o.code}`}>{o.code}</Link></td>
                  <td>{o.memberName}</td>
                  <td>{o.shopName}</td>
                  <td>{formatPrice(o.grandTotal)}</td>
                  <td>{formatDateTime(o.createdAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </QueryState>
    </div>
  );
};
