import { useState } from 'react';
import { Alert, FlatList, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { CancelSheet } from '@/features/orders/CancelSheet';
import { ordersApi, proxyLabel, returnsApi, type FullOrderSummary, type OrderCounts, type ReturnInfo } from '@/features/orders/api';
import type { OrderTab } from '@/lib/types';
import { useTranslation } from '@/i18n';

// M50 – Đơn mua (UC44–UC49) as tabs with counts. The server groups "chờ xác nhận" and "chờ lấy hàng" in one tab (Processing).
// Labels are translation keys, resolved at render time
const TABS: { key: OrderTab; label: string }[] = [
  { key: 'All', label: 'orders.list.tabs.all' },
  { key: 'Processing', label: 'orders.list.tabs.processing' },
  { key: 'Shipping', label: 'orders.list.tabs.shipping' },
  { key: 'Completed', label: 'orders.list.tabs.completed' },
  { key: 'Cancelled', label: 'orders.list.tabs.cancelled' },
  { key: 'Returns', label: 'orders.list.tabs.returns' },
];
// Badges on the tabs that wait on someone
const COUNTED: Partial<Record<OrderTab, keyof OrderCounts>> = { Processing: 'processing', Shipping: 'shipping' };

export default function Orders() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  // ?tab= from the "Tôi" shortcuts, notifications and deep links
  const params = useLocalSearchParams<{ tab?: string }>();
  const VALID_TABS: OrderTab[] = ['All', 'AwaitingPayment', 'Processing', 'Shipping', 'Completed', 'Cancelled', 'Returns'];
  const [tab, setTab] = useState<OrderTab>(VALID_TABS.includes(params.tab as OrderTab) ? (params.tab as OrderTab) : 'All');
  const [cancelling, setCancelling] = useState<{ code: string; request: boolean } | null>(null);
  const counts = useQuery({ queryKey: ['order-counts'], queryFn: ordersApi.counts, staleTime: 60_000 });
  const countOf = (tb: OrderTab) => { const k = COUNTED[tb]; return k ? counts.data?.[k] ?? 0 : 0; };

  const list = useInfiniteQuery({
    queryKey: ['orders', tab],
    queryFn: ({ pageParam }) => ordersApi.list(tab, pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
    enabled: tab !== 'Returns',
  });
  // UC49: the return requests themselves, to follow their progress
  const returns = useInfiniteQuery({
    queryKey: ['orders', 'returns'],
    queryFn: ({ pageParam }) => returnsApi.mine(pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
    enabled: tab === 'Returns',
  });

  const refreshAll = () => {
    void queryClient.invalidateQueries({ queryKey: ['orders'] });
    void queryClient.invalidateQueries({ queryKey: ['order-counts'] });
  };
  const act = useMutation({
    mutationFn: (fn: () => Promise<{ message: string }>) => fn(),
    onSuccess: (r) => { if (r.message) Alert.alert(t('orders.list.alertTitle'), r.message); refreshAll(); },
    onError: (e) => Alert.alert(t('orders.list.alertTitle'), errorMessage(e)),
  });
  // The list has no "what may I do" flags: they come from the order itself (cancel now, or ask the shop)
  const startCancel = async (code: string) => {
    try {
      const d = await ordersApi.get(code);
      if (d.actions.cancel || d.actions.requestCancel) setCancelling({ code, request: !d.actions.cancel });
      else Alert.alert(t('orders.list.alertTitle'), d.cancelRequest?.status === 'Pending' ? t('orders.list.cancelPending') : t('orders.list.cannotCancel'));
    } catch (e) {
      Alert.alert(t('orders.list.alertTitle'), errorMessage(e));
    }
  };
  const received = (code: string) => Alert.alert(t('orders.actions.received'), t('orders.actions.receivedConfirm'), [
    { text: t('orders.actions.notYet'), style: 'cancel' },
    { text: t('orders.actions.receivedOk'), onPress: () => act.mutate(() => ordersApi.received(code)) },
  ]);
  const buyAgain = (code: string) => act.mutate(async () => {
    const r = await ordersApi.buyAgain(code);
    void queryClient.invalidateQueries({ queryKey: ['cart'] });
    router.push('/gio-hang');
    const skipped = r.data.skipped.length ? `\n${t('orders.actions.noLongerSold', { items: r.data.skipped.join(', ') })}` : '';
    return { message: `${r.message}${skipped}` };
  });

  const actions = (o: FullOrderSummary) => {
    const buttons: { title: string; onPress: () => void; primary?: boolean; id: string }[] = [];
    // Q44: an order placed for me by a union officer is read-only for me (the officer acts on it)
    if (o.proxy?.placedForMe) return buttons;
    if (o.status === 'PendingConfirmation' || o.status === 'ReadyToShip' || o.status === 'PendingPayment') {
      buttons.push({ id: 'cancel', title: t('orders.actions.cancel'), onPress: () => void startCancel(o.code) });
      buttons.push({ id: 'chat', title: t('orders.actions.contactShop'), onPress: () => router.push(`/chat/shop/${o.shopId}` as never) });
    }
    if (o.status === 'Shipping') buttons.push({ id: 'received', title: t('orders.actions.received'), primary: true, onPress: () => received(o.code) });
    if (o.status === 'Delivered' || o.status === 'Completed') {
      buttons.push({ id: 'review', title: t('orders.actions.review'), primary: true, onPress: () => router.push(`/don-hang/danh-gia/${o.code}`) });
      buttons.push({ id: 'again', title: t('orders.actions.buyAgain'), onPress: () => buyAgain(o.code) });
      buttons.push({ id: 'return', title: t('orders.actions.return'), onPress: () => router.push(`/don-hang/tra-hang/${o.code}`) });
    }
    if (o.status === 'Cancelled') buttons.push({ id: 'again', title: t('orders.actions.buyAgain'), primary: true, onPress: () => buyAgain(o.code) });
    return buttons;
  };

  const orderCard = (o: FullOrderSummary) => {
    const forName = proxyLabel(o.proxy);
    return (
      <Pressable style={[ui.card, { marginTop: space.sm }]} onPress={() => router.push(`/don-hang/${o.code}`)} testID={`order-${o.code}`}>
        <View style={s.head}>
          <Pressable onPress={() => router.push(`/shop/${o.shopId}` as never)} style={s.shopLink} accessibilityRole="link" accessibilityLabel={t('orders.cart.viewShopA11y', { shop: o.shopName })}>
            <Text style={{ fontWeight: '700' }} numberOfLines={1}>{o.shopName} ›</Text>
          </Pressable>
          <Text style={{ color: colors.primary }}>{o.statusLabel}</Text>
        </View>
        {!!forName && <Text style={s.proxy}>{forName}</Text>}
        {o.firstItem && (
          <View style={s.item}>
            <Image source={o.firstItem.imageUrl} style={s.img} cachePolicy="disk" />
            <View style={{ flex: 1 }}>
              <Text numberOfLines={2}>{o.firstItem.name}</Text>
              <Text style={[ui.muted, { textAlign: 'left' }]}>x{o.firstItem.quantity}{o.itemCount > 1 ? t('orders.list.moreItems', { count: o.itemCount - 1 }) : ''}</Text>
            </View>
          </View>
        )}
        <View style={s.head}>
          <Text style={ui.muted}>{o.code} · {formatDateTime(o.createdAt)}</Text>
          <Text style={ui.price}>{formatPrice(o.grandTotal)}</Text>
        </View>
        {actions(o).length > 0 && (
          <View style={s.actions}>
            {actions(o).map((b) => (
              <Button key={b.id} title={b.title} variant={b.primary ? 'primary' : 'outline'} onPress={b.onPress} disabled={act.isPending}
                style={{ minHeight: 48, paddingHorizontal: space.md }} testID={`order-${b.id}-${o.code}`} />
            ))}
          </View>
        )}
      </Pressable>
    );
  };

  const returnCard = (r: ReturnInfo) => (
    <Pressable style={[ui.card, { marginTop: space.sm }]} onPress={() => router.push(`/tra-hang/${r.code}`)} testID={`return-${r.code}`}>
      <View style={s.head}>
        <Text style={{ fontWeight: '700', flex: 1 }} numberOfLines={1}>{r.shopName}</Text>
        <Text style={{ color: colors.primary }}>{r.statusLabel}</Text>
      </View>
      {r.items[0] && (
        <View style={s.item}>
          <Image source={r.items[0].imageUrl} style={s.img} cachePolicy="disk" />
          <View style={{ flex: 1 }}>
            <Text numberOfLines={2}>{r.items[0].name}</Text>
            <Text style={[ui.muted, { textAlign: 'left' }]}>x{r.items[0].quantity}{r.items.length > 1 ? t('orders.list.moreItems', { count: r.items.length - 1 }) : ''}</Text>
          </View>
        </View>
      )}
      <View style={s.head}>
        <Text style={ui.muted}>{t('orders.list.orderRef', { code: r.orderCode })} · {formatDateTime(r.createdAt)}</Text>
        <Text style={ui.price}>{formatPrice(r.refundAmount ?? r.requestedAmount)}</Text>
      </View>
      <View style={s.actions}>
        <Button title={t('orders.list.viewProgress')} variant="outline" onPress={() => router.push(`/tra-hang/${r.code}`)} style={{ minHeight: 48, paddingHorizontal: space.md }} />
      </View>
    </Pressable>
  );

  const active = tab === 'Returns' ? returns : list;

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('orders.list.title') }} />
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ flexGrow: 0, backgroundColor: colors.surface }}>
        {TABS.map((x) => {
          const n = countOf(x.key);
          return (
            <Pressable key={x.key} onPress={() => setTab(x.key)} style={[s.tab, tab === x.key && s.tabOn]}
              accessibilityRole="tab" accessibilityState={{ selected: tab === x.key }} accessibilityLabel={n ? t('orders.list.tabA11y', { tab: t(x.label), count: n }) : t(x.label)} testID={`orders-tab-${x.key}`}>
              <Text style={{ color: tab === x.key ? colors.primary : colors.text }}>{t(x.label)}</Text>
              {n > 0 && <View style={s.badge}><Text style={s.badgeText}>{n > 99 ? '99+' : n}</Text></View>}
            </Pressable>
          );
        })}
      </ScrollView>
      {active.isPending ? <Loading /> : active.isError ? <ErrorView error={active.error} onRetry={() => void active.refetch()} /> : tab === 'Returns' ? (
        <FlatList
          data={returns.data?.pages.flatMap((p) => p.items) ?? []}
          keyExtractor={(r) => r.id}
          refreshing={returns.isRefetching}
          onRefresh={() => void returns.refetch()}
          onEndReached={() => returns.hasNextPage && !returns.isFetchingNextPage && void returns.fetchNextPage()}
          ListEmptyComponent={<Empty text={t('orders.list.noReturns')} />}
          renderItem={({ item }) => returnCard(item)}
        />
      ) : (
        <FlatList
          data={list.data?.pages.flatMap((p) => p.items) ?? []}
          keyExtractor={(o) => o.id}
          refreshing={list.isRefetching}
          onRefresh={() => { void list.refetch(); void queryClient.invalidateQueries({ queryKey: ['order-counts'] }); }}
          onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
          ListEmptyComponent={<Empty text={t('orders.list.empty')} />}
          renderItem={({ item }) => orderCard(item)}
        />
      )}
      {cancelling && (
        <CancelSheet code={cancelling.code} request={cancelling.request} visible onClose={() => setCancelling(null)} />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  tab: { paddingHorizontal: space.md, minHeight: 48, flexDirection: 'row', alignItems: 'center', gap: 4 },
  tabOn: { borderBottomWidth: 2, borderBottomColor: colors.primary },
  badge: { minWidth: 20, height: 20, borderRadius: 10, backgroundColor: colors.primary, alignItems: 'center', justifyContent: 'center', paddingHorizontal: 4 },
  badgeText: { color: '#fff', fontSize: 11, fontWeight: '700' },
  head: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: space.sm },
  shopLink: { flex: 1, minHeight: 48, justifyContent: 'center' },
  proxy: { color: colors.warning, fontSize: 13, fontWeight: '600' },
  item: { flexDirection: 'row', gap: space.md, marginVertical: space.sm },
  img: { width: 64, height: 64, borderRadius: 4, backgroundColor: colors.bg },
  actions: { flexDirection: 'row', flexWrap: 'wrap', justifyContent: 'flex-end', gap: space.sm, marginTop: space.sm },
});
