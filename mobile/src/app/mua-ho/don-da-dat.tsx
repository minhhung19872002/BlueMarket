import { useState } from 'react';
import { FlatList, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { Stack, router } from 'expo-router';
import { useInfiniteQuery } from '@tanstack/react-query';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { ORDER_STATUS_LABEL, PAYMENT_LABEL, unionOrdersApi, type OrderStatus } from '@/features/orders/api';

type StatusFilter = 'all' | 'open' | 'shipping' | 'done' | 'cancelled';
const FILTERS: { key: StatusFilter; label: string; statuses: OrderStatus[] | null }[] = [
  { key: 'all', label: 'Tất cả', statuses: null },
  { key: 'open', label: 'Chờ xác nhận / lấy hàng', statuses: ['PendingPayment', 'PendingConfirmation', 'ReadyToShip'] },
  { key: 'shipping', label: 'Đang giao', statuses: ['Shipping'] },
  { key: 'done', label: 'Đã giao', statuses: ['Delivered', 'Completed'] },
  { key: 'cancelled', label: 'Đã huỷ / hoàn', statuses: ['Cancelled', 'DeliveryFailed', 'Returning', 'Returned'] },
];

// M74 – Đơn đã đặt hộ (UC53): orders this union officer placed for members; search by member name or order code, filter by status
export default function ProxyOrders() {
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState<StatusFilter>('all');
  const list = useInfiniteQuery({
    queryKey: ['union-orders', search],
    queryFn: ({ pageParam }) => unionOrdersApi.list(search, pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  // The API filters by member / code only: the status filter is applied to the loaded pages
  const statuses = FILTERS.find((f) => f.key === filter)?.statuses ?? null;
  const rows = (list.data?.pages.flatMap((p) => p.items) ?? []).filter((o) => !statuses || statuses.includes(o.status));

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: 'Đơn đã đặt hộ' }} />
      <View style={[ui.card, { marginBottom: 0 }]}>
        <View style={s.search}>
          <TextInput style={[ui.input, { flex: 1 }]} value={keyword} onChangeText={setKeyword} placeholder="Tên đoàn viên hoặc mã đơn"
            returnKeyType="search" onSubmitEditing={() => setSearch(keyword.trim())} accessibilityLabel="Tìm đơn đặt hộ" testID="proxy-orders-search" />
          <Button title="Tìm" onPress={() => setSearch(keyword.trim())} style={{ minHeight: 48 }} />
        </View>
      </View>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={s.tabs}>
        {FILTERS.map((f) => (
          <Pressable key={f.key} onPress={() => setFilter(f.key)} style={[s.tab, filter === f.key && s.tabOn]}
            accessibilityRole="tab" accessibilityState={{ selected: filter === f.key }} testID={`proxy-orders-filter-${f.key}`}>
            <Text style={{ color: filter === f.key ? colors.primary : colors.text }}>{f.label}</Text>
          </Pressable>
        ))}
      </ScrollView>
      {list.isPending ? <Loading /> : list.isError ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <FlatList
          data={rows}
          keyExtractor={(o) => o.id}
          refreshing={list.isRefetching}
          onRefresh={() => void list.refetch()}
          onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
          ListEmptyComponent={<Empty text={list.hasNextPage ? 'Kéo xuống để tải thêm đơn.' : 'Chưa có đơn đặt hộ nào.'} />}
          renderItem={({ item: o }) => (
            <Pressable style={[ui.card, { marginTop: space.sm }]} onPress={() => router.push(`/don-hang/${o.code}`)}
              accessibilityRole="button" testID={`proxy-order-${o.code}`}>
              <View style={s.row}>
                <Text style={{ fontWeight: '700', flex: 1 }}>Đặt hộ cho {o.memberName}</Text>
                <Text style={{ color: colors.primary }}>{ORDER_STATUS_LABEL[o.status] ?? o.status}</Text>
              </View>
              {!!o.memberPhoneMasked && <Text style={s.small}>{o.memberPhoneMasked}</Text>}
              <Text>{o.shopName}</Text>
              <Text style={s.small}>{PAYMENT_LABEL[o.paymentMethod] ?? o.paymentMethod}</Text>
              <View style={s.row}>
                <Text style={s.small}>{o.code} · {formatDateTime(o.createdAt)}</Text>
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
  search: { flexDirection: 'row', gap: space.sm, alignItems: 'center' },
  tabs: { flexGrow: 0, backgroundColor: colors.surface },
  tab: { paddingHorizontal: space.md, minHeight: 48, justifyContent: 'center' },
  tabOn: { borderBottomWidth: 2, borderBottomColor: colors.primary },
  row: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: space.sm },
  small: { color: colors.muted, fontSize: 13 },
});
