import { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Alert, FlatList, KeyboardAvoidingView, Linking, Platform, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import * as ImagePicker from 'expo-image-picker';
import { ImageManipulator, SaveFormat } from 'expo-image-manipulator';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { useFeature } from '@/lib/appConfig';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { CHAT_UNREAD_KEY, CONVERSATIONS_KEY, MESSAGE_PAGE, chatApi, payloadText, type ChatMessage, type SendInput } from '@/features/comms/api';
import { invokeRealtime, useRealtimeEvent } from '@/features/comms/realtime';
import { Composer } from '@/features/comms/Composer';
import { useTranslation } from '@/i18n';

// M81: one conversation with a shop — older messages when scrolling up, text / photo / product / order cards,
// "Đã gửi / Đã xem", live messages over SignalR, failed sends kept with "Gửi lại". Banned words are masked by the server.

interface Pending {
  tempId: string;
  input: SendInput;
  localUri?: string;
  status: 'sending' | 'failed';
  error?: string;
}

type Row = { kind: 'message'; m: ChatMessage } | { kind: 'pending'; p: Pending };

let tempSeq = 0;

/** Shrinks a photo before upload (3G): longest side 1280px, JPEG 70%. */
async function compress(asset: ImagePicker.ImagePickerAsset): Promise<string> {
  const ctx = ImageManipulator.manipulate(asset.uri);
  if (asset.width > 1280 || asset.height > 1280) ctx.resize(asset.width >= asset.height ? { width: 1280 } : { height: 1280 });
  const image = await ctx.renderAsync();
  const saved = await image.saveAsync({ compress: 0.7, format: SaveFormat.JPEG });
  return saved.uri;
}

export default function ChatThreadScreen() {
  const { t } = useTranslation();
  const { id, productId } = useLocalSearchParams<{ id: string; productId?: string }>();
  const { status } = useAuth();
  const chatOn = useFeature('chat');
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const conversations = useQuery({ queryKey: CONVERSATIONS_KEY, queryFn: chatApi.list, enabled: signedIn && chatOn });
  const conversation = conversations.data?.items.find((c) => c.id === id) ?? null;

  const [messages, setMessages] = useState<ChatMessage[]>([]); // newest first
  const [pending, setPending] = useState<Pending[]>([]); // newest first
  const [loaded, setLoaded] = useState(false);
  const [loadError, setLoadError] = useState<unknown>(null);
  const [more, setMore] = useState(false);
  const [loadingOlder, setLoadingOlder] = useState(false);
  const [typing, setTyping] = useState(false);
  const [offerProduct, setOfferProduct] = useState(productId ?? null);
  const lastTyping = useRef(0);
  const typingTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const markRead = useCallback(() => {
    void chatApi.read(id).then(() => {
      void queryClient.invalidateQueries({ queryKey: CONVERSATIONS_KEY });
      void queryClient.invalidateQueries({ queryKey: CHAT_UNREAD_KEY });
    }).catch(() => undefined);
  }, [id, queryClient]);

  const load = useCallback(async () => {
    setLoadError(null);
    try {
      const list = await chatApi.messages(id);
      setMessages(list);
      setMore(list.length === MESSAGE_PAGE);
      setLoaded(true);
      markRead();
    } catch (e) {
      setLoadError(e);
    }
  }, [id, markRead]);

  useEffect(() => {
    if (signedIn && chatOn) void load();
  }, [load, signedIn, chatOn]);
  useEffect(() => () => {
    if (typingTimer.current) clearTimeout(typingTimer.current);
  }, []);

  const addMessage = (m: ChatMessage) => setMessages((list) => (list.some((x) => x.id === m.id) ? list : [m, ...list]));

  useRealtimeEvent<ChatMessage>('chat.message', (m) => {
    if (m.conversationId !== id) return;
    addMessage(m);
    setTyping(false);
    if (m.senderRole !== 'Buyer') markRead();
  }, signedIn && chatOn);
  useRealtimeEvent<{ conversationId: string; side: string; at: string }>('chat.read', (e) => {
    if (e.conversationId !== id || e.side !== 'Shop') return;
    setMessages((list) => list.map((m) => (m.senderRole === 'Buyer' && !m.readAt ? { ...m, readAt: e.at } : m)));
  }, signedIn && chatOn);
  useRealtimeEvent<{ conversationId: string; side: string }>('chat.typing', (e) => {
    if (e.conversationId !== id || e.side !== 'Shop') return;
    setTyping(true);
    if (typingTimer.current) clearTimeout(typingTimer.current);
    typingTimer.current = setTimeout(() => setTyping(false), 3_000);
  }, signedIn && chatOn);

  const older = async () => {
    const oldest = messages[messages.length - 1];
    if (!more || loadingOlder || !oldest) return;
    setLoadingOlder(true);
    try {
      const list = await chatApi.messages(id, oldest.createdAt);
      setMessages((cur) => [...cur, ...list.filter((m) => !cur.some((x) => x.id === m.id))]);
      setMore(list.length === MESSAGE_PAGE);
    } catch {
      // Scrolling up again retries
    } finally {
      setLoadingOlder(false);
    }
  };

  const patch = (tempId: string, change: Partial<Pending>) =>
    setPending((list) => list.map((p) => (p.tempId === tempId ? { ...p, ...change } : p)));

  const deliver = async (p: Pending): Promise<boolean> => {
    patch(p.tempId, { status: 'sending', error: undefined });
    try {
      let input = p.input;
      if (p.localUri && !input.imageAssetId) {
        const asset = await chatApi.uploadImage(p.localUri);
        input = { type: 'Image', imageAssetId: asset.id };
        // A retry after a failed send does not upload the photo again
        patch(p.tempId, { input });
      }
      const m = await chatApi.send(id, input);
      setPending((list) => list.filter((x) => x.tempId !== p.tempId));
      addMessage(m);
      void queryClient.invalidateQueries({ queryKey: CONVERSATIONS_KEY });
      return true;
    } catch (e) {
      patch(p.tempId, { status: 'failed', error: errorMessage(e) });
      return false;
    }
  };

  const queue = (input: SendInput, localUri?: string) => {
    const p: Pending = { tempId: `tmp-${++tempSeq}`, input, localUri, status: 'sending' };
    setPending((list) => [p, ...list]);
    return deliver(p);
  };

  const pickPhoto = async () => {
    const permission = await ImagePicker.requestMediaLibraryPermissionsAsync();
    if (!permission.granted) {
      Alert.alert(t('comms.thread.photoPermissionTitle'), t('comms.thread.photoPermissionBody'));
      return;
    }
    const result = await ImagePicker.launchImageLibraryAsync({ mediaTypes: ['images'], quality: 1 });
    const asset = result.canceled ? null : result.assets[0];
    if (!asset) return;
    try {
      void queue({ type: 'Image' }, await compress(asset));
    } catch {
      Alert.alert(t('comms.thread.photoReadErrorTitle'), t('comms.thread.photoReadErrorBody'));
    }
  };

  const onType = () => {
    if (Date.now() - lastTyping.current < 2_000) return;
    lastTyping.current = Date.now();
    invokeRealtime('Typing', id);
  };

  const title = conversation?.shopName ?? t('comms.thread.defaultTitle');
  const header = (
    <Stack.Screen
      options={{
        title,
        headerRight: conversation
          ? () => (
            <Pressable onPress={() => router.push(`/shop/${conversation.shopSlug}` as never)} style={s.headerBtn} accessibilityRole="button" testID="chat-view-shop">
              <Text style={{ color: colors.primary, fontWeight: '600' }}>{t('comms.thread.viewShop')}</Text>
            </Pressable>
          )
          : undefined,
      }}
    />
  );
  if (!chatOn) return <>{header}<Empty text={t('comms.chat.disabled')} /></>;
  if (!signedIn) {
    return (
      <>{header}
        <Empty text={t('comms.chat.loginPrompt')}>
          <Button title={t('comms.chat.login')} onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} />
        </Empty>
      </>
    );
  }
  if (loadError) return <>{header}<ErrorView error={loadError} onRetry={() => void load()} /></>;
  if (!loaded) return <>{header}<Loading /></>;

  const rows: Row[] = [...pending.map((p): Row => ({ kind: 'pending', p })), ...messages.map((m): Row => ({ kind: 'message', m }))];
  const lastMineId = messages.find((m) => m.senderRole === 'Buyer')?.id;

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined} keyboardVerticalOffset={Platform.OS === 'ios' ? 100 : 0}>
      {header}
      {conversation?.blockedByBuyer && <Text style={s.notice}>{t('comms.thread.blocked')}</Text>}
      <FlatList
        testID="chat-messages"
        inverted
        data={rows}
        keyExtractor={(r) => (r.kind === 'message' ? r.m.id : r.p.tempId)}
        onEndReached={() => void older()}
        onEndReachedThreshold={0.3}
        contentContainerStyle={{ padding: space.md, gap: space.sm }}
        ListHeaderComponent={typing ? <Text style={s.typing} testID="chat-typing">{t('comms.thread.typing')}</Text> : undefined}
        ListFooterComponent={loadingOlder ? <ActivityIndicator color={colors.primary} style={{ margin: space.md }} /> : undefined}
        ListEmptyComponent={<Text style={[ui.muted, { transform: [{ scaleY: -1 }] }]}>{t('comms.thread.empty')}</Text>}
        renderItem={({ item }) => item.kind === 'message'
          ? <MessageBubble m={item.m} status={item.m.id === lastMineId ? (item.m.readAt ? t('comms.thread.seen') : t('comms.thread.sent')) : null} />
          : <PendingBubble p={item.p} onRetry={() => void deliver(item.p)}
              onDiscard={() => setPending((list) => list.filter((x) => x.tempId !== item.p.tempId))} />}
      />
      {offerProduct && (
        <View style={s.offer}>
          <Text style={{ flex: 1, color: colors.text }}>{t('comms.thread.offerProduct')}</Text>
          <Button title={t('comms.thread.sendProduct')} testID="chat-send-product" onPress={() => {
            setOfferProduct(null);
            void queue({ type: 'Product', productId: offerProduct });
          }} />
          <Pressable onPress={() => setOfferProduct(null)} style={s.headerBtn} accessibilityRole="button" accessibilityLabel={t('comms.thread.skip')}>
            <Text style={{ color: colors.muted }}>{t('comms.thread.skip')}</Text>
          </Pressable>
        </View>
      )}
      <Composer onSend={(text) => { void queue({ type: 'Text', text }); return true; }} onPhoto={() => void pickPhoto()} onType={onType} />
    </KeyboardAvoidingView>
  );
}

