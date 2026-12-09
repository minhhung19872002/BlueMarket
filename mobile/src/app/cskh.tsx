import { useEffect, useState } from 'react';
import { FlatList, KeyboardAvoidingView, Platform, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { useFeature } from '@/lib/appConfig';
import { formatDateTime } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage } from '@/components/ui';
import { supportApi, type MySupportChat, type SupportMessage } from '@/features/comms/api';
import { useRealtimeEvent } from '@/features/comms/realtime';
import { Composer } from '@/features/comms/Composer';

const KEY = ['support-chat'] as const;

// UC55 "Chat với CSKH": the buyer's conversation with the platform's customer service; staff replies arrive over SignalR
export default function SupportChatScreen() {
  const { status } = useAuth();
  const chatOn = useFeature('chat');
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const chat = useQuery({ queryKey: KEY, queryFn: supportApi.mine, enabled: signedIn && chatOn });
  const [error, setError] = useState('');

  const append = (m: SupportMessage) =>
    queryClient.setQueryData<MySupportChat>(KEY, (cur) =>
      cur && !cur.messages.some((x) => x.id === m.id) ? { ...cur, messages: [...cur.messages, m] } : cur);

  const unread = chat.data?.unread ?? 0;
  useEffect(() => {
    if (unread > 0) void supportApi.read().catch(() => undefined);
  }, [unread]);

  useRealtimeEvent<{ conversationId: string; message: SupportMessage }>('support.message', (e) => {
    append(e.message);
    if (e.message.fromStaff) void supportApi.read().catch(() => undefined);
  }, signedIn && chatOn);

  const header = <Stack.Screen options={{ title: 'Chat với CSKH' }} />;
  if (!chatOn) return <>{header}<Empty text="Tính năng chat đang tạm dừng. Vui lòng gọi hotline." /></>;
  if (!signedIn) {
    return (
      <>{header}
        <Empty text="Đăng nhập để chat với bộ phận chăm sóc khách hàng.">
          <Button title="Đăng nhập" onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} testID="cskh-login" />
        </Empty>
      </>
    );
  }
  if (chat.isPending) return <>{header}<Loading /></>;
  if (chat.isError) return <>{header}<ErrorView error={chat.error} onRetry={() => void chat.refetch()} /></>;

  const send = async (text: string) => {
    setError('');
    try {
      const m = await supportApi.send(text);
      if (!chat.data.conversationId) void chat.refetch();
      else append(m);
      return true;
    } catch (e) {
      setError(errorMessage(e));
      return false;
    }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined} keyboardVerticalOffset={Platform.OS === 'ios' ? 100 : 0}>
      {header}
      <FlatList
        testID="cskh-messages"
        inverted
        data={[...chat.data.messages].reverse()}
        keyExtractor={(m) => m.id}
        contentContainerStyle={{ padding: space.md, gap: space.sm }}
        ListFooterComponent={
          <Text style={s.intro}>Chào bạn! Hãy để lại câu hỏi, nhân viên chăm sóc khách hàng sẽ trả lời sớm nhất (giờ hành chính).</Text>
        }
        renderItem={({ item }) => (
          <View style={[s.wrap, item.fromStaff ? s.left : s.right]} testID="cskh-message">
            {item.fromStaff && <Text style={s.meta}>{item.senderName ?? 'Chăm sóc khách hàng'}</Text>}
            <View style={[s.bubble, item.fromStaff ? s.theirs : s.mine]}><Text style={s.text}>{item.body}</Text></View>
            <Text style={s.meta}>{formatDateTime(item.createdAt)}</Text>
          </View>
        )}
      />
      {chat.data.status === 'Closed' && <Text style={s.notice}>Cuộc trò chuyện trước đã kết thúc. Gửi tin mới để được hỗ trợ tiếp.</Text>}
      {error ? <Text style={[s.notice, { color: colors.primary }]} accessibilityLiveRegion="polite">{error}</Text> : null}
      <Composer onSend={send} placeholder="Nhập câu hỏi của bạn…" />
    </KeyboardAvoidingView>
  );
}

const s = StyleSheet.create({
  intro: { color: colors.muted, textAlign: 'center', padding: space.md, fontSize: 14 },
  wrap: { maxWidth: '82%', gap: 2 },
  left: { alignSelf: 'flex-start' },
  right: { alignSelf: 'flex-end', alignItems: 'flex-end' },
  bubble: { borderRadius: 12, padding: space.sm },
  mine: { backgroundColor: '#FFE3D9' },
  theirs: { backgroundColor: colors.surface },
  text: { fontSize: 16, color: colors.text },
  meta: { fontSize: 12, color: colors.muted },
  notice: { padding: space.sm, backgroundColor: colors.surface, color: colors.muted, textAlign: 'center' },
});
