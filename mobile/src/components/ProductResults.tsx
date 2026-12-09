import { useState, type ReactElement } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { FlashList } from '@shopify/flash-list';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useInfiniteQuery } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { formatNumber } from '@/lib/format';
import { Empty, ErrorView } from '@/components/ui';
import { FilterSheet, countFilters, type SearchFilters } from '@/components/FilterSheet';
import { discovery, nextPage } from '@/features/discovery/api';
import { OfflineStrip, ProductRow, SortBar, Tile } from '@/features/discovery/components';
import type { ProductCard, ProductSort } from '@web/types';

type Layout = 'grid' | 'list';

function Skeleton() {
  return (
    <View style={s.skeletonWrap} accessibilityLabel="Đang tải">
      {[0, 1, 2, 3].map((i) => <View key={i} style={s.skeleton} />)}
    </View>
  );
}

/**
 * M23: products of a search or a category — sort bar (Liên quan · Mới nhất · Bán chạy · Giá ↑ · Giá ↓), filter sheet,
 * grid / list switch and infinite scroll on FlashList.
 */
export function ProductResults({ q, categoryId, header, emptyText = 'Không tìm thấy sản phẩm phù hợp.', testID = 'product-results' }: {
  q?: string; categoryId?: string; header?: ReactElement | null; emptyText?: string; testID?: string;
}) {
  const [sort, setSort] = useState<ProductSort>('Relevance');
  const [filters, setFilters] = useState<SearchFilters>({});
  const [layout, setLayout] = useState<Layout>('grid');
  const [sheet, setSheet] = useState(false);

  const list = useInfiniteQuery({
    queryKey: ['search', q ?? '', categoryId ?? '', sort, filters],
    queryFn: ({ pageParam }) => discovery.search({ q, categoryId, sort, page: pageParam, ...filters }),
    initialPageParam: 1,
    getNextPageParam: nextPage,
  });
  const products: ProductCard[] = list.data?.pages.flatMap((p) => p.items) ?? [];
  const total = list.data?.pages[0]?.totalCount;
  const facets = list.data?.pages[0]?.facets;
  const active = countFilters(filters);

  const bar = (
    <View style={s.bar}>
      <View style={{ flex: 1 }}><SortBar value={sort} onChange={setSort} /></View>
      <Pressable onPress={() => setSheet(true)} style={s.iconBtn} accessibilityRole="button"
        accessibilityLabel={active ? `Bộ lọc, đang dùng ${active}` : 'Bộ lọc'} testID="open-filter">
        <Ionicons name="filter" size={22} color={active ? colors.primary : colors.text} />
        <Text style={[s.iconText, active > 0 && { color: colors.primary }]}>Lọc{active ? ` (${active})` : ''}</Text>
      </Pressable>
      <Pressable onPress={() => setLayout((l) => (l === 'grid' ? 'list' : 'grid'))} style={s.iconBtn} accessibilityRole="button"
        accessibilityLabel={layout === 'grid' ? 'Xem dạng danh sách' : 'Xem dạng lưới'} testID="toggle-layout">
        <Ionicons name={layout === 'grid' ? 'list' : 'grid'} size={22} color={colors.text} />
      </Pressable>
    </View>
  );

  const listHeader = (
    <View>
      {header}
      {total !== undefined && <Text style={s.total}>{formatNumber(total)} sản phẩm</Text>}
    </View>
  );

  return (
    <View style={{ flex: 1 }} testID={testID}>
      {list.isError && products.length > 0 && <OfflineStrip />}
      {bar}
      {list.isPending ? <>{header}<Skeleton /></>
        : list.isError && products.length === 0 ? <ErrorView error={list.error} onRetry={() => void list.refetch()} />
        : (
          <FlashList
            key={layout}
            data={products}
            numColumns={layout === 'grid' ? 2 : 1}
            keyExtractor={(p) => p.id}
            renderItem={({ item }) => layout === 'grid'
              ? <View style={s.cell}><Tile p={item} /></View>
              : <View style={{ paddingBottom: space.sm }}><ProductRow p={item} /></View>}
            ListHeaderComponent={listHeader}
            ListEmptyComponent={<Empty text={emptyText} />}
            ListFooterComponent={list.isFetchingNextPage ? <ActivityIndicator color={colors.primary} style={{ margin: space.lg }} /> : null}
            onEndReached={() => { if (list.hasNextPage && !list.isFetchingNextPage) void list.fetchNextPage(); }}
            onEndReachedThreshold={0.6}
            refreshing={list.isRefetching && !list.isFetchingNextPage}
            onRefresh={() => void list.refetch()}
            contentContainerStyle={{ paddingBottom: space.xl }}
          />
        )}
      <FilterSheet visible={sheet} value={filters} facets={facets} onApply={setFilters} onClose={() => setSheet(false)} />
    </View>
  );
}

const s = StyleSheet.create({
  bar: { flexDirection: 'row', alignItems: 'center', backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  iconBtn: { minWidth: 48, minHeight: 48, alignItems: 'center', justifyContent: 'center', paddingHorizontal: 6, flexDirection: 'row', gap: 2 },
  iconText: { fontSize: 13, color: colors.text },
  total: { color: colors.muted, paddingHorizontal: space.md, paddingVertical: space.sm },
  cell: { flex: 1, paddingHorizontal: space.xs, paddingBottom: space.sm },
  skeletonWrap: { flexDirection: 'row', flexWrap: 'wrap', padding: space.xs },
  skeleton: { width: '48%', margin: '1%', aspectRatio: 0.7, backgroundColor: colors.border, borderRadius: 4 },
});
