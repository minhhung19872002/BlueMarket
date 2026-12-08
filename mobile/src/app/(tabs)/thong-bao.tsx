import { FlatList, Pressable, StyleSheet, Text, View } from 'react-native';
import { router } from 'expo-router';
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { notifications } from '@/lib/endpoints';
import { formatDateTime, routeFor } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';

// Spec 7.5 in-app notifications (orders, vouchers, campaigns); tapping opens the screen it is about
export default function NotificationsScreen() {
  const { status } = useAuth();
  const queryClient = useQueryClient();
  const list = useInfiniteQuery({
    queryKey: ['notifications'],
    queryFn: ({ pageParam }) => notifications.list(pageParam),
    initialPageParam: 1,
    enabled: status === 'signedIn',
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  if (status !== 'signedIn') return <Empty text="Đăng nhập để xem thông báo."><Button title="Đăng nhập" onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} /></Empty>;
  if (list.isPending) return <Loading />;
  if (list.isError) return <ErrorView error={list.error} onRetry={() => void list.refetch()} />;
  return (
    <FlatList
      data={list.data.pages.flatMap((p) => p.items)}
      keyExtractor={(n) => n.id}
      refreshing={list.isRefetching}
      onRefresh={() => void list.refetch()}
      onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
      ListEmptyComponent={<Empty text="Chưa có thông báo nào." />}
      renderItem={({ item }) => (
        <Pressable
          style={[s.item, !item.isRead && { backgroundColor: colors.primarySoft }]}
          onPress={() => {
            if (!item.isRead) void notifications.read(item.id).then(() => queryClient.invalidateQueries({ queryKey: ['unread'] }));
            const to = routeFor(item.link);
            if (to) router.push(to as never);
          }}
        >
          <Text style={ui.title}>{item.title}</Text>
          <Text style={{ marginTop: 4 }}>{item.body}</Text>
          <Text style={[ui.muted, { textAlign: 'left', marginTop: 4, fontSize: 12 }]}>{formatDateTime(item.createdAt)}</Text>
        </Pressable>
      )}
      ItemSeparatorComponent={() => <View style={{ height: 1, backgroundColor: colors.border }} />}
    />
  );
}

const s = StyleSheet.create({ item: { padding: space.md, backgroundColor: colors.surface } });
