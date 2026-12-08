import { useState } from 'react';
import { FlatList, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { Image } from 'expo-image';
import { router } from 'expo-router';
import { useInfiniteQuery } from '@tanstack/react-query';
import { orders } from '@/lib/endpoints';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import type { OrderTab } from '@/lib/types';

// UC44–UC49 as tabs
const TABS: { key: OrderTab; label: string }[] = [
  { key: 'All', label: 'Tất cả' },
  { key: 'Processing', label: 'Chờ xác nhận / lấy hàng' },
  { key: 'Shipping', label: 'Đang giao' },
  { key: 'Completed', label: 'Đã giao' },
  { key: 'Cancelled', label: 'Đã huỷ' },
  { key: 'Returns', label: 'Trả hàng' },
];

export default function Orders() {
  const [tab, setTab] = useState<OrderTab>('All');
  const list = useInfiniteQuery({
    queryKey: ['orders', tab],
    queryFn: ({ pageParam }) => orders.list(tab, pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  return (
    <View style={{ flex: 1 }}>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ flexGrow: 0, backgroundColor: colors.surface }}>
        {TABS.map((t) => (
          <Pressable key={t.key} onPress={() => setTab(t.key)} style={[s.tab, tab === t.key && s.tabOn]}>
            <Text style={{ color: tab === t.key ? colors.primary : colors.text }}>{t.label}</Text>
          </Pressable>
        ))}
      </ScrollView>
      {list.isPending ? <Loading /> : list.isError ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <FlatList
          data={list.data.pages.flatMap((p) => p.items)}
          keyExtractor={(o) => o.id}
          refreshing={list.isRefetching}
          onRefresh={() => void list.refetch()}
          onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
          ListEmptyComponent={<Empty text="Chưa có đơn hàng." />}
          renderItem={({ item: o }) => (
            <Pressable style={[ui.card, { marginTop: space.sm }]} onPress={() => router.push(`/don-hang/${o.code}`)} testID={`order-${o.code}`}>
              <View style={s.head}>
                <Text style={{ fontWeight: '700' }}>{o.shopName}</Text>
                <Text style={{ color: colors.primary }}>{o.statusLabel}</Text>
              </View>
              {o.firstItem && (
                <View style={s.item}>
                  <Image source={o.firstItem.imageUrl} style={s.img} cachePolicy="disk" />
                  <View style={{ flex: 1 }}>
                    <Text numberOfLines={2}>{o.firstItem.name}</Text>
                    <Text style={[ui.muted, { textAlign: 'left' }]}>x{o.firstItem.quantity}{o.itemCount > 1 ? ` · và ${o.itemCount - 1} sản phẩm khác` : ''}</Text>
                  </View>
                </View>
              )}
              <View style={s.head}>
                <Text style={ui.muted}>{o.code} · {formatDateTime(o.createdAt)}</Text>
                <Text style={ui.price}>{formatPrice(o.grandTotal)}</Text>
              </View>
            </Pressable>
          )}
        />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  tab: { paddingHorizontal: space.md, paddingVertical: space.md },
  tabOn: { borderBottomWidth: 2, borderBottomColor: colors.primary },
  head: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  item: { flexDirection: 'row', gap: space.md, marginVertical: space.sm },
  img: { width: 64, height: 64, borderRadius: 4, backgroundColor: colors.bg },
});
