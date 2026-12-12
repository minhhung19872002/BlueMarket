import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Dimensions, FlatList, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Image } from '@/components/AppImage';
import { router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { account, catalog } from '@/lib/endpoints';
import { useAuth } from '@/lib/auth';
import { useAppConfig, useFeature, type HomeBlock } from '@/lib/appConfig';
import { colors, space } from '@/lib/theme';
import { formatDate, formatPrice, routeFor } from '@/lib/format';
import { ProductGrid } from '@/components/ProductGrid';
import { ErrorView, Loading, styles as ui } from '@/components/ui';
import { discovery, nextPage, type PublicBanner } from '@/features/discovery/api';
import { bannerPostSlides } from '@/features/discovery/bannerPosts';
import { OfflineStrip, ProductStrip, SectionHeader, VoucherTicket } from '@/features/discovery/components';
import { countdown, useClaimVoucher, useNow, useRequireSignIn } from '@/features/discovery/hooks';
import { useTranslation } from '@/i18n';
import PasswordExpiryBanner from '@/features/account/PasswordExpiryBanner';

const WIDTH = Dimensions.get('window').width;
const DEFAULT_BLOCKS: HomeBlock[] = ['banners', 'gift', 'categories', 'flash-sale', 'vouchers', 'featured', 'posts', 'recommendations'];

/** UC38: auto-advancing banner slider; a tap opens the article / product / landing page it links to. `titled`: the title on the image (banner posts) */
function BannerSlider({ banners, titled = false, testPrefix = 'banner' }: { banners: PublicBanner[]; titled?: boolean; testPrefix?: string }) {
  const ref = useRef<FlatList<PublicBanner>>(null);
  const [index, setIndex] = useState(0);
  useEffect(() => {
    if (banners.length < 2) return;
    const t = setInterval(() => {
      setIndex((i) => {
        const next = (i + 1) % banners.length;
        ref.current?.scrollToIndex({ index: next, animated: true });
        return next;
      });
    }, 4000);
    return () => clearInterval(t);
  }, [banners.length]);
  return (
    <View>
      <FlatList
        ref={ref} horizontal pagingEnabled showsHorizontalScrollIndicator={false} data={banners} keyExtractor={(b) => b.id}
        getItemLayout={(_, i) => ({ length: WIDTH, offset: WIDTH * i, index: i })}
        onMomentumScrollEnd={(e) => setIndex(Math.round(e.nativeEvent.contentOffset.x / WIDTH))}
        renderItem={({ item }) => {
          const to = routeFor(item.link);
          return (
            <Pressable disabled={!to} onPress={() => to && router.push(to as never)} accessibilityRole={to ? 'link' : 'image'} accessibilityLabel={item.title}
              testID={`${testPrefix}-${item.id}`}>
              <Image source={item.imageUrl || null} style={[s.banner, titled && s.bannerPost]} contentFit="cover" cachePolicy="disk" />
              {titled && <Text numberOfLines={2} style={s.bannerTitle}>{item.title}</Text>}
            </Pressable>
          );
        }}
      />
      {banners.length > 1 && (
        <View style={s.dots}>{banners.map((b, i) => <View key={b.id} style={[s.dot, i === index && s.dotOn]} />)}</View>
      )}
    </View>
  );
}

// M20 / UC28, UC30, UC35, UC37, UC38, UC59: search bar, then the blocks in the order of the app config (GET /api/app/config → homeBlocks)
export default function Home() {
  const { t } = useTranslation();
  const [q, setQ] = useState('');
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const requireSignIn = useRequireSignIn();
  const config = useAppConfig();
  const imageSearch = useFeature('image-search');
  const qrScan = useFeature('qr-scan');
  const flashOn = useFeature('flash-sale');
  const blocks = (config.data?.homeBlocks?.length ? config.data.homeBlocks : DEFAULT_BLOCKS) as HomeBlock[];
  const has = (b: HomeBlock) => blocks.includes(b);

  // 'home…' keys are kept on the phone for weak networks (root layout persister)
  const banners = useQuery({ queryKey: ['home', 'banners'], queryFn: discovery.banners, enabled: has('banners') });
  // UC38: bài viết banner, under the marketing banners
  const bannerPosts = useQuery({ queryKey: ['home', 'banner-posts'], queryFn: discovery.bannerPosts, enabled: has('banners') });
  const gift = useQuery({ queryKey: ['gift-vouchers'], queryFn: account.giftVouchers, enabled: signedIn && has('gift') });
  const top = useQuery({ queryKey: ['home', 'top-categories'], queryFn: catalog.topCategories, enabled: has('categories') });
  const flash = useQuery({ queryKey: ['home', 'flash-sale'], queryFn: () => discovery.flashSale(), enabled: flashOn && has('flash-sale'), refetchInterval: 60_000 });
  const vouchers = useQuery({ queryKey: ['home', 'vouchers'], queryFn: discovery.platformVouchers, enabled: has('vouchers') });
  const featured = useQuery({ queryKey: ['home', 'featured'], queryFn: catalog.featured, enabled: has('featured') });
  const posts = useQuery({ queryKey: ['home', 'posts'], queryFn: discovery.featuredPosts, enabled: has('posts') });
  const hot = useQuery({ queryKey: ['hot-keywords'], queryFn: catalog.hotKeywords });
  const feed = useInfiniteQuery({
    queryKey: ['home', 'recommendations'],
    queryFn: ({ pageParam }) => catalog.recommendations(pageParam),
    initialPageParam: 1,
    getNextPageParam: nextPage,
    enabled: has('recommendations'),
  });
  const claim = useClaimVoucher(['home', 'vouchers']);
  const offset = useMemo(() => (flash.data ? new Date(flash.data.serverTime).getTime() - Date.now() : 0), [flash.data]);
  const now = useNow(1000, offset);

  // Cached data on screen while the network fails → the "dữ liệu đã lưu" strip (spec 5)
  const all = [banners, bannerPosts, top, flash, vouchers, featured, posts, feed];
  const offline = all.some((x) => x.isError && x.data !== undefined);
  const search = (keyword: string) => keyword.trim() && router.push({ pathname: '/tim-kiem', params: { q: keyword.trim() } });
  const refresh = () => { all.forEach((x) => void x.refetch()); if (signedIn) void gift.refetch(); void hot.refetch(); };

  const render: Record<HomeBlock, () => ReactNode> = {
    banners: () => {
      const postSlides = bannerPostSlides(bannerPosts.data?.items ?? []);
      if (!banners.data?.main.length && !postSlides.length) return null;
      return (
        <View key="banners">
          {!!banners.data?.main.length && <BannerSlider banners={banners.data.main} />}
          {postSlides.length > 0 && (
            <View style={{ marginTop: space.sm }} accessibilityLabel={t('discovery.home.bannerPosts')} testID="home-banner-posts">
              <BannerSlider banners={postSlides} titled testPrefix="home-banner-post" />
            </View>
          )}
        </View>
      );
    },

    gift: () => {
      const g = gift.data;
      if (!signedIn || !g || g.usableCount === 0) return null;
      const expiry = g.items.filter((x) => x.usable).map((x) => x.expiresAt).sort()[0];
      return (
        <Pressable key="gift" style={s.gift} onPress={() => router.push('/kho-voucher')} accessibilityRole="button" testID="home-gift-card">
          <Ionicons name="gift" size={32} color="#fff" />
          <View style={{ flex: 1 }}>
            <Text style={s.giftTitle}>{t('discovery.home.giftTitle')}</Text>
            <Text style={s.giftBalance}>{formatPrice(g.usableBalance)}</Text>
            <Text style={s.giftMeta}>{t('discovery.home.giftCount', { count: g.usableCount })}{expiry ? ` · ${t('discovery.home.giftExpiry', { date: formatDate(expiry) })}` : ''}</Text>
          </View>
          <View style={s.giftBtn}><Text style={{ color: colors.primary, fontWeight: '700' }}>{t('discovery.home.useNow')}</Text></View>
        </Pressable>
      );
    },

    categories: () => (top.data?.length ? (
      <View key="categories" style={s.section}>
        <SectionHeader title={t('discovery.home.categories')} onMore={() => router.push('/danh-muc')} moreTestID="home-categories-more" />
        <ScrollView horizontal showsHorizontalScrollIndicator={false}>
          {/* Two rows of icons scrolled together */}
          <View style={{ gap: space.md }}>
            {[0, 1].map((row) => (
              <View key={row} style={{ flexDirection: 'row', gap: space.md }}>
                {top.data.filter((_, i) => i % 2 === row).map((tc) => (
                  <Pressable key={tc.category.id} style={s.cat} onPress={() => router.push(`/danh-muc/${tc.category.slug}`)} accessibilityRole="button"
                    testID={`home-category-${tc.category.slug}`}>
                    <Image source={tc.product.imageUrl} style={s.catImg} cachePolicy="disk" />
                    <Text numberOfLines={2} style={s.catName}>{tc.category.name}</Text>
                  </Pressable>
                ))}
              </View>
            ))}
          </View>
        </ScrollView>
      </View>
    ) : null),

    'flash-sale': () => {
      const f = flash.data;
      if (!flashOn || !f?.slot || f.items.length === 0) return null;
      const running = new Date(f.slot.startAt).getTime() <= now;
      return (
        <View key="flash-sale" style={s.section}>
          <SectionHeader
            title={t('discovery.home.flashSale')} onMore={() => router.push('/flash-sale')} moreTestID="home-flash-more"
            right={<Text style={s.clock}>{running ? countdown(f.slot.endAt, now) : t('discovery.home.startsIn', { time: countdown(f.slot.startAt, now) })}</Text>}
          />
          <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm }}>
            {f.items.slice(0, 12).map((i) => (
              <Pressable key={i.itemId} style={s.flashItem} onPress={() => router.push(`/product/${i.productId}`)} accessibilityLabel={i.name} testID={`home-flash-${i.itemId}`}>
                <Image source={i.imageUrl} style={s.flashImg} cachePolicy="disk" />
                {i.discountPercent > 0 && <Text style={s.off}>-{i.discountPercent}%</Text>}
                <Text style={[ui.price, { textAlign: 'center' }]}>{formatPrice(i.flashPrice)}</Text>
                <View style={s.barTrack}>
                  <View style={[s.barFill, { width: `${Math.min(100, i.soldPercent)}%` }]} />
                  <Text style={s.barText}>{running ? (i.soldPercent >= 100 ? t('discovery.home.soldOut') : t('discovery.common.soldPercent', { percent: i.soldPercent })) : t('discovery.home.comingSoon')}</Text>
                </View>
              </Pressable>
            ))}
          </ScrollView>
        </View>
      );
    },

    vouchers: () => (vouchers.data?.length ? (
      <View key="vouchers" style={s.section}>
        <SectionHeader title={t('discovery.home.vouchers')} onMore={() => router.push('/trung-tam-voucher' as never)} moreTestID="home-vouchers-more" />
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm }}>
          {vouchers.data.slice(0, 6).map((v) => (
            <VoucherTicket key={v.voucher.id} v={v} width={280} claiming={claim.isPending && claim.variables === v.voucher.id}
              onClaim={() => { if (requireSignIn()) claim.mutate(v.voucher.id); }} />
          ))}
        </ScrollView>
      </View>
    ) : null),

    featured: () => (featured.data?.length ? (
      <View key="featured" style={[s.section, { paddingHorizontal: 0 }]}>
        <View style={{ paddingHorizontal: space.md }}><SectionHeader title={t('discovery.home.featured')} /></View>
        <ProductStrip products={featured.data} testID="home-featured" />
      </View>
    ) : null),

    posts: () => (posts.data?.items.length ? (
      <View key="posts" style={s.section}>
        <SectionHeader title={t('discovery.home.posts')} onMore={() => router.push('/tin-tuc' as never)} moreTestID="home-posts-more" />
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm }}>
          {posts.data.items.map((p) => (
            <Pressable key={p.id} style={s.post} onPress={() => router.push(`/tin-tuc/${p.slug}` as never)} accessibilityRole="link" testID={`home-post-${p.slug}`}>
              <Image source={p.coverUrl} style={s.postImg} contentFit="cover" cachePolicy="disk" />
              <Text numberOfLines={2} style={s.postTitle}>{p.title}</Text>
              {!!p.publishedAt && <Text style={s.postMeta}>{formatDate(p.publishedAt)}</Text>}
            </Pressable>
          ))}
        </ScrollView>
      </View>
    ) : null),

    recommendations: () => (feed.data?.pages[0]?.items.length ? <Text key="recommendations" style={[ui.title, { margin: space.md }]}>{t('discovery.home.recommendations')}</Text> : null),
  };

  // "Gợi ý hôm nay" is the grid itself: its title goes last in the header whatever its place in the list
  const ordered = blocks.filter((b): b is HomeBlock => b in render && b !== 'recommendations');

  const header = (
    <View>
      <View style={s.bar}>
        <View style={s.searchBox}>
          <Ionicons name="search" size={18} color={colors.muted} />
          <TextInput
            style={s.input} placeholder={t('discovery.home.searchPlaceholder')} value={q} onChangeText={setQ} returnKeyType="search"
            onSubmitEditing={() => search(q)} accessibilityLabel={t('discovery.home.searchA11y')} testID="home-search"
          />
          {imageSearch && (
            <Pressable onPress={() => router.push('/tim-kiem-anh')} style={s.iconBtn} accessibilityLabel={t('discovery.home.imageSearchA11y')} testID="home-image-search">
              <Ionicons name="camera-outline" size={22} color={colors.muted} />
            </Pressable>
          )}
        </View>
        {qrScan && (
          <Pressable onPress={() => router.push('/quet-qr')} style={s.iconBtn} accessibilityLabel={t('discovery.home.qrA11y')} testID="home-qr">
            <Ionicons name="qr-code-outline" size={24} color="#fff" />
          </Pressable>
        )}
      </View>
      {!!hot.data?.length && (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.chips}>
          {hot.data.slice(0, 10).map((k) => (
            <Pressable key={k} style={s.chip} onPress={() => search(k)} accessibilityRole="button"><Text style={s.chipText}>{k}</Text></Pressable>
          ))}
        </ScrollView>
      )}
      {ordered.map((b) => render[b]())}
      {has('recommendations') && render.recommendations()}
    </View>
  );

  const products = has('recommendations') ? feed.data?.pages.flatMap((p) => p.items) ?? [] : [];
  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: colors.bg }} edges={['top']}>
      {offline && <OfflineStrip />}
      {/* ATTT 1.3c (Phase 17 item 34) */}
      <PasswordExpiryBanner />
      {has('recommendations') && !feed.data && feed.isError ? <ErrorView error={feed.error} onRetry={() => void feed.refetch()} /> : (
        <ProductGrid
          products={products}
          header={header}
          footer={has('recommendations') && (feed.isPending || feed.isFetchingNextPage) ? <Loading /> : null}
          onEndReached={() => { if (feed.hasNextPage && !feed.isFetchingNextPage) void feed.fetchNextPage(); }}
          refreshing={feed.isRefetching && !feed.isFetchingNextPage}
          onRefresh={refresh}
        />
      )}
    </SafeAreaView>
  );
}

