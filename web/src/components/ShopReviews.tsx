import { useState } from 'react';
import { Link } from 'react-router-dom';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { reviewsApi } from '../api/aftercare';
import { formatDate } from '../lib/datetime';
import { starShare } from './ProductReviews';
import { Pager, Stars } from './ui';
import './ProductReviews.css';

type Filter = { rating?: number; withMedia?: boolean };

/** UC34 "Xem đánh giá shop" (L230): the shop's star summary and the reviews of all its products, filtered by stars / media. */
const ShopReviews = ({ shopId }: { shopId: string }) => {
  const [filter, setFilter] = useState<Filter>({});
  const [page, setPage] = useState(1);
  const { data } = useQuery({
    queryKey: ['shop-reviews', shopId, filter, page],
    queryFn: () => reviewsApi.forShop(shopId, { ...filter, page }),
    placeholderData: keepPreviousData,
  });
  if (!data) return null;
  const { summary, reviews } = data;
  const chips: { label: string; f: Filter }[] = [
    { label: 'Tất cả', f: {} },
    ...[5, 4, 3, 2, 1].map((n) => ({ label: `${n} Sao (${summary.byStar[String(n)] ?? 0})`, f: { rating: n } })),
    { label: `Có hình ảnh / video (${summary.withMedia})`, f: { withMedia: true } },
  ];
  const pages = Math.max(1, Math.ceil(reviews.totalCount / reviews.pageSize));
  return (
    <div className="pd-section" data-testid="shop-reviews">
      <h2 className="pd-section-title">Đánh giá shop</h2>
      <div className="pd-rating-summary">
        <div className="pd-rating-score">
          <span><span className="pd-rating-big">{summary.average.toFixed(1)}</span> <span className="pd-rating-outof">trên 5</span></span>
          <Stars value={summary.average} size={18} />
          <span className="pd-rating-total">{summary.total} đánh giá</span>
        </div>
        <ul className="pd-rating-dist" aria-label="Phân bố số sao">
          {[5, 4, 3, 2, 1].map((n) => (
            <li key={n}>
              <span className="pd-rating-dist-label">{n} sao</span>
              <span className="pd-rating-dist-track" aria-hidden><span style={{ width: `${starShare(summary.byStar, n, summary.total)}%` }} /></span>
              <span className="pd-rating-dist-count">{summary.byStar[String(n)] ?? 0}</span>
            </li>
          ))}
        </ul>
        <div className="pd-review-filters" role="group" aria-label="Lọc đánh giá">
          {chips.map((c) => {
            const active = JSON.stringify(c.f) === JSON.stringify(filter);
            return (
              <button key={c.label} type="button" className={active ? 'active' : ''} aria-pressed={active} onClick={() => { setFilter(c.f); setPage(1); }}>
                {c.label}
              </button>
            );
          })}
        </div>
      </div>
      {reviews.items.length === 0 ? (
        <p className="pd-review-empty">Chưa có đánh giá nào{summary.total > 0 ? ' phù hợp bộ lọc' : ' cho shop này'}.</p>
      ) : (
        <div className="pd-reviews">
          {reviews.items.map(({ review: r, productId, productName }) => (
            <div key={r.id} className="pd-review" data-testid="shop-review">
              <div className="pd-review-avatar" aria-hidden>{r.reviewerName.charAt(0).toUpperCase()}</div>
              <div className="pd-review-body">
                <div className="pd-review-name">{r.reviewerName}</div>
                <div className="pd-review-stars"><Stars value={r.rating} size={12} /></div>
                <div className="pd-review-date">{formatDate(r.createdAt)} | <Link to={`/san-pham/${productId}`}>{productName}</Link>{r.variant && ` · ${r.variant}`}</div>
                {r.content && <p className="pd-review-text">{r.content}</p>}
                {r.sellerReply && <div className="pd-review-reply"><strong>Phản hồi của người bán:</strong> {r.sellerReply}</div>}
              </div>
            </div>
          ))}
        </div>
      )}
      <Pager page={page} total={pages} onPage={setPage} testId="shop-reviews-pager" label="Trang đánh giá shop" />
    </div>
  );
};

export default ShopReviews;
