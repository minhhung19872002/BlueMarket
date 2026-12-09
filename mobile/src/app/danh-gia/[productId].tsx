import { useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, useLocalSearchParams } from 'expo-router';
import { FlashList } from '@shopify/flash-list';
import { useInfiniteQuery } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { formatNumber } from '@/lib/format';
import { Empty, ErrorView, Loading } from '@/components/ui';
import { discovery, type ReviewFilter } from '@/features/discovery/api';
import { Stars } from '@/features/discovery/components';
import { PhotoViewer } from '@/features/discovery/PhotoViewer';
import { ReviewItem } from '@/features/discovery/ReviewItem';
import { useTranslation } from '@/i18n';

// M32 / UC31: every review of a product — filter by stars and "Có hình ảnh", masked names (server), photos zoomable, shop replies
export default function ReviewsScreen() {
  const { t } = useTranslation();
  const { productId } = useLocalSearchParams<{ productId: string }>();
  const [filter, setFilter] = useState<ReviewFilter>({});
  const [viewer, setViewer] = useState<{ urls: string[]; index: number } | null>(null);
  const list = useInfiniteQuery({
    queryKey: ['reviews', productId, filter],
    queryFn: ({ pageParam }) => discovery.reviews(productId, filter, pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.reviews.page * last.reviews.pageSize < last.reviews.totalCount ? last.reviews.page + 1 : undefined),
  });
  const summary = list.data?.pages[0]?.summary;
  const reviews = list.data?.pages.flatMap((p) => p.reviews.items) ?? [];

  const chip = (label: string, on: boolean, next: ReviewFilter, testID: string) => (
    <Pressable key={testID} onPress={() => setFilter(next)} style={[s.chip, on && s.chipOn]} accessibilityRole="button" accessibilityState={{ selected: on }} testID={testID}>
      <Text style={{ color: on ? colors.primary : colors.text }}>{label}</Text>
    </Pressable>
  );

  const header = summary ? (
    <View style={s.head}>
      <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.md }}>
        <Text style={s.avg}>{summary.average.toFixed(1)}</Text>
        <View>
          <Stars value={summary.average} size={18} />
          <Text style={s.meta}>{t('discovery.common.reviewCount', { count: summary.total, n: formatNumber(summary.total) })}</Text>
        </View>
      </View>
      <View style={s.chips}>
        {chip(t('discovery.reviews.all'), !filter.rating && !filter.withMedia, {}, 'review-filter-all')}
        {chip(t('discovery.reviews.withMedia', { count: formatNumber(summary.withMedia) }), !!filter.withMedia, { ...filter, withMedia: !filter.withMedia }, 'review-filter-media')}
        {[5, 4, 3, 2, 1].map((n) => chip(t('discovery.reviews.byStar', { star: n, count: formatNumber(summary.byStar[String(n)] ?? 0) }), filter.rating === n,
          { ...filter, rating: filter.rating === n ? undefined : n }, `review-filter-${n}`))}
      </View>
    </View>
  ) : null;

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('discovery.reviews.title') }} />
      {list.isPending ? <Loading /> : list.isError && reviews.length === 0 ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <FlashList
          data={reviews}
          keyExtractor={(r) => r.id}
          renderItem={({ item }) => <ReviewItem r={item} onPhoto={(urls, index) => setViewer({ urls, index })} />}
          ListHeaderComponent={header}
          ListEmptyComponent={<Empty text={t('discovery.reviews.empty')} />}
          ListFooterComponent={list.isFetchingNextPage ? <ActivityIndicator color={colors.primary} style={{ margin: space.lg }} /> : null}
          onEndReached={() => { if (list.hasNextPage && !list.isFetchingNextPage) void list.fetchNextPage(); }}
          onEndReachedThreshold={0.6}
          refreshing={list.isRefetching && !list.isFetchingNextPage}
          onRefresh={() => void list.refetch()}
        />
      )}
      {viewer && <PhotoViewer urls={viewer.urls} start={viewer.index} onClose={() => setViewer(null)} />}
    </View>
  );
}

const s = StyleSheet.create({
  head: { backgroundColor: colors.surface, padding: space.md, marginBottom: space.sm },
  avg: { fontSize: 36, fontWeight: '700', color: colors.primary },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm, marginTop: space.md },
  chip: { borderWidth: 1, borderColor: colors.border, borderRadius: 20, paddingHorizontal: space.md, minHeight: 44, justifyContent: 'center' },
  chipOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  meta: { color: colors.muted, fontSize: 12, marginTop: 4 },
});
