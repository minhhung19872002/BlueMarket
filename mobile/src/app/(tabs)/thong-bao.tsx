import { useState } from 'react';
import { FlatList, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { router } from 'expo-router';
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { formatDateTime } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { notificationApi, type AppNotificationItem, type NotificationCategory } from '@/features/comms/api';
import { appRoute } from '@/features/comms/links';
import { useRealtimeEvent } from '@/features/comms/realtime';
import { useTranslation } from '@/i18n';

// M65 / spec 7.5 in-app notifications by group (Đơn hàng · Khuyến mãi · Phiếu quà tặng · Hệ thống), "Đọc tất cả",
// tapping opens the screen it is about; new ones arrive live over SignalR.
type Group = 'all' | 'order' | 'promo' | 'gift' | 'system';

// Filtered on the server (Q43: gift vouchers Công đoàn have their own category; one tab may ask for several)
// Labels are i18n keys (comms.notifications.groups.<key>), translated at render time
const GROUPS: { key: Group; categories?: NotificationCategory[] }[] = [
  { key: 'all' },
  { key: 'order', categories: ['Order'] },
  { key: 'promo', categories: ['Promotion'] },
  { key: 'gift', categories: ['Gift'] },
  { key: 'system', categories: ['Activity', 'Wallet'] },
];

export default function NotificationsScreen() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const [group, setGroup] = useState<Group>('all');
  const [notice, setNotice] = useState('');
  const [marking, setMarking] = useState(false);
  const def = GROUPS.find((g) => g.key === group) ?? GROUPS[0];
  const list = useInfiniteQuery({
    queryKey: ['notifications', group],
    queryFn: ({ pageParam }) => notificationApi.list(pageParam, def.categories),
    initialPageParam: 1,
    enabled: signedIn,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  useRealtimeEvent('notification', () => {
    void queryClient.invalidateQueries({ queryKey: ['notifications'] });
    void queryClient.invalidateQueries({ queryKey: ['unread'] });
  }, signedIn);

  if (!signedIn) return <Empty text={t('comms.notifications.loginPrompt')}><Button title={t('comms.notifications.login')} onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} /></Empty>;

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

  const items = list.data?.pages.flatMap((p) => p.items) ?? [];
  const toolbar = (
    <View style={s.toolbar}>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.chips}>
        {GROUPS.map((g) => (
          <Pressable key={g.key} onPress={() => setGroup(g.key)} style={[s.chip, group === g.key && s.chipOn]}
            accessibilityRole="tab" accessibilityState={{ selected: group === g.key }} testID={`notif-group-${g.key}`}>
            <Text style={[s.chipText, group === g.key && { color: '#fff' }]}>{t(`comms.notifications.groups.${g.key}`)}</Text>
          </Pressable>
        ))}
      </ScrollView>
      <View style={s.actions}>
        <Text style={[ui.muted, { flex: 1, textAlign: 'left' }]} accessibilityLiveRegion="polite">{notice}</Text>
        <Pressable onPress={() => void readAll()} disabled={marking} style={s.readAll} accessibilityRole="button" testID="notif-read-all">
          <Text style={{ color: colors.primary, fontWeight: '600', opacity: marking ? 0.5 : 1 }}>{t('comms.notifications.readAll')}</Text>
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
        : <Empty text={t('comms.notifications.empty')} />}
      renderItem={({ item }) => (
        <Pressable
          style={[s.item, !item.isRead && { backgroundColor: colors.primarySoft }]}
          onPress={() => open(item)}
          accessibilityRole="button"
          accessibilityLabel={item.isRead ? item.title : t('comms.notifications.unreadLabel', { title: item.title })}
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
