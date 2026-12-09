import { FlatList, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { useFeature } from '@/lib/appConfig';
import { formatDateTime } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { CONVERSATIONS_KEY, chatApi } from '@/features/comms/api';
import { useRealtimeEvent } from '@/features/comms/realtime';

// M80: the shops the buyer has chatted with — last message, time, unread count; refreshed live
export default function ConversationsScreen() {
  const { status } = useAuth();
  const chatOn = useFeature('chat');
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const list = useQuery({ queryKey: CONVERSATIONS_KEY, queryFn: chatApi.list, enabled: signedIn && chatOn });
  useRealtimeEvent('chat.message', () => {
    void queryClient.invalidateQueries({ queryKey: CONVERSATIONS_KEY });
    void queryClient.invalidateQueries({ queryKey: ['chat', 'unread'] });
  }, signedIn && chatOn);

  const header = <Stack.Screen options={{ title: 'Tin nhắn' }} />;
  if (!chatOn) return <>{header}<Empty text="Tính năng chat đang tạm dừng." /></>;
  if (!signedIn) {
    return (
      <>{header}
        <Empty text="Đăng nhập để nhắn tin với shop.">
          <Button title="Đăng nhập" onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} testID="chat-login" />
        </Empty>
      </>
    );
  }
  if (list.isPending) return <>{header}<Loading /></>;
  if (list.isError) return <>{header}<ErrorView error={list.error} onRetry={() => void list.refetch()} /></>;
  return (
    <>
      {header}
      <FlatList
        testID="chat-conversations"
        data={list.data.items}
        keyExtractor={(c) => c.id}
        refreshing={list.isRefetching}
        onRefresh={() => void list.refetch()}
        ListEmptyComponent={<Empty text="Chưa có cuộc trò chuyện nào. Bấm “Chat ngay” ở trang sản phẩm để hỏi shop." />}
        ItemSeparatorComponent={() => <View style={s.sep} />}
        renderItem={({ item }) => (
          <Pressable
            style={({ pressed }) => [s.row, pressed && { opacity: 0.8 }]}
            onPress={() => router.push(`/chat/${item.id}` as never)}
            accessibilityLabel={`Chat với ${item.shopName}${item.unread > 0 ? `, ${item.unread} tin chưa đọc` : ''}`}
            testID="chat-conversation"
          >
            <Image source={item.shopLogoUrl} style={s.avatar} contentFit="cover" cachePolicy="disk" />
            <View style={{ flex: 1 }}>
              <View style={s.line}>
                <Text style={[ui.title, { flex: 1 }]} numberOfLines={1}>{item.shopName}</Text>
                <Text style={s.time}>{formatDateTime(item.lastMessageAt)}</Text>
              </View>
              <View style={s.line}>
                <Text style={[s.preview, item.unread > 0 && { color: colors.text, fontWeight: '600' }]} numberOfLines={1}>
                  {item.lastMessagePreview ?? 'Bắt đầu trò chuyện'}
                </Text>
                {item.unread > 0 && <Text style={s.badge}>{item.unread > 99 ? '99+' : item.unread}</Text>}
              </View>
            </View>
          </Pressable>
        )}
      />
    </>
  );
}

const s = StyleSheet.create({
  row: { flexDirection: 'row', gap: space.md, padding: space.md, backgroundColor: colors.surface, minHeight: 72, alignItems: 'center' },
  avatar: { width: 48, height: 48, borderRadius: 24, backgroundColor: colors.bg },
  line: { flexDirection: 'row', alignItems: 'center', gap: space.sm },
  time: { color: colors.muted, fontSize: 12 },
  preview: { flex: 1, color: colors.muted, fontSize: 15, marginTop: 2 },
  badge: { backgroundColor: colors.primary, color: '#fff', fontSize: 12, fontWeight: '700', minWidth: 22, textAlign: 'center', borderRadius: 11, paddingHorizontal: 6, overflow: 'hidden' },
  sep: { height: 1, backgroundColor: colors.border },
});
