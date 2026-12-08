import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { Stack, useLocalSearchParams } from 'expo-router';
import { useInfiniteQuery } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { ProductGrid } from '@/components/ProductGrid';
import { Empty, ErrorView, Loading, styles as ui } from '@/components/ui';

const SORTS = [
  { key: 'Relevance', label: 'Liên quan' },
  { key: 'Newest', label: 'Mới nhất' },
  { key: 'BestSelling', label: 'Bán chạy' },
  { key: 'PriceAsc', label: 'Giá thấp' },
  { key: 'PriceDesc', label: 'Giá cao' },
];

// UC29: search without accents / with typos is done by the API; sorting as on the web
export default function SearchScreen() {
  const params = useLocalSearchParams<{ q?: string }>();
  const [text, setText] = useState(params.q ?? '');
  const [q, setQ] = useState(params.q ?? '');
  const [sort, setSort] = useState('Relevance');
  const list = useInfiniteQuery({
    queryKey: ['search', q, sort],
    queryFn: ({ pageParam }) => catalog.search({ q, sort, page: pageParam }),
    initialPageParam: 1,
    enabled: q.length > 0,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: q ? `"${q}"` : 'Tìm kiếm' }} />
      <View style={s.top}>
        <TextInput style={[ui.input, { flex: 1 }]} value={text} onChangeText={setText} placeholder="Nhập tên sản phẩm" returnKeyType="search"
          onSubmitEditing={() => setQ(text.trim())} autoFocus={!params.q} testID="search-input" />
      </View>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ flexGrow: 0 }} contentContainerStyle={s.sorts}>
        {SORTS.map((o) => (
          <Pressable key={o.key} onPress={() => setSort(o.key)} style={[s.sort, sort === o.key && s.sortOn]}>
            <Text style={{ color: sort === o.key ? colors.primary : colors.text }}>{o.label}</Text>
          </Pressable>
        ))}
      </ScrollView>
      {!q ? <Empty text="Nhập từ khoá để tìm sản phẩm." /> : list.isPending ? <Loading /> : list.isError ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <ProductGrid
          products={list.data.pages.flatMap((p) => p.items)}
          onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
          empty={<Empty text="Không tìm thấy sản phẩm phù hợp." />}
        />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  top: { flexDirection: 'row', padding: space.sm, backgroundColor: colors.surface },
  sorts: { gap: space.sm, paddingHorizontal: space.sm, paddingBottom: space.sm, backgroundColor: colors.surface },
  sort: { paddingHorizontal: space.md, paddingVertical: 6, borderRadius: 14, borderWidth: 1, borderColor: colors.border },
  sortOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
});