const s = StyleSheet.create({
  bar: { flexDirection: 'row', alignItems: 'center', gap: space.sm, backgroundColor: colors.primary, padding: space.sm },
  searchBox: { flex: 1, flexDirection: 'row', alignItems: 'center', gap: space.xs, backgroundColor: '#fff', borderRadius: 4, paddingLeft: space.sm, minHeight: 48 },
  input: { flex: 1, fontSize: 16, color: colors.text, minHeight: 44 },
  iconBtn: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  chips: { gap: space.sm, padding: space.sm, backgroundColor: colors.primary },
  chip: { backgroundColor: 'rgba(255,255,255,0.2)', borderRadius: 16, paddingHorizontal: 12, minHeight: 32, justifyContent: 'center' },
  chipText: { color: '#fff', fontSize: 13 },
  banner: { width: WIDTH, height: WIDTH * 0.42, backgroundColor: colors.border },
  bannerPost: { backgroundColor: colors.primaryDark },
  bannerTitle: { position: 'absolute', left: 0, right: 0, bottom: 0, paddingHorizontal: space.md, paddingTop: space.sm, paddingBottom: space.lg,
    color: '#fff', fontSize: 15, fontWeight: '700', backgroundColor: 'rgba(0,0,0,0.45)' },
  dots: { position: 'absolute', bottom: 6, left: 0, right: 0, flexDirection: 'row', justifyContent: 'center', gap: 4 },
  dot: { width: 6, height: 6, borderRadius: 3, backgroundColor: 'rgba(255,255,255,0.6)' },
  dotOn: { backgroundColor: '#fff', width: 14 },
  gift: { flexDirection: 'row', alignItems: 'center', gap: space.md, backgroundColor: colors.primaryDark, margin: space.sm, padding: space.md, borderRadius: 8 },
  giftTitle: { color: '#fff', fontSize: 14 },
  giftBalance: { color: '#fff', fontSize: 22, fontWeight: '700' },
  giftMeta: { color: '#FFE1D6', fontSize: 12 },
  giftBtn: { backgroundColor: '#fff', borderRadius: 4, minHeight: 48, paddingHorizontal: space.md, justifyContent: 'center' },
  section: { backgroundColor: colors.surface, padding: space.md, marginTop: space.sm },
  cat: { width: 76, alignItems: 'center', minHeight: 48 },
  catImg: { width: 56, height: 56, borderRadius: 28, backgroundColor: colors.bg },
  catName: { fontSize: 12, color: colors.text, textAlign: 'center', marginTop: 4 },
  clock: { fontVariant: ['tabular-nums'], fontWeight: '700', color: '#fff', backgroundColor: colors.text, paddingHorizontal: 6, borderRadius: 3, overflow: 'hidden' },
  flashItem: { width: 116, gap: 4 },
  flashImg: { width: 116, height: 116, borderRadius: 4, backgroundColor: colors.bg },
  off: { position: 'absolute', top: 0, right: 0, backgroundColor: '#F5A623', color: '#fff', fontSize: 11, fontWeight: '700', paddingHorizontal: 4 },
  barTrack: { height: 16, borderRadius: 8, backgroundColor: '#F7C6B8', overflow: 'hidden', justifyContent: 'center' },
  barFill: { position: 'absolute', left: 0, top: 0, bottom: 0, backgroundColor: colors.primary },
  barText: { color: '#fff', fontSize: 10, fontWeight: '700', textAlign: 'center' },
  post: { width: 220 },
  postImg: { width: 220, height: 124, borderRadius: 4, backgroundColor: colors.bg },
  postTitle: { color: colors.text, fontSize: 14, marginTop: 4, minHeight: 36 },
  postMeta: { color: colors.muted, fontSize: 12 },
});
