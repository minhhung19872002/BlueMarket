import { useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, Text, View } from 'react-native';
import { Image } from 'expo-image';
import { Stack, useLocalSearchParams } from 'expo-router';
import { FlashList } from '@shopify/flash-list';
import { useInfiniteQuery } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { formatDate, formatNumber } from '@/lib/format';
import { Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { discovery, type Review, type ReviewFilter } from '@/features/discovery/api';
import { Stars } from '@/features/discovery/components';
import { PhotoViewer } from '@/features/discovery/PhotoViewer';

function ReviewItem({ r, onPhoto }: { r: Review; onPhoto: (urls: string[], index: number) => void }) {
  const photos = r.media.filter((m) => m.type === 'Image').map((m) => m.url);
  return (
    <View style={s.review} testID={`review-${r.id}`}>
      <View style={s.who}>
        <View style={s.avatar}><Text style={{ color: '#fff', fontWeight: '700' }}>{r.reviewerName.charAt(0).toUpperCase() || '?'}</Text></View>
        <View style={{ flex: 1 }}>
          <Text style={{ color: colors.text, fontWeight: '600' }}>{r.reviewerName}</Text>
          <Stars value={r.rating} />
        </View>
      </View>
      <Text style={s.meta}>{formatDate(r.createdAt)}{r.variant ? ` · Phân loại: ${r.variant}` : ''}{r.edited ? ' · Đã sửa' : ''}</Text>
      {r.tags.length > 0 && <Text style={s.tags}>{r.tags.join(' · ')}</Text>}
      {!!r.content && <Text style={s.content}>{r.content}</Text>}
      {photos.length > 0 && (
        <View style={s.photos}>
          {photos.map((u, i) => (
            <Pressable key={`${i}-${u}`} onPress={() => onPhoto(photos, i)} accessibilityRole="imagebutton" accessibilityLabel={`Xem ảnh ${i + 1} phóng to`}>
              <Image source={u} style={s.photo} contentFit="cover" cachePolicy="disk" />
            </Pressable>
          ))}
        </View>
      )}
      {!!r.sellerReply && (
        <View style={s.reply}>
          <Text style={{ fontWeight: '600', color: colors.text }}>Phản hồi của shop</Text>
          <Text style={{ color: colors.text, marginTop: 2 }}>{r.sellerReply}</Text>
        </View>
      )}
    </View>
  );
}

// M32 / UC31: every review of a product — filter by stars and "Có hình ảnh", masked names (server), photos zoomable, shop replies
export default function ReviewsScreen() {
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
          <Text style={s.meta}>{formatNumber(summary.total)} đánh giá</Text>
        </View>
      </View>
      <View style={s.chips}>
        {chip('Tất cả', !filter.rating && !filter.withMedia, {}, 'review-filter-all')}
        {chip(`Có hình ảnh (${formatNumber(summary.withMedia)})`, !!filter.withMedia, { ...filter, withMedia: !filter.withMedia }, 'review-filter-media')}
        {[5, 4, 3, 2, 1].map((n) => chip(`${n} sao (${formatNumber(summary.byStar[String(n)] ?? 0)})`, filter.rating === n,
          { ...filter, rating: filter.rating === n ? undefined : n }, `review-filter-${n}`))}
      </View>
    </View>
  ) : null;

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: 'Đánh giá sản phẩm' }} />
      {list.isPending ? <Loading /> : list.isError && reviews.length === 0 ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <FlashList
          data={reviews}
          keyExtractor={(r) => r.id}
          renderItem={({ item }) => <ReviewItem r={item} onPhoto={(urls, index) => setViewer({ urls, index })} />}
          ListHeaderComponent={header}
          ListEmptyComponent={<Empty text="Chưa có đánh giá phù hợp." />}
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
  review: { backgroundColor: colors.surface, padding: space.md, marginBottom: 1 },
  who: { flexDirection: 'row', alignItems: 'center', gap: space.sm },
  avatar: { width: 36, height: 36, borderRadius: 18, backgroundColor: colors.muted, alignItems: 'center', justifyContent: 'center' },
  meta: { color: colors.muted, fontSize: 12, marginTop: 4 },
  tags: { color: colors.success, fontSize: 13, marginTop: 4 },
  content: { color: colors.text, fontSize: 15, lineHeight: 21, marginTop: space.sm },
  photos: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm, marginTop: space.sm },
  photo: { width: 80, height: 80, borderRadius: 4, backgroundColor: colors.bg },
  reply: { backgroundColor: colors.bg, padding: space.sm, borderRadius: 4, marginTop: space.sm },
});
