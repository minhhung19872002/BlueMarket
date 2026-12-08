import type { CSSProperties } from 'react';
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Trash2 } from 'lucide-react';
import Banner, { HomeStrip } from '../components/Banner';
import CategoryShortcuts from '../components/CategoryShortcuts';
import CategoryGrid from '../components/CategoryGrid';
import MallBrands from '../components/MallBrands';
import TopCategories from '../components/TopCategories';
import ProductCard from '../components/ProductCard';
import QueryState from '../components/QueryState';
import FlashSaleBlock from '../components/FlashSaleBlock';
import HomePopup from '../components/HomePopup';
import { ConfirmButton } from '../components/ConfirmDialog';
import Carousel from '../components/ui/Carousel';
import { ProductGridSkeleton, Section } from '../components/ui';
import { storefrontApi } from '../api/storefront';
import { useAuth } from '../context/AuthContext';
import './HomePage.css';
import '../components/ProductGrid.css';
import { useHomeTitle } from '../lib/pageTitle';
import { mixCovers } from '../lib/covers';
import { postsApi } from '../api/posts';
import PostTile from '../components/PostTile';
import './NewsPage.css';

const PAGE_SIZE = 24;
// "Sản phẩm đã xem": shown from 3 products; a full row of the carousel holds 6
const MIN_VIEWED = 3;
const ROW = 6;

/**
 * "Đã xem gần đây" (G2-B1): one sliding row with "Xoá lịch sử". G-VIS round 2: hidden below 3 products; below a full row
 * (6) the cards keep their size and spread over the width instead of leaving the right half empty.
 */
const RecentlyViewed = ({ isLoggedIn }: { isLoggedIn: boolean }) => {
  const queryClient = useQueryClient();
  const viewed = useQuery({ queryKey: ['viewed', isLoggedIn], queryFn: storefrontApi.viewed });
  const clear = useMutation({
    mutationFn: storefrontApi.clearViewed,
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['viewed'] }),
  });
  const items = viewed.data ?? [];
  if (items.length < MIN_VIEWED) return null;
  return (
    <Section title="Sản phẩm đã xem" testId="viewed-section" className="home-viewed"
      extra={<ConfirmButton className="home-viewed-clear" message="Xoá toàn bộ lịch sử sản phẩm đã xem?" confirmLabel="Xoá"
        onConfirm={() => clear.mutate()} disabled={clear.isPending} testId="viewed-clear">
        <Trash2 size={14} aria-hidden /> Xoá lịch sử
      </ConfirmButton>}>
      <div className="home-row">
        {items.length < ROW
          ? <div className="home-viewed-few" style={{ '--viewed-count': items.length } as CSSProperties} data-testid="viewed-few">
              {mixCovers(items).map((p) => <ProductCard key={p.id} product={p} variant="compact" />)}
            </div>
          : <Carousel label="Sản phẩm đã xem">{mixCovers(items).map((p) => <ProductCard key={p.id} product={p} variant="compact" />)}</Carousel>}
      </div>
    </Section>
  );
};

// UC30 "Sản phẩm nổi bật": chosen by QTHT / CRM; the server tops it up with best sellers
const FeaturedProducts = () => {
  const { data = [] } = useQuery({ queryKey: ['home', 'featured'], queryFn: storefrontApi.featured, staleTime: 5 * 60_000 });
  if (data.length === 0) return null;
  return (
    <Section title="Sản phẩm nổi bật" testId="featured-section" className="home-featured" more={{ to: '/tim-kiem?sort=BestSelling' }}>
      <div className="home-row">
        <Carousel label="Sản phẩm nổi bật">{data.map((p) => <ProductCard key={p.id} product={p} variant="compact" />)}</Carousel>
      </div>
    </Section>
  );
};

// UC37 "Bài viết nổi bật": the platform's featured posts
const FeaturedPosts = () => {
  const { data } = useQuery({ queryKey: ['posts', 'featured'], queryFn: () => postsApi.list({ featured: true, pageSize: 8 }), staleTime: 5 * 60_000 });
  const items = data?.items ?? [];
  if (items.length === 0) return null;
  return (
    <Section title="Bài viết nổi bật" testId="featured-posts" className="home-featured-posts" more={{ to: '/tin-tuc' }}>
      <div className="home-row">
        <Carousel label="Bài viết nổi bật">{items.map((p) => <PostTile key={p.id} post={p} compact />)}</Carousel>
      </div>
    </Section>
  );
};

const HomePage = () => {
  useHomeTitle();
  const { isLoggedIn } = useAuth();
  const recommendations = useInfiniteQuery({
    queryKey: ['home', 'recommendations', isLoggedIn],
    queryFn: ({ pageParam }) => storefrontApi.recommendations(pageParam, PAGE_SIZE),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });

  return (
    <div className="home-page">
      <HomePopup />
      {/* Hero + quick links on one white band across the page (G-VIS) */}
      <div className="home-hero-band">
        <div className="container">
          <Banner />
          <CategoryShortcuts />
        </div>
      </div>
      <div className="container">
        <FlashSaleBlock />
        <HomeStrip />
        <CategoryGrid />
        <MallBrands />
        <FeaturedProducts />
        <TopCategories />
        <FeaturedPosts />
        <RecentlyViewed isLoggedIn={isLoggedIn} />

        {/* "Gợi ý hôm nay": the title bar stays under the header while the grid scrolls (G2-B1). It sticks inside the grid's
            own box only: past the last row it scrolls away and never covers "Xem thêm" or the footer (G-VIS round 2, L184) */}
        <section className="home-daily" aria-labelledby="home-daily-title">
          <div className="home-daily-scope" data-testid="daily-scope">
            <div className="home-daily-bar" data-testid="daily-bar">
              <h2 id="home-daily-title" className="home-daily-title">Gợi ý hôm nay</h2>
            </div>
            <QueryState query={recommendations} loading={<ProductGridSkeleton count={12} />}>
              {(d) => (
                <div className="product-grid" data-testid="daily-grid">
                  {mixCovers(d.pages.flatMap((p) => p.items)).map((p) => <ProductCard key={p.id} product={p} variant="compact" />)}
                </div>
              )}
            </QueryState>
          </div>
          {recommendations.isFetchingNextPage && <ProductGridSkeleton count={6} />}
          {recommendations.hasNextPage && (
            <div className="home-load-more">
              <button
                className="home-load-more-btn"
                onClick={() => void recommendations.fetchNextPage()}
                disabled={recommendations.isFetchingNextPage}
                data-testid="load-more"
              >
                {recommendations.isFetchingNextPage ? 'Đang tải…' : 'Xem thêm'}
              </button>
            </div>
          )}
        </section>
      </div>
    </div>
  );
};

export default HomePage;
