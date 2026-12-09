import { useState } from 'react';
import { ActivityIndicator, Alert, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { FlashList } from '@shopify/flash-list';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { formatDate, formatNumber, routeFor } from '@/lib/format';
import { useFeature } from '@/lib/appConfig';
import { HtmlView } from '@/components/HtmlView';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { discovery, nextPage, type ReviewFilter } from '@/features/discovery/api';
import { OfflineStrip, ProductStrip, SectionHeader, SortBar, Stars, Tile, VoucherTicket } from '@/features/discovery/components';
import { PhotoViewer } from '@/features/discovery/PhotoViewer';
import { ReviewItem } from '@/features/discovery/ReviewItem';
import { useClaimVoucher, useRequireSignIn } from '@/features/discovery/hooks';
import type { PagedResult, ProductCard, ProductSort, ShopHomeBlock, ShopPage } from '@web/types';
import { useTranslation } from '@/i18n';

type Tab = 'home' | 'products' | 'reviews' | 'intro';
// Labels: discovery.shop.tabs.<key>, translated at render time
const TABS: Tab[] = ['home', 'products', 'reviews', 'intro'];

function HomeBlock({ b }: { b: ShopHomeBlock }) {
  if (b.type === 'Products' || b.type === 'Category') {
    if (b.products.length === 0) return null;
    return (
      <View style={s.block}>
        {!!b.title && <Text style={[ui.title, { marginHorizontal: space.md, marginBottom: space.sm }]}>{b.title}</Text>}
        <ProductStrip products={b.products} />
      </View>
    );
  }
  if (b.type === 'Banner' && b.images.length > 0) {
    return (
      <ScrollView horizontal pagingEnabled showsHorizontalScrollIndicator={false} style={s.block}>
        {b.images.map((img, i) => {
          const to = routeFor(img.link);
          return (
            <Pressable key={`${i}-${img.url}`} disabled={!to} onPress={() => to && router.push(to as never)} accessibilityRole={to ? 'link' : 'image'}>
              <Image source={img.url} style={s.banner} contentFit="cover" cachePolicy="disk" />
            </Pressable>
          );
        })}
      </ScrollView>
    );
  }
  if (b.type === 'Text' && b.text) {
    return (
      <View style={[s.block, { paddingHorizontal: space.md }]}>
        {!!b.title && <Text style={ui.title}>{b.title}</Text>}
        <Text style={{ color: colors.text, marginTop: 4, lineHeight: 20 }}>{b.text}</Text>
      </View>
    );
  }
  return null;
}

// M33 / UC34: shop header, follow, chat, tabs Shop · Sản phẩm · Đánh giá · Giới thiệu.
// The route param is the shop's slug (same as the web's /shop/:slug) or its id: GET /api/shops/{slugOrId} takes both.
export default function ShopScreen() {
  const { t } = useTranslation();
  const params = useLocalSearchParams<{ id: string; slug?: string }>();
  const slug = params.slug ?? params.id;
  const queryClient = useQueryClient();
  const requireSignIn = useRequireSignIn();
  const chatOn = useFeature('chat');
  const [tab, setTab] = useState<Tab>('home');
  const [categoryId, setCategoryId] = useState<string | null>(null);
  const [sort, setSort] = useState<ProductSort>('Relevance');
  const [reviewFilter, setReviewFilter] = useState<ReviewFilter>({});
  const [viewer, setViewer] = useState<{ urls: string[]; index: number } | null>(null);

  const page = useQuery({ queryKey: ['shop', slug], queryFn: () => discovery.shop(slug), enabled: !!slug });
  const shopId = page.data?.shop.id;
  const stats = useQuery({ queryKey: ['shop-chat-stats', shopId], queryFn: () => discovery.shopChatStats(shopId!), enabled: !!shopId });
  const home = useQuery({ queryKey: ['shop-home', shopId], queryFn: () => discovery.shopHome(shopId!), enabled: !!shopId && tab === 'home' });
  const offers = useQuery({ queryKey: ['shop-offers', shopId], queryFn: () => discovery.shopOffers(shopId!), enabled: !!shopId && tab === 'home' });
  const vouchers = useQuery({ queryKey: ['shop-vouchers', shopId], queryFn: () => discovery.shopVouchers(shopId!), enabled: !!shopId && tab === 'home' });
  const bestSellers = useQuery({
    queryKey: ['shop-best', shopId], queryFn: () => discovery.search({ shopId, sort: 'BestSelling', pageSize: 10 }),
    enabled: !!shopId && tab === 'home' && home.isSuccess && home.data.length === 0,
  });
  const products = useInfiniteQuery({
    queryKey: ['shop-products', shopId, categoryId, sort],
    queryFn: ({ pageParam }): Promise<PagedResult<ProductCard>> => categoryId
      ? discovery.shopCategoryProducts(shopId!, categoryId, pageParam, sort)
      : discovery.search({ shopId, sort, page: pageParam }),
    initialPageParam: 1,
    getNextPageParam: nextPage,
    enabled: !!shopId && tab === 'products',
  });
  const reviews = useInfiniteQuery({
    queryKey: ['shop-reviews', shopId, reviewFilter],
    queryFn: ({ pageParam }) => discovery.shopReviews(shopId!, reviewFilter, pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => nextPage(last.reviews),
    enabled: !!shopId && tab === 'reviews',
  });
  const claim = useClaimVoucher(['shop-vouchers', shopId]);

  const follow = useMutation({
    mutationFn: (on: boolean) => discovery.follow(shopId!, on).then((r) => ({ on, count: r.data })),
    onSuccess: ({ on, count }) => {
      queryClient.setQueryData<ShopPage>(['shop', slug], (old) => old && { ...old, isFollowing: on, shop: { ...old.shop, followerCount: count } });
      void queryClient.invalidateQueries({ queryKey: ['followed-shops'] });
    },
    onError: (e) => Alert.alert(t('discovery.shop.actionFailed'), errorMessage(e)),
  });

  if (!page.data) {
    if (page.isError) {
      return (
        <>
          <Stack.Screen options={{ title: t('discovery.shop.title') }} />
          <ErrorView error={page.error} onRetry={() => void page.refetch()} />
        </>
      );
    }
    return <Loading />;
  }
  const p = page.data;
  const sh = p.shop;

  const header = (
    <View>
      <View style={s.cover}>
        {p.coverUrl ? <Image source={p.coverUrl} style={StyleSheet.absoluteFill} contentFit="cover" cachePolicy="disk" /> : null}
        <View style={s.coverShade} />
        <View style={s.headRow}>
          <Image source={sh.logoUrl} style={s.avatar} cachePolicy="disk" accessibilityLabel={t('discovery.shop.avatar', { name: sh.name })} />
          <View style={{ flex: 1 }}>
            <Text style={s.name} numberOfLines={2}>{sh.name}</Text>
            {!!sh.provinceName && <Text style={s.light}>{sh.provinceName}</Text>}
            {sh.onVacation && <Text style={s.light}>{sh.vacationUntil ? t('discovery.shop.vacationUntil', { date: formatDate(sh.vacationUntil) }) : t('discovery.shop.vacation')}</Text>}
          </View>
        </View>
        <View style={s.actions}>
          <Button
            title={p.isFollowing ? t('discovery.shop.following') : t('discovery.shop.follow')} variant={p.isFollowing ? 'outline' : 'primary'} style={s.actionBtn}
            loading={follow.isPending} onPress={() => { if (requireSignIn()) follow.mutate(!p.isFollowing); }} testID="shop-follow"
          />
          {chatOn && (
            <Button title={t('discovery.shop.chat')} variant="outline" style={s.actionBtn} testID="shop-chat"
              onPress={() => { if (requireSignIn()) router.push(`/chat/shop/${sh.id}` as never); }} />
          )}
        </View>
      </View>
      <View style={s.stats}>
        <View style={s.stat}><Text style={s.statValue}>{formatNumber(sh.followerCount)}</Text><Text style={s.statLabel}>{t('discovery.shop.followers')}</Text></View>
        <View style={s.stat}><Text style={s.statValue}>{formatNumber(sh.productCount)}</Text><Text style={s.statLabel}>{t('discovery.shop.products')}</Text></View>
        <View style={s.stat}>
          <Text style={s.statValue}>{sh.ratingCount > 0 ? `${sh.ratingAvg.toFixed(1)} ★` : '—'}</Text>
          <Text style={s.statLabel}>{sh.ratingCount > 0 ? t('discovery.common.reviewCount', { count: sh.ratingCount, n: formatNumber(sh.ratingCount) }) : t('discovery.common.noRating')}</Text>
        </View>
        <View style={s.stat}>
          <Text style={s.statValue}>{stats.data ? `${stats.data.responseRatePercent}%` : '—'}</Text>
          <Text style={s.statLabel}>{t('discovery.shop.chatResponse')}</Text>
        </View>
      </View>
      <Text style={s.joined}>
        {t('discovery.shop.joined', { date: formatDate(sh.joinedAt) })}{stats.data?.responseTime ? ` · ${t('discovery.shop.responseTime', { time: stats.data.responseTime })}` : ''}
      </Text>
      <View style={s.tabs} accessibilityRole="tablist">
        {TABS.map((key) => (
          <Pressable key={key} onPress={() => setTab(key)} style={[s.tab, tab === key && s.tabOn]} accessibilityRole="tab"
            accessibilityState={{ selected: tab === key }} testID={`shop-tab-${key}`}>
            <Text style={{ color: tab === key ? colors.primary : colors.text, fontWeight: tab === key ? '700' : '400' }}>{t(`discovery.shop.tabs.${key}`)}</Text>
          </Pressable>
        ))}
      </View>
    </View>
  );

  const homeTab = (
    <View style={{ paddingBottom: space.xl }}>
      {!!vouchers.data?.length && (
        <View style={s.block}>
          <View style={{ paddingHorizontal: space.md }}><SectionHeader title={t('discovery.shop.vouchers')} /></View>
          <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm, paddingHorizontal: space.md }}>
            {vouchers.data.map((v) => (
              <VoucherTicket key={v.voucher.id} v={v} width={280} claiming={claim.isPending && claim.variables === v.voucher.id}
                onClaim={() => { if (requireSignIn()) claim.mutate(v.voucher.id); }} />
            ))}
          </ScrollView>
        </View>
      )}
      {!!offers.data?.length && (
        <View style={[s.block, { paddingHorizontal: space.md }]}>
          <SectionHeader title={t('discovery.shop.offers')} />
          {offers.data.map((o) => (
            <View key={o.id} style={s.offer}>
              <Ionicons name="gift-outline" size={20} color={colors.primary} />
              <View style={{ flex: 1 }}>
                <Text style={{ color: colors.text, fontWeight: '600' }}>{o.name}</Text>
                <Text style={s.statLabel}>{t('discovery.shop.offerUntil', { text: o.text, date: formatDate(o.endAt) })}</Text>
              </View>
            </View>
          ))}
        </View>
      )}
      {home.isPending ? <ActivityIndicator color={colors.primary} style={{ margin: space.lg }} />
        : home.data && home.data.length > 0 ? home.data.map((b, i) => <HomeBlock key={i} b={b} />)
        : bestSellers.data && bestSellers.data.items.length > 0 ? (
          <View style={s.block}>
            <Text style={[ui.title, { marginHorizontal: space.md, marginBottom: space.sm }]}>{t('discovery.shop.featured')}</Text>
            <ProductStrip products={bestSellers.data.items} />
          </View>
        ) : null}
      <Button title={t('discovery.shop.allProducts')} variant="outline" onPress={() => setTab('products')} style={{ margin: space.md, minHeight: 48 }} testID="shop-all-products" />
    </View>
  );

  const introTab = (
    <View style={[s.block, { paddingHorizontal: space.md, paddingBottom: space.xl }]}>
      {p.introHtml ? <HtmlView html={p.introHtml} testID="shop-intro" />
        : <Text style={{ color: colors.text, lineHeight: 21, fontSize: 15 }}>{p.description || t('discovery.shop.noIntro')}</Text>}
      {!!p.footerImageUrl && <Image source={p.footerImageUrl} style={[s.banner, { marginTop: space.md, width: '100%' }]} contentFit="cover" />}
      {!!p.linkedShops?.length && (
        <View style={{ marginTop: space.lg }}>
          <SectionHeader title={t('discovery.shop.linked')} />
          {p.linkedShops.map((l) => (
            <Pressable key={l.id} style={s.linked} onPress={() => router.push(`/shop/${l.slug}`)} accessibilityRole="link" testID={`linked-shop-${l.slug}`}>
              <Image source={l.logoUrl} style={s.linkedLogo} cachePolicy="disk" />
              <Text style={{ flex: 1, color: colors.text, fontSize: 15 }}>{l.name}</Text>
              <Ionicons name="chevron-forward" size={18} color={colors.muted} />
            </Pressable>
          ))}
        </View>
      )}
    </View>
  );

  const productsBar = (
    <View style={{ backgroundColor: colors.surface }}>
      {p.categories.length > 0 && (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm, padding: space.sm }}>
          {[{ id: null, name: t('discovery.shop.allCategories'), productCount: sh.productCount }, ...p.categories].map((c) => {
            const on = categoryId === c.id;
            return (
              <Pressable key={c.id ?? 'all'} onPress={() => setCategoryId(c.id)} style={[s.chip, on && s.chipOn]} accessibilityRole="button"
                accessibilityState={{ selected: on }} testID={`shop-category-${c.id ?? 'all'}`}>
                <Text style={{ color: on ? colors.primary : colors.text }}>{c.name} ({formatNumber(c.productCount)})</Text>
              </Pressable>
            );
          })}
        </ScrollView>
      )}
      {/* In a shop category "Relevance" keeps the shop's own order */}
      <SortBar value={sort} onChange={setSort} />
    </View>
  );

  const summary = reviews.data?.pages[0]?.summary;
  const reviewChip = (label: string, on: boolean, next: ReviewFilter, testID: string) => (
    <Pressable key={testID} onPress={() => setReviewFilter(next)} style={[s.chip, on && s.chipOn]} accessibilityRole="button"
      accessibilityState={{ selected: on }} testID={testID}>
      <Text style={{ color: on ? colors.primary : colors.text }}>{label}</Text>
    </Pressable>
  );
  const reviewsTab = (
    <View style={{ paddingBottom: space.xl }}>
      {summary && (
        <View style={[s.block, { paddingHorizontal: space.md }]}>
          <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.md }}>
            <Text style={s.avg}>{summary.average.toFixed(1)}</Text>
            <View>
              <Stars value={summary.average} size={18} />
              <Text style={s.statLabel}>{t('discovery.common.reviewCount', { count: summary.total, n: formatNumber(summary.total) })}</Text>
            </View>
          </View>
          <View style={[s.chipWrap, { marginTop: space.md }]}>
            {reviewChip(t('discovery.reviews.all'), !reviewFilter.rating && !reviewFilter.withMedia, {}, 'shop-review-filter-all')}
            {reviewChip(t('discovery.reviews.withMedia', { count: formatNumber(summary.withMedia) }), !!reviewFilter.withMedia,
              { ...reviewFilter, withMedia: !reviewFilter.withMedia }, 'shop-review-filter-media')}
            {[5, 4, 3, 2, 1].map((n) => reviewChip(t('discovery.reviews.byStar', { star: n, count: formatNumber(summary.byStar[String(n)] ?? 0) }), reviewFilter.rating === n,
              { ...reviewFilter, rating: reviewFilter.rating === n ? undefined : n }, `shop-review-filter-${n}`))}
          </View>
        </View>
      )}
      {reviews.isPending ? <Loading /> : reviews.isError ? <ErrorView error={reviews.error} onRetry={() => void reviews.refetch()} />
        : (reviews.data.pages[0]?.reviews.totalCount ?? 0) === 0 ? <Empty text={t('discovery.reviews.empty')} />
        : reviews.data.pages.flatMap((pg) => pg.reviews.items).map((x) => (
          <View key={x.review.id}>
            <Pressable onPress={() => router.push(`/product/${x.productId}`)} style={s.reviewProduct} accessibilityRole="link">
              <Text style={s.statLabel} numberOfLines={1}>{x.productName} ›</Text>
            </Pressable>
            <ReviewItem r={x.review} onPhoto={(urls, index) => setViewer({ urls, index })} />
          </View>
        ))}
      {reviews.hasNextPage && (
        <Button title={t('discovery.shop.more')} variant="outline" loading={reviews.isFetchingNextPage} onPress={() => void reviews.fetchNextPage()}
          style={{ margin: space.md, minHeight: 48 }} testID="shop-reviews-more" />
      )}
    </View>
  );

  const items = tab === 'products' ? products.data?.pages.flatMap((x) => x.items) ?? [] : [];

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: sh.name }} />
      {page.isError && <OfflineStrip />}
      <FlashList
        key={tab}
        data={items}
        numColumns={2}
        keyExtractor={(x) => x.id}
        renderItem={({ item }) => <View style={{ flex: 1, padding: space.xs }}><Tile p={item} /></View>}
        ListHeaderComponent={
          <View>
            {header}
            {tab === 'home' && homeTab}
            {tab === 'reviews' && reviewsTab}
            {tab === 'intro' && introTab}
            {tab === 'products' && productsBar}
          </View>
        }
        ListEmptyComponent={tab !== 'products' ? null
          : products.isPending ? <Loading />
          : products.isError ? <ErrorView error={products.error} onRetry={() => void products.refetch()} />
          : <Empty text={t('discovery.shop.emptyCategory')} />}
        ListFooterComponent={products.isFetchingNextPage ? <ActivityIndicator color={colors.primary} style={{ margin: space.lg }} /> : null}
        onEndReached={() => { if (tab === 'products' && products.hasNextPage && !products.isFetchingNextPage) void products.fetchNextPage(); }}
        onEndReachedThreshold={0.6}
        refreshing={page.isRefetching}
        onRefresh={() => {
          void page.refetch(); void stats.refetch();
          if (tab === 'products') void products.refetch(); else if (tab === 'reviews') void reviews.refetch(); else { void home.refetch(); void vouchers.refetch(); }
        }}
        contentContainerStyle={{ paddingBottom: space.xl }}
      />
      {viewer && <PhotoViewer urls={viewer.urls} start={viewer.index} onClose={() => setViewer(null)} />}
    </View>
  );
}

