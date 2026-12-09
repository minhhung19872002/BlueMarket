import { useState } from 'react';
import { FlatList, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { useInfiniteQuery } from '@tanstack/react-query';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { orderStatusLabel, paymentLabel, unionOrdersApi, type OrderStatus } from '@/features/orders/api';
import { useTranslation } from '@/i18n';

type StatusFilter = 'all' | 'open' | 'shipping' | 'done' | 'cancelled';
// Labels are translation keys, resolved at render time
const FILTERS: { key: StatusFilter; label: string; statuses: OrderStatus[] | null }[] = [
  { key: 'all', label: 'orders.list.tabs.all', statuses: null },
  { key: 'open', label: 'orders.list.tabs.processing', statuses: ['PendingPayment', 'PendingConfirmation', 'ReadyToShip'] },
  { key: 'shipping', label: 'orders.list.tabs.shipping', statuses: ['Shipping'] },
  { key: 'done', label: 'orders.list.tabs.completed', statuses: ['Delivered', 'Completed'] },
  { key: 'cancelled', label: 'orders.proxyOrders.cancelledReturned', statuses: ['Cancelled', 'DeliveryFailed', 'Returning', 'Returned'] },
];

// M74 – Đơn đã đặt hộ (UC53): orders this union officer placed for members; search by member name or order code, filter by status
export default function ProxyOrders() {
  const { t } = useTranslation();
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState<StatusFilter>('all');
  const list = useInfiniteQuery({
    queryKey: ['union-orders', search, filter],
    queryFn: ({ pageParam }) => unionOrdersApi.list(search, pageParam, 20, FILTERS.find((f) => f.key === filter)?.statuses ?? null),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  const rows = list.data?.pages.flatMap((p) => p.items) ?? [];

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('orders.proxyOrders.title') }} />
      <View style={[ui.card, { marginBottom: 0 }]}>
        <View style={s.search}>
          <TextInput style={[ui.input, { flex: 1 }]} value={keyword} onChangeText={setKeyword} placeholder={t('orders.proxyOrders.searchPlaceholder')}
            returnKeyType="search" onSubmitEditing={() => setSearch(keyword.trim())} accessibilityLabel={t('orders.proxyOrders.searchA11y')} testID="proxy-orders-search" />
          <Button title={t('orders.hub.search')} onPress={() => setSearch(keyword.trim())} style={{ minHeight: 48 }} />
        </View>
      </View>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={s.tabs}>
        {FILTERS.map((f) => (
          <Pressable key={f.key} onPress={() => setFilter(f.key)} style={[s.tab, filter === f.key && s.tabOn]}
            accessibilityRole="tab" accessibilityState={{ selected: filter === f.key }} testID={`proxy-orders-filter-${f.key}`}>
            <Text style={{ color: filter === f.key ? colors.primary : colors.text }}>{t(f.label)}</Text>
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
          ListEmptyComponent={<Empty text={t('orders.proxyOrders.empty')} />}
          renderItem={({ item: o }) => (
            <Pressable style={[ui.card, { marginTop: space.sm }]} onPress={() => router.push(`/don-hang/${o.code}`)}
              accessibilityRole="button" testID={`proxy-order-${o.code}`}>
              <View style={s.row}>
                <Text style={{ fontWeight: '700', flex: 1 }}>{t('orders.proxy.placedFor', { name: o.memberName })}</Text>
                <Text style={{ color: colors.primary }}>{orderStatusLabel(o.status)}</Text>
              </View>
              {!!o.memberPhoneMasked && <Text style={s.small}>{o.memberPhoneMasked}</Text>}
              <Text>{o.shopName}</Text>
              <Text style={s.small}>{paymentLabel(o.paymentMethod)}</Text>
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
