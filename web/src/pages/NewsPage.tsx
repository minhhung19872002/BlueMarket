import { useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { postsApi, type PostKind } from '../api/posts';
import PostTile from '../components/PostTile';
import QueryState from '../components/QueryState';
import Carousel from '../components/ui/Carousel';
import { Pager } from '../components/ui';
import { handleImgError, imageOrPlaceholder, imageSrcSet } from '../lib/image';
import { usePageTitle } from '../lib/pageTitle';
import './NewsPage.css';

// UC36 Tin tức (list) with the banner posts on top (UC38); "Bài viết hàng hoá" is a tab of the same list
const TABS: [PostKind | 'all', string][] = [['all', 'Tất cả'], ['News', 'Tin tức'], ['ProductArticle', 'Bài viết hàng hoá']];
const PAGE_SIZE = 12;

const NewsPage = () => {
  usePageTitle('Tin tức');
  const [params, setParams] = useSearchParams();
  const kind = (params.get('loai') as PostKind | null) ?? undefined;
  const q = params.get('q') ?? '';
  const page = Math.max(1, Number(params.get('trang') ?? 1) || 1);
  const [draft, setDraft] = useState(q);
  const posts = useQuery({ queryKey: ['posts', kind, q, page], queryFn: () => postsApi.list({ kind, q, page, pageSize: PAGE_SIZE }) });
  const banners = useQuery({ queryKey: ['posts', 'banner'], queryFn: () => postsApi.list({ banner: true, pageSize: 6 }), staleTime: 5 * 60_000 });

  const set = (changes: Record<string, string | null>) => {
    const next = new URLSearchParams(params);
    Object.entries(changes).forEach(([k, v]) => (v ? next.set(k, v) : next.delete(k)));
    setParams(next);
  };
  const search = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    set({ q: draft.trim() || null, trang: null });
  };

  const slides = banners.data?.items ?? [];
  return (
    <div className="container news-page" data-testid="news-page">
      {slides.length > 0 && (
        <section className="news-banners" aria-label="Bài viết banner">
          <Carousel label="Bài viết banner">
            {slides.map((p) => (
              <Link key={p.id} to={`/tin-tuc/${p.slug}`} className="news-banner" data-testid="news-banner">
                <img src={imageOrPlaceholder(p.coverUrl)} srcSet={imageSrcSet(p.coverUrl)} sizes="(max-width: 1200px) 100vw, 1200px" alt="" width={1200} height={400} onError={handleImgError} />
                <span className="news-banner-title">{p.title}</span>
              </Link>
            ))}
          </Carousel>
        </section>
      )}
      <div className="news-head">
        <h1>Tin tức</h1>
        <form className="news-search" role="search" onSubmit={search}>
          <input value={draft} onChange={(e) => setDraft(e.target.value)} placeholder="Tìm bài viết" aria-label="Tìm bài viết" />
          <button type="submit">Tìm</button>
        </form>
      </div>
      <div className="news-tabs" role="tablist" aria-label="Loại bài viết">
        {TABS.map(([key, label]) => (
          <button key={key} type="button" role="tab" aria-selected={(kind ?? 'all') === key} className={(kind ?? 'all') === key ? 'active' : ''}
            onClick={() => set({ loai: key === 'all' ? null : key, trang: null })}>
            {label}
          </button>
        ))}
      </div>
      <QueryState query={posts} isEmpty={(d) => d.items.length === 0} emptyText="Chưa có bài viết.">
        {(d) => (
          <>
            <div className="news-grid">{d.items.map((p) => <PostTile key={p.id} post={p} />)}</div>
            <Pager page={page} total={Math.ceil(d.totalCount / PAGE_SIZE)} onPage={(p) => set({ trang: p > 1 ? String(p) : null })} label="Trang tin tức" />
          </>
        )}
      </QueryState>
    </div>
  );
};

export default NewsPage;