const s = StyleSheet.create({
  cover: { backgroundColor: colors.primaryDark, padding: space.md, paddingTop: space.lg, overflow: 'hidden' },
  coverShade: { position: 'absolute', top: 0, left: 0, right: 0, bottom: 0, backgroundColor: 'rgba(0,0,0,0.35)' },
  headRow: { flexDirection: 'row', alignItems: 'center', gap: space.md },
  avatar: { width: 64, height: 64, borderRadius: 32, backgroundColor: colors.surface, borderWidth: 2, borderColor: '#fff' },
  name: { color: '#fff', fontSize: 18, fontWeight: '700' },
  light: { color: '#fff', fontSize: 13, marginTop: 2 },
  actions: { flexDirection: 'row', gap: space.md, marginTop: space.md },
  actionBtn: { flex: 1, minHeight: 48 },
  stats: { flexDirection: 'row', backgroundColor: colors.surface, paddingVertical: space.md },
  stat: { flex: 1, alignItems: 'center' },
  statValue: { fontSize: 16, fontWeight: '700', color: colors.text },
  statLabel: { fontSize: 12, color: colors.muted, textAlign: 'center' },
  joined: { backgroundColor: colors.surface, color: colors.muted, fontSize: 12, textAlign: 'center', paddingBottom: space.sm },
  tabs: { flexDirection: 'row', backgroundColor: colors.surface, borderTopWidth: 1, borderBottomWidth: 1, borderColor: colors.border, marginBottom: space.sm },
  tab: { flex: 1, minHeight: 48, alignItems: 'center', justifyContent: 'center', borderBottomWidth: 2, borderBottomColor: 'transparent' },
  tabOn: { borderBottomColor: colors.primary },
  block: { backgroundColor: colors.surface, paddingVertical: space.md, marginBottom: space.sm },
  banner: { width: 340, height: 140, backgroundColor: colors.bg },
  offer: { flexDirection: 'row', alignItems: 'center', gap: space.sm, minHeight: 48, paddingVertical: 4 },
  chip: { borderWidth: 1, borderColor: colors.border, borderRadius: 20, paddingHorizontal: space.md, minHeight: 40, justifyContent: 'center' },
  chipOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  chipWrap: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm },
  avg: { fontSize: 36, fontWeight: '700', color: colors.primary },
  reviewProduct: { backgroundColor: colors.surface, paddingHorizontal: space.md, paddingTop: space.sm, minHeight: 32 },
  linked: { flexDirection: 'row', alignItems: 'center', gap: space.md, minHeight: 56 },
  linkedLogo: { width: 40, height: 40, borderRadius: 20, backgroundColor: colors.bg },
});