function MessageContent({ m }: { m: ChatMessage }) {
  const { t } = useTranslation();
  switch (m.type) {
    case 'Image': {
      const url = payloadText(m, 'url');
      return (
        <Pressable onPress={() => url && void Linking.openURL(url)} accessibilityLabel={t('comms.thread.imageLabel')}>
          <Image source={url || null} style={s.photo} contentFit="cover" cachePolicy="disk" />
        </Pressable>
      );
    }
    case 'Product': {
      const pid = payloadText(m, 'productId');
      return (
        <Pressable style={s.card} onPress={() => pid && router.push(`/product/${pid}` as never)} testID="chat-product-card" accessibilityRole="link">
          <Image source={payloadText(m, 'imageUrl') || null} style={s.cardImg} contentFit="cover" cachePolicy="disk" />
          <View style={{ flex: 1 }}>
            <Text numberOfLines={2} style={{ color: colors.text, fontWeight: '600' }}>{payloadText(m, 'name') || m.body}</Text>
            <Text style={ui.price}>{formatPrice(Number(payloadText(m, 'price') || 0))}</Text>
          </View>
        </Pressable>
      );
    }
    case 'Order': {
      const code = payloadText(m, 'code');
      return (
        <Pressable style={s.card} onPress={() => code && router.push(`/don-hang/${code}` as never)} testID="chat-order-card" accessibilityRole="link">
          <View style={{ flex: 1 }}>
            <Text style={{ color: colors.text, fontWeight: '600' }}>{t('comms.thread.orderCard', { code })}</Text>
            <Text style={{ color: colors.muted }}>{payloadText(m, 'status')} · {formatPrice(Number(payloadText(m, 'total') || 0))}</Text>
          </View>
        </Pressable>
      );
    }
    case 'Voucher':
      return (
        <View style={s.card}>
          <View style={{ flex: 1 }}>
            <Text style={{ color: colors.text, fontWeight: '600' }}>{t('comms.thread.voucherCard', { code: payloadText(m, 'code') })}</Text>
            <Text style={{ color: colors.muted }}>{payloadText(m, 'name')}</Text>
          </View>
        </View>
      );
    default:
      return <Text style={s.text}>{m.body}</Text>;
  }
}

