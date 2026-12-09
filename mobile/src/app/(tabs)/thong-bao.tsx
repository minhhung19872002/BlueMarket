import { useState } from 'react';
import { FlatList, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { router } from 'expo-router';
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { formatDateTime } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { notificationApi, type AppNotificationItem, type NotificationCategory } from '@/features/comms/api';
import { appRoute } from '@/features/comms/links';
import { useRealtimeEvent } from '@/features/comms/realtime';

// M65 / spec 7.5 in-app notifications by group (Đơn hàng · Khuyến mãi · Phiếu quà tặng · Hệ thống), "Đọc tất cả",
// tapping opens the screen it is about; new ones arrive live over SignalR.
type Group = 'all' | 'order' | 'promo' | 'gift' | 'system';

// Gift vouchers Công đoàn are sent as Promotion with the link of the gift tab of the voucher wallet (GiftAdminFeatures)
const isGift = (n: AppNotificationItem) => /qua-tang|gift/i.test(n.link ?? '') || /phiếu quà tặng/i.test(n.title);

const GROUPS: { key: Group; label: string; category?: NotificationCategory; keep?: (n: AppNotificationItem) => boolean }[] = [
  { key: 'all', label: 'Tất cả' },
  { key: 'order', label: 'Đơn hàng', category: 'Order' },
  { key: 'promo', label: 'Khuyến mãi', category: 'Promotion', keep: (n) => !isGift(n) },
  { key: 'gift', label: 'Phiếu quà tặng', category: 'Promotion', keep: isGift },
  { key: 'system', label: 'Hệ thống', keep: (n) => n.category === 'Activity' || n.category === 'Wallet' },
];

export default function NotificationsScreen() {
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const [group, setGroup] = useState<Group>('all');
  const [notice, setNotice] = useState('');
  const [marking, setMarking] = useState(false);
  const def = GROUPS.find((g) => g.key === group) ?? GROUPS[0];
  const list = useInfiniteQuery({
    queryKey: ['notifications', group],
    queryFn: ({ pageParam }) => notificationApi.list(pageParam, def.category),
    initialPageParam: 1,
    enabled: signedIn,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  useRealtimeEvent('notification', () => {
    void queryClient.invalidateQueries({ queryKey: ['notifications'] });
    void queryClient.invalidateQueries({ queryKey: ['unread'] });
  }, signedIn);

  if (!signedIn) return <Empty text="Đăng nhập để xem thông báo."><Button title="Đăng nhập" onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} /></Empty>;

  const readAll = async () => {
    setMarking(true);
    setNotice('');
    try {
      setNotice((await notificationApi.readAll()).message);
      void queryClient.invalidateQueries({ queryKey: ['notifications'] });
      void queryClient.invalidateQueries({ queryKey: ['unread'] });
    } catch (e) {
      setNotice(errorMessage(e));
    } finally {
      setMarking(false);
    }
  };

  const open = (item: AppNotificationItem) => {
    if (!item.isRead) {
      void notificationApi.read(item.id).then(() => {
        void queryClient.invalidateQueries({ queryKey: ['unread'] });
        void queryClient.invalidateQueries({ queryKey: ['notifications'] });
      }).catch(() => undefined);
    }
    const to = appRoute(item.link);
    if (to) router.push(to as never);
  };

  const items = (list.data?.pages.flatMap((p) => p.items) ?? []).filter((n) => !def.keep || def.keep(n));
  const toolbar = (
    <View style={s.toolbar}>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.chips}>
        {GROUPS.map((g) => (
          <Pressable key={g.key} onPress={() => setGroup(g.key)} style={[s.chip, group === g.key && s.chipOn]}
            accessibilityRole="tab" accessibilityState={{ selected: group === g.key }} testID={`notif-group-${g.key}`}>
            <Text style={[s.chipText, group === g.key && { color: '#fff' }]}>{g.label}</Text>
          </Pressable>
        ))}
      </ScrollView>
      <View style={s.actions}>
        <Text style={[ui.muted, { flex: 1, textAlign: 'left' }]} accessibilityLiveRegion="polite">{notice}</Text>
        <Pressable onPress={() => void readAll()} disabled={marking} style={s.readAll} accessibilityRole="button" testID="notif-read-all">
          <Text style={{ color: colors.primary, fontWeight: '600', opacity: marking ? 0.5 : 1 }}>Đọc tất cả</Text>
        </Pressable>
      </View>
    </View>
  );

  return (
    <FlatList
      testID="notifications"
      data={items}
      keyExtractor={(n) => n.id}
      ListHeaderComponent={toolbar}
      stickyHeaderIndices={[0]}
      refreshing={list.isRefetching}
      onRefresh={() => void list.refetch()}
      onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
      ListEmptyComponent={list.isPending ? <Loading /> : list.isError ? <ErrorView error={list.error} onRetry={() => void list.refetch()} />
        : list.hasNextPage ? undefined : <Empty text="Chưa có thông báo nào." />}
      // Groups filtered on the phone (gift / system) may leave a short page: offer the next one
      ListFooterComponent={list.hasNextPage
        ? <Button title="Xem thêm" variant="outline" loading={list.isFetchingNextPage} onPress={() => void list.fetchNextPage()} style={{ margin: space.md }} testID="notif-more" />
        : undefined}
      renderItem={({ item }) => (
        <Pressable
          style={[s.item, !item.isRead && { backgroundColor: colors.primarySoft }]}
          onPress={() => open(item)}
          accessibilityRole="button"
          accessibilityLabel={`${item.isRead ? '' : 'Chưa đọc. '}${item.title}`}
          testID="notification-item"
        >
          <Text style={ui.title}>{item.title}</Text>
          <Text style={{ marginTop: 4, fontSize: 15, color: colors.text }}>{item.body}</Text>
          <Text style={[ui.muted, { textAlign: 'left', marginTop: 4, fontSize: 12 }]}>{formatDateTime(item.createdAt)}</Text>
        </Pressable>
      )}
      ItemSeparatorComponent={() => <View style={{ height: 1, backgroundColor: colors.border }} />}
    />
  );
}

const s = StyleSheet.create({
  toolbar: { backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  chips: { gap: space.sm, paddingHorizontal: space.md, paddingTop: space.sm },
  chip: { minHeight: 48, paddingHorizontal: space.lg, borderRadius: 24, borderWidth: 1, borderColor: colors.border, justifyContent: 'center' },
  chipOn: { backgroundColor: colors.primary, borderColor: colors.primary },
  chipText: { color: colors.text, fontSize: 15 },
  actions: { flexDirection: 'row', alignItems: 'center', paddingHorizontal: space.md },
  readAll: { minHeight: 48, justifyContent: 'center', paddingLeft: space.md },
  item: { padding: space.md, backgroundColor: colors.surface, minHeight: 56 },
});
