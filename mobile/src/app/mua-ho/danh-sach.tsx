import { useCallback, useEffect, useRef, useState } from 'react';
import { Alert, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/lib/api';
import { cart, checkout, union } from '@/lib/endpoints';
import { formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { checkoutApi, newIdempotencyKey } from '@/features/orders/api';
import { loadReceiver, receiverAddressFor, RECEIVER_LABEL, type ProxyReceiver } from '@/features/orders/proxyReceiver';
import type { Cart, CheckoutRequest, UnionMember } from '@/lib/types';

// M73 – Mua hộ theo danh sách (UC53 "đặt hộ gộp nhiều đoàn viên – mỗi đoàn viên một đơn"), same logic as web/src/lib/proxyBatch.ts:
// the lines ticked in the officer's cart are bought once for each member chosen, as separate proxy checkouts, in turn.
// Placing empties the ticked lines, so they are put back before the next member. With the members' e-gift vouchers,
// each member gets their own OTP and reads it out. The list and the progress are kept on the phone (draft) to resume later.

interface BatchLine { skuId: string; quantity: number }
interface DraftMember { userId: string; fullName: string; maskedPhone: string | null; giftBalance: number }
type MemberState =
  | { state: 'pending' }
  | { state: 'otp'; maskedPhone: string; total: number }
  | { state: 'done'; codes: string[]; total: number }
  | { state: 'error'; error: string; network: boolean };
interface Draft {
  batchKey: string;
  members: DraftMember[];
  lines: BatchLine[] | null; // null = still choosing
  useGift: boolean;
  results: Record<string, MemberState>;
  attempts: Record<string, number>;
}

const DRAFT_KEY = 'proxy-batch-draft';
const emptyDraft = (): Draft => ({ batchKey: newIdempotencyKey(), members: [], lines: null, useGift: false, results: {}, attempts: {} });

const tickedLines = (c: Cart): BatchLine[] => c.shops.flatMap((s) => s.lines.filter((l) => l.isSelected).map((l) => ({ skuId: l.skuId, quantity: l.quantity })));

/** The ticked lines of the cart become exactly `lines` again (after an order removed them, or a failure left them). */
async function restoreLines(lines: BatchLine[]) {
  const current = await cart.get();
  const present = new Map(current.shops.flatMap((s) => s.lines).map((l) => [l.skuId, l]));
  for (const line of lines) {
    const l = present.get(line.skuId);
    if (!l) await cart.add(line.skuId, line.quantity);
    else if (l.quantity !== line.quantity || !l.isSelected) await cart.update(line.skuId, { quantity: line.quantity, selected: true });
  }
}

export default function ProxyBatchScreen() {
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<Draft | null>(null);
  const draftRef = useRef<Draft | null>(null);
  const pendingRef = useRef<{ userId: string; request: CheckoutRequest; total: number } | null>(null);
  const [running, setRunning] = useState(false);
  const [otp, setOtp] = useState('');
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const [receiver, setReceiver] = useState<ProxyReceiver | null>(null);

  const me = useQuery({ queryKey: ['union-me'], queryFn: union.me });
  const members = useQuery({ queryKey: ['union-members', search], queryFn: () => union.members(search, 1), enabled: me.data?.isOfficer === true && !draft?.lines });
  const cartQuery = useQuery({ queryKey: ['cart'], queryFn: cart.get, enabled: !draft?.lines });

  const commit = useCallback((d: Draft) => {
    draftRef.current = d;
    setDraft(d);
    void AsyncStorage.setItem(DRAFT_KEY, JSON.stringify(d));
  }, []);
  const setResult = (userId: string, r: MemberState) => {
    const d = draftRef.current!;
    commit({ ...d, results: { ...d.results, [userId]: r } });
  };

  // Load the saved draft; an OTP that was waiting cannot be resumed (the quote is gone): that member starts again
  useEffect(() => {
    void (async () => {
      setReceiver(await loadReceiver());
      const raw = await AsyncStorage.getItem(DRAFT_KEY).catch(() => null);
      let d = emptyDraft();
      try { if (raw) d = JSON.parse(raw) as Draft; } catch { /* broken draft: start over */ }
      const results = Object.fromEntries(Object.entries(d.results).map(([k, v]) => [k, v.state === 'otp' ? { state: 'pending' as const } : v]));
      commit({ ...d, results });
    })();
  }, [commit]);

  const keyFor = (d: Draft, userId: string) => `${d.batchKey}-${userId}-${d.attempts[userId] ?? 0}`;

  const fail = (userId: string, e: unknown) =>
    setResult(userId, { state: 'error', error: e instanceof Error && !(e instanceof ApiError) ? e.message : errorMessage(e), network: e instanceof ApiError && e.status === 0 });

  /** Members in turn; stops at the first one waiting for their OTP. */
  const runNext = async () => {
    setRunning(true);
    try {
      for (;;) {
        const d = draftRef.current!;
        const m = d.members.find((x) => (d.results[x.userId]?.state ?? 'pending') === 'pending');
        if (!m || !d.lines) break;
        try {
          await restoreLines(d.lines);
          const base: CheckoutRequest = {
            addressId: await receiverAddressFor(m.userId, receiver ?? { mode: 'member', addressId: null, label: null }),
            shops: [], platformVoucherCode: null, freeshipVoucherCode: null, useCoins: false,
            paymentMethod: d.useGift ? 'GiftVoucher' : 'Cod', giftVoucherIds: null, proxyForUserId: m.userId,
          };
          const quote = await checkoutApi.quote(base);
          if (!quote.canPlace) throw new Error(quote.problems[0] ?? 'Không đặt được đơn.');
          if (d.useGift && quote.paymentMethod !== 'GiftVoucher') throw new Error('Đoàn viên không có phiếu quà tặng dùng được cho các sản phẩm này.');
          const request: CheckoutRequest = {
            ...base,
            addressId: base.addressId ?? quote.address?.id ?? null,
            shops: quote.shops.map((s) => ({ shopId: s.shopId, carrierCode: s.carrierCode, voucherCode: null, note: null })),
          };
          if (d.useGift) {
            const sent = await checkout.giftOtp(m.userId);
            pendingRef.current = { userId: m.userId, request, total: quote.grandTotal };
            setOtp('');
            setResult(m.userId, { state: 'otp', maskedPhone: sent.data.maskedPhone, total: quote.grandTotal });
            return;
          }
          const placed = await checkoutApi.place(keyFor(d, m.userId), request, quote.grandTotal, null);
          setResult(m.userId, { state: 'done', codes: placed.orders.map((o) => o.code), total: placed.grandTotal });
        } catch (e) {
          fail(m.userId, e);
        }
      }
      void queryClient.invalidateQueries({ queryKey: ['cart'] });
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      void queryClient.invalidateQueries({ queryKey: ['union-orders'] });
    } finally {
      setRunning(false);
    }
  };

  const confirmOtp = async () => {
    const p = pendingRef.current;
    const d = draftRef.current;
    if (!p || !d) return;
    setRunning(true);
    let ticket: string;
    try {
      ticket = (await checkout.giftVerify(otp, p.userId)).ticket;
    } catch (e) {
      // A wrong or expired code: stay on this member so the officer can ask again (or skip)
      Alert.alert('Mã OTP', errorMessage(e));
      setRunning(false);
      return;
    }
    try {
      const placed = await checkoutApi.place(keyFor(d, p.userId), p.request, p.total, ticket);
      setResult(p.userId, { state: 'done', codes: placed.orders.map((o) => o.code), total: placed.grandTotal });
    } catch (e) {
      fail(p.userId, e);
    }
    pendingRef.current = null;
    await runNext();
  };

  const skipOtp = () => {
    const p = pendingRef.current;
    if (!p) return;
    pendingRef.current = null;
    setResult(p.userId, { state: 'error', error: 'Đã bỏ qua (chưa có mã OTP).', network: false });
    void runNext();
  };

  const retry = (userId: string) => {
    const d = draftRef.current!;
    const r = d.results[userId];
    // A network failure may have placed the order: the same key never places it twice. Otherwise a new attempt gets a new key.
    const attempts = r?.state === 'error' && !r.network ? { ...d.attempts, [userId]: (d.attempts[userId] ?? 0) + 1 } : d.attempts;
    commit({ ...d, attempts, results: { ...d.results, [userId]: { state: 'pending' } } });
    void runNext();
  };

  const discard = () => Alert.alert('Xoá danh sách', 'Xoá danh sách đoàn viên và tiến trình đã lưu?', [
    { text: 'Không', style: 'cancel' },
    { text: 'Xoá', style: 'destructive', onPress: () => { pendingRef.current = null; commit(emptyDraft()); } },
  ]);

  if (me.isPending || !draft) return <Loading />;
  if (me.isError) return <ErrorView error={me.error} onRetry={() => void me.refetch()} />;
  if (!me.data.isOfficer) return <Empty text="Chức năng dành cho cán bộ công đoàn cơ sở." />;

  const toggle = (m: UnionMember) => {
    const has = draft.members.some((x) => x.userId === m.userId);
    commit({ ...draft, members: has ? draft.members.filter((x) => x.userId !== m.userId)
      : [...draft.members, { userId: m.userId, fullName: m.fullName, maskedPhone: m.maskedPhone, giftBalance: m.giftBalance }] });
  };

  // ----- step 1: choose members, use the ticked cart lines -----
  if (!draft.lines) {
    const lines = cartQuery.data ? tickedLines(cartQuery.data) : [];
    const ticked = cartQuery.data?.shops.flatMap((s) => s.lines.filter((l) => l.isSelected)) ?? [];
    return (
      <View style={{ flex: 1 }}>
        <Stack.Screen options={{ title: 'Mua hộ theo danh sách' }} />
        <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
          <View style={ui.card}>
            <Text style={ui.title}>1. Sản phẩm (đang chọn trong giỏ hàng)</Text>
            {cartQuery.isPending ? <Loading /> : ticked.length === 0
              ? <Text style={s.small}>Chưa chọn sản phẩm nào. Vào giỏ hàng, tích chọn sản phẩm muốn mua cho mọi người rồi quay lại.</Text>
              : ticked.map((l) => <Text key={l.skuId} style={{ marginTop: 4 }}>• {l.name}{l.variant ? ` (${l.variant})` : ''} × {l.quantity}</Text>)}
            <Button title="Mở giỏ hàng" variant="outline" onPress={() => router.push('/gio-hang')} style={{ marginTop: space.sm, minHeight: 48 }} />
          </View>

          <View style={ui.card}>
            <Text style={ui.title}>2. Đoàn viên đã chọn ({draft.members.length})</Text>
            {draft.members.map((m) => (
              <View key={m.userId} style={s.member}>
                <Text style={{ flex: 1 }}>{m.fullName}{m.maskedPhone ? ` · ${m.maskedPhone}` : ''}</Text>
                <Pressable onPress={() => commit({ ...draft, members: draft.members.filter((x) => x.userId !== m.userId) })} style={s.icon}
                  accessibilityRole="button" accessibilityLabel={`Bỏ ${m.fullName}`}>
                  <Ionicons name="close-circle-outline" size={24} color={colors.primary} />
                </Pressable>
              </View>
            ))}
            <View style={s.search}>
              <TextInput style={[ui.input, { flex: 1 }]} value={keyword} onChangeText={setKeyword} placeholder="Tên, số điện thoại hoặc mã đoàn viên"
                returnKeyType="search" onSubmitEditing={() => setSearch(keyword.trim())} accessibilityLabel="Tìm đoàn viên" testID="batch-member-search" />
              <Button title="Tìm" onPress={() => setSearch(keyword.trim())} style={{ minHeight: 48 }} />
            </View>
            {members.isPending ? <Loading /> : members.isError ? <ErrorView error={members.error} onRetry={() => void members.refetch()} /> :
              members.data.items.map((m) => {
                const on = draft.members.some((x) => x.userId === m.userId);
                return (
                  <Pressable key={m.userId} onPress={() => toggle(m)} style={s.member} accessibilityRole="checkbox" accessibilityState={{ checked: on }}
                    testID={`batch-member-${m.userId}`}>
                    <Ionicons name={on ? 'checkbox' : 'square-outline'} size={24} color={colors.primary} />
                    <View style={{ flex: 1 }}>
                      <Text style={{ fontWeight: '600' }}>{m.fullName}</Text>
                      <Text style={s.small}>{[m.maskedPhone, m.memberCode, m.giftCount > 0 ? `Phiếu quà tặng ${formatPrice(m.giftBalance)}` : null].filter(Boolean).join(' · ')}</Text>
                    </View>
                  </Pressable>
                );
              })}
          </View>

          <View style={ui.card}>
            <Text style={ui.title}>3. Thanh toán và người nhận</Text>
            {([[false, 'Thanh toán khi nhận hàng'], [true, 'Phiếu quà tặng của từng đoàn viên (mỗi người một mã OTP)']] as const).map(([gift, label]) => (
              <Pressable key={label} onPress={() => commit({ ...draft, useGift: gift })} style={[s.choice, draft.useGift === gift && s.choiceOn]}
                accessibilityRole="radio" accessibilityState={{ selected: draft.useGift === gift }} testID={`batch-pay-${gift ? 'gift' : 'cod'}`}>
                <Text>{label}</Text>
              </Pressable>
            ))}
            <Text style={[s.small, { marginTop: space.sm }]}>
              Người nhận: {receiver ? `${RECEIVER_LABEL[receiver.mode]}${receiver.label ? ` (${receiver.label})` : ''}` : '…'} — đổi ở màn "Mua hộ đoàn viên".
            </Text>
          </View>
        </ScrollView>
        <View style={s.bottom}>
          <Button title={`Bắt đầu đặt hộ ${draft.members.length} đoàn viên`} disabled={lines.length === 0 || draft.members.length === 0}
            onPress={() => commit({ ...draft, lines })} testID="batch-start" />
        </View>
      </View>
    );
  }

  // ----- step 2: progress -----
  const waiting = draft.members.find((m) => draft.results[m.userId]?.state === 'otp');
  const waitingState = waiting ? draft.results[waiting.userId] : undefined;
  const pendingCount = draft.members.filter((m) => (draft.results[m.userId]?.state ?? 'pending') === 'pending').length;
  const doneCount = draft.members.filter((m) => draft.results[m.userId]?.state === 'done').length;

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: 'Tiến trình mua hộ' }} />
      <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
        <View style={ui.card}>
          <Text style={ui.title}>Đã xong {doneCount}/{draft.members.length} đoàn viên</Text>
          <Text style={s.small}>{draft.useGift ? 'Thanh toán bằng phiếu quà tặng của từng đoàn viên' : 'Thanh toán khi nhận hàng'} · mỗi đoàn viên một đơn</Text>
          <Text style={s.small}>Danh sách được lưu trên máy, có thể đóng và quay lại sau.</Text>
        </View>

        {waiting && waitingState?.state === 'otp' && (
          <View style={[ui.card, { backgroundColor: colors.primarySoft }]} testID="batch-otp">
            <Text style={ui.title}>Chờ OTP: {waiting.fullName}</Text>
            <Text style={{ marginTop: 4 }}>Mã OTP đã gửi đến số của {waiting.fullName} ({waitingState.maskedPhone}), vui lòng nhờ họ đọc mã.</Text>
            <Text style={s.small}>Số tiền: {formatPrice(waitingState.total)}</Text>
            <TextInput style={[ui.input, { marginTop: space.sm }]} value={otp} onChangeText={setOtp} keyboardType="number-pad" maxLength={6}
              placeholder="Nhập 6 số" accessibilityLabel={`Mã OTP của ${waiting.fullName}`} testID="batch-otp-input" />
            <View style={s.row}>
              <Button title="Bỏ qua người này" variant="outline" onPress={skipOtp} disabled={running} style={{ flex: 1, minHeight: 48 }} />
              <Button title="Xác nhận và đặt" onPress={() => void confirmOtp()} loading={running} disabled={otp.length !== 6} style={{ flex: 1, minHeight: 48 }} testID="batch-otp-confirm" />
            </View>
          </View>
        )}

        {draft.members.map((m) => {
          const r = draft.results[m.userId] ?? { state: 'pending' as const };
          return (
            <View key={m.userId} style={[ui.card, s.progress]} testID={`batch-row-${m.userId}`}>
              <View style={{ flex: 1 }}>
                <Text style={{ fontWeight: '600' }}>{m.fullName}</Text>
                {r.state === 'done' && <Text style={{ color: colors.success }}>Đã xong · {r.codes.join(', ')} · {formatPrice(r.total)}</Text>}
                {r.state === 'otp' && <Text style={{ color: colors.warning }}>Chờ OTP</Text>}
                {r.state === 'pending' && <Text style={s.small}>{running ? 'Đang chờ…' : 'Chưa đặt'}</Text>}
                {r.state === 'error' && <Text style={{ color: colors.primary }}>Lỗi: {r.error}</Text>}
              </View>
              {r.state === 'done' && r.codes[0] && <Button title="Xem đơn" variant="outline" onPress={() => router.push(`/don-hang/${r.codes[0]}`)} style={{ minHeight: 48 }} />}
              {r.state === 'error' && <Button title="Thử lại" variant="outline" onPress={() => retry(m.userId)} disabled={running || !!waiting} style={{ minHeight: 48 }} />}
            </View>
          );
        })}
      </ScrollView>
      <View style={s.bottom}>
        {pendingCount > 0 && !waiting && (
          <Button title={doneCount === 0 ? 'Đặt hàng lần lượt' : 'Tiếp tục'} onPress={() => void runNext()} loading={running} testID="batch-run" />
        )}
        <View style={[s.row, { marginTop: pendingCount > 0 && !waiting ? space.sm : 0 }]}>
          <Button title="Đơn đã đặt hộ" variant="outline" onPress={() => router.push('/mua-ho/don-da-dat')} style={{ flex: 1, minHeight: 48 }} />
          <Button title="Danh sách mới" variant="outline" onPress={discard} disabled={running} style={{ flex: 1, minHeight: 48 }} testID="batch-discard" />
        </View>
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  small: { color: colors.muted, fontSize: 13 },
  search: { flexDirection: 'row', gap: space.sm, alignItems: 'center', marginTop: space.md },
  member: { flexDirection: 'row', alignItems: 'center', gap: space.md, minHeight: 48, borderBottomWidth: 1, borderBottomColor: colors.border },
  icon: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  choice: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, padding: space.md, marginTop: space.sm, minHeight: 48, justifyContent: 'center' },
  choiceOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  row: { flexDirection: 'row', gap: space.sm, marginTop: space.sm },
  progress: { flexDirection: 'row', alignItems: 'center', gap: space.sm, marginHorizontal: space.sm, borderRadius: 4 },
  bottom: { padding: space.md, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
});