function MessageBubble({ m, status }: { m: ChatMessage; status: string | null }) {
  const { t } = useTranslation();
  const mine = m.senderRole === 'Buyer';
  if (m.senderRole === 'System') return <Text style={s.system}>{m.body}</Text>;
  return (
    <View style={[s.wrap, mine ? s.right : s.left]} testID="chat-message">
      {m.flagged && (
        <Text style={s.warning}>{t('comms.thread.flagged')}</Text>
      )}
      <View style={[s.bubble, mine ? s.mine : s.theirs]}><MessageContent m={m} /></View>
      <Text style={s.meta}>{formatDateTime(m.createdAt).slice(11)} {status ? `· ${status}` : ''}</Text>
    </View>
  );
}

function PendingBubble({ p, onRetry, onDiscard }: { p: Pending; onRetry: () => void; onDiscard: () => void }) {
  const { t } = useTranslation();
  const preview = p.localUri
    ? <Image source={p.localUri} style={s.photo} contentFit="cover" />
    : <Text style={s.text}>{p.input.type === 'Product' ? t('comms.thread.pendingProduct') : p.input.text}</Text>;
  return (
    <View style={[s.wrap, s.right]} testID="chat-pending">
      <View style={[s.bubble, s.mine, { opacity: p.status === 'sending' ? 0.6 : 1 }]}>{preview}</View>
      {p.status === 'sending' ? <Text style={s.meta}>{t('comms.thread.sending')}</Text> : (
        <View style={{ alignItems: 'flex-end' }}>
          <Text style={[s.meta, { color: colors.primary }]}>{p.error ?? t('comms.thread.sendFailed')}</Text>
          <View style={{ flexDirection: 'row', gap: space.sm }}>
            <Pressable onPress={onDiscard} style={s.retry} accessibilityRole="button" testID="chat-discard">
              <Text style={{ color: colors.muted }}>{t('comms.thread.discard')}</Text>
            </Pressable>
            <Pressable onPress={onRetry} style={s.retry} accessibilityRole="button" testID="chat-retry">
              <Text style={{ color: colors.primary, fontWeight: '700' }}>{t('comms.thread.retry')}</Text>
            </Pressable>
          </View>
        </View>
      )}
    </View>
  );
}

const s = StyleSheet.create({
  headerBtn: { minHeight: 48, minWidth: 48, justifyContent: 'center', paddingHorizontal: space.sm },
  notice: { backgroundColor: colors.primarySoft, color: colors.text, padding: space.md },
  wrap: { maxWidth: '82%', gap: 2 },
  left: { alignSelf: 'flex-start' },
  right: { alignSelf: 'flex-end', alignItems: 'flex-end' },
  bubble: { borderRadius: 12, padding: space.sm, overflow: 'hidden' },
  mine: { backgroundColor: '#FFE3D9' },
  theirs: { backgroundColor: colors.surface },
  text: { fontSize: 16, color: colors.text },
  meta: { fontSize: 12, color: colors.muted },
  system: { alignSelf: 'center', color: colors.muted, fontSize: 13, textAlign: 'center', paddingHorizontal: space.lg },
  warning: { color: colors.warning, fontSize: 12 },
  photo: { width: 200, height: 200, borderRadius: 8, backgroundColor: colors.bg },
  card: { flexDirection: 'row', gap: space.sm, alignItems: 'center', backgroundColor: colors.surface, borderRadius: 8, padding: space.sm, minHeight: 48, minWidth: 220 },
  cardImg: { width: 56, height: 56, borderRadius: 4, backgroundColor: colors.bg },
  typing: { color: colors.muted, fontStyle: 'italic' },
  offer: { flexDirection: 'row', alignItems: 'center', gap: space.sm, padding: space.sm, backgroundColor: colors.primarySoft },
  retry: { minHeight: 48, minWidth: 48, justifyContent: 'center', alignItems: 'center', paddingHorizontal: space.sm },
});
