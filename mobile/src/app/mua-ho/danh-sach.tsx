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
import { checkoutApi, newIdempotencyKey, type FullCheckoutRequest } from '@/features/orders/api';
import { loadReceiver, receiverAddressFor, receiverBody, receiverLabel, typedReceiver, type ProxyReceiver, type TypedReceiver } from '@/features/orders/proxyReceiver';
import { ReceiverForm } from '@/features/orders/ReceiverForm';
import { useTranslation } from '@/i18n';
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
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<Draft | null>(null);
  const draftRef = useRef<Draft | null>(null);
  const pendingRef = useRef<{ userId: string; request: CheckoutRequest; total: number } | null>(null);
  const [running, setRunning] = useState(false);
  const [otp, setOtp] = useState('');
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const [receiver, setReceiver] = useState<ProxyReceiver | null>(null);
  // Q45: one receiver typed in for the whole list (e.g. the union office); kept in memory only, like at checkout
  const [typed, setTypedState] = useState<TypedReceiver | null>(typedReceiver.get());
  const setTyped = (r: TypedReceiver | null) => { typedReceiver.set(r); setTypedState(r); };
  const [receiverOpen, setReceiverOpen] = useState(false);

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
          const base: FullCheckoutRequest = {
            addressId: typed ? null : await receiverAddressFor(m.userId, receiver ?? { mode: 'member', addressId: null, label: null }),
            receiver: typed ? receiverBody(typed) : null,
            shops: [], platformVoucherCode: null, freeshipVoucherCode: null, useCoins: false,
            paymentMethod: d.useGift ? 'GiftVoucher' : 'Cod', giftVoucherIds: null, proxyForUserId: m.userId,
          };
          const quote = await checkoutApi.quote(base);
          if (!quote.canPlace) throw new Error(quote.problems[0] ?? t('orders.proxyBatch.cannotPlace'));
          if (d.useGift && quote.paymentMethod !== 'GiftVoucher') throw new Error(t('orders.proxyBatch.noUsableGift'));
          const request: FullCheckoutRequest = {
            ...base,
            addressId: base.receiver ? null : base.addressId ?? quote.address?.id ?? null,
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
      Alert.alert(t('orders.checkout.otpTitle'), errorMessage(e));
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
    setResult(p.userId, { state: 'error', error: t('orders.proxyBatch.skipped'), network: false });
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

  const discard = () => Alert.alert(t('orders.proxyBatch.discardTitle'), t('orders.proxyBatch.discardConfirm'), [
    { text: t('orders.cart.no'), style: 'cancel' },
    { text: t('orders.cart.remove'), style: 'destructive', onPress: () => { pendingRef.current = null; commit(emptyDraft()); } },
  ]);

  if (me.isPending || !draft) return <Loading />;
  if (me.isError) return <ErrorView error={me.error} onRetry={() => void me.refetch()} />;
  if (!me.data.isOfficer) return <Empty text={t('orders.proxyBatch.officerOnly')} />;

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
        <Stack.Screen options={{ title: t('orders.proxyBatch.title') }} />
        <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
          <View style={ui.card}>
            <Text style={ui.title}>{t('orders.proxyBatch.step1')}</Text>
            {cartQuery.isPending ? <Loading /> : ticked.length === 0
              ? <Text style={s.small}>{t('orders.proxyBatch.noLines')}</Text>
              : ticked.map((l) => <Text key={l.skuId} style={{ marginTop: 4 }}>• {l.name}{l.variant ? ` (${l.variant})` : ''} × {l.quantity}</Text>)}
            <Button title={t('orders.proxyBatch.openCart')} variant="outline" onPress={() => router.push('/gio-hang')} style={{ marginTop: space.sm, minHeight: 48 }} />
          </View>

          <View style={ui.card}>
            <Text style={ui.title}>{t('orders.proxyBatch.step2', { count: draft.members.length })}</Text>
            {draft.members.map((m) => (
              <View key={m.userId} style={s.member}>
                <Text style={{ flex: 1 }}>{m.fullName}{m.maskedPhone ? ` · ${m.maskedPhone}` : ''}</Text>
                <Pressable onPress={() => commit({ ...draft, members: draft.members.filter((x) => x.userId !== m.userId) })} style={s.icon}
                  accessibilityRole="button" accessibilityLabel={t('orders.proxyBatch.removeA11y', { name: m.fullName })}>
                  <Ionicons name="close-circle-outline" size={24} color={colors.primary} />
                </Pressable>
              </View>
            ))}
            <View style={s.search}>
              <TextInput style={[ui.input, { flex: 1 }]} value={keyword} onChangeText={setKeyword} placeholder={t('orders.proxyBuy.searchPlaceholder')}
                returnKeyType="search" onSubmitEditing={() => setSearch(keyword.trim())} accessibilityLabel={t('orders.proxyBuy.searchA11y')} testID="batch-member-search" />
              <Button title={t('orders.hub.search')} onPress={() => setSearch(keyword.trim())} style={{ minHeight: 48 }} />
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
                      <Text style={s.small}>{[m.maskedPhone, m.memberCode, m.giftCount > 0 ? t('orders.proxyBatch.giftBalance', { amount: formatPrice(m.giftBalance) }) : null].filter(Boolean).join(' · ')}</Text>
                    </View>
                  </Pressable>
                );
              })}
          </View>

          <View style={ui.card}>
            <Text style={ui.title}>{t('orders.proxyBatch.step3')}</Text>
            {([[false, t('orders.payment.Cod')], [true, t('orders.proxyBatch.payGift')]] as const).map(([gift, label]) => (
              <Pressable key={String(gift)} onPress={() => commit({ ...draft, useGift: gift })} style={[s.choice, draft.useGift === gift && s.choiceOn]}
                accessibilityRole="radio" accessibilityState={{ selected: draft.useGift === gift }} testID={`batch-pay-${gift ? 'gift' : 'cod'}`}>
                <Text>{label}</Text>
              </Pressable>
            ))}
            <Text style={[s.small, { marginTop: space.sm }]}>
              {typed
                ? t('orders.proxyBatch.typedReceiver', { name: typed.receiverName, phone: typed.phone })
                : t('orders.proxyBatch.receiver', { receiver: receiver ? `${receiverLabel(receiver.mode)}${receiver.label ? ` (${receiver.label})` : ''}` : '…' })}
            </Text>
            <Button title={typed ? t('orders.proxyBatch.editReceiver') : t('orders.proxyBatch.enterReceiver')} variant="outline"
              onPress={() => setReceiverOpen(true)} style={{ marginTop: space.sm }} testID="batch-receiver-other" />
            {typed && (
              <Button title={t('orders.proxyBatch.clearReceiver')} variant="outline" onPress={() => setTyped(null)}
                style={{ marginTop: space.xs }} testID="batch-receiver-clear" />
            )}
            {receiverOpen && (
              <ReceiverForm visible initial={typed} onClose={() => setReceiverOpen(false)}
                onDone={(r) => { setTyped(r); setReceiverOpen(false); }} />
            )}
          </View>
        </ScrollView>
        <View style={s.bottom}>
          <Button title={t('orders.proxyBatch.start', { count: draft.members.length })} disabled={lines.length === 0 || draft.members.length === 0}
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
      <Stack.Screen options={{ title: t('orders.proxyBatch.progressTitle') }} />
      <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
        <View style={ui.card}>
          <Text style={ui.title}>{t('orders.proxyBatch.doneOf', { done: doneCount, total: draft.members.length })}</Text>
          <Text style={s.small}>{draft.useGift ? t('orders.proxyBatch.paidByGift') : t('orders.payment.Cod')}{t('orders.proxyBatch.oneOrderEach')}</Text>
          <Text style={s.small}>{t('orders.proxyBatch.savedOnDevice')}</Text>
        </View>

        {waiting && waitingState?.state === 'otp' && (
          <View style={[ui.card, { backgroundColor: colors.primarySoft }]} testID="batch-otp">
            <Text style={ui.title}>{t('orders.proxyBatch.waitingOtpFor', { name: waiting.fullName })}</Text>
            <Text style={{ marginTop: 4 }}>{t('orders.proxyBatch.otpSent', { name: waiting.fullName, phone: waitingState.maskedPhone })}</Text>
            <Text style={s.small}>{t('orders.proxyBatch.amount', { amount: formatPrice(waitingState.total) })}</Text>
            <TextInput style={[ui.input, { marginTop: space.sm }]} value={otp} onChangeText={setOtp} keyboardType="number-pad" maxLength={6}
              placeholder={t('orders.proxyBatch.otpPlaceholder')} accessibilityLabel={t('orders.proxyBatch.otpA11y', { name: waiting.fullName })} testID="batch-otp-input" />
            <View style={s.row}>
              <Button title={t('orders.proxyBatch.skip')} variant="outline" onPress={skipOtp} disabled={running} style={{ flex: 1, minHeight: 48 }} />
              <Button title={t('orders.proxyBatch.confirm')} onPress={() => void confirmOtp()} loading={running} disabled={otp.length !== 6} style={{ flex: 1, minHeight: 48 }} testID="batch-otp-confirm" />
            </View>
          </View>
        )}

        {draft.members.map((m) => {
          const r = draft.results[m.userId] ?? { state: 'pending' as const };
          return (
            <View key={m.userId} style={[ui.card, s.progress]} testID={`batch-row-${m.userId}`}>
              <View style={{ flex: 1 }}>
                <Text style={{ fontWeight: '600' }}>{m.fullName}</Text>
                {r.state === 'done' && <Text style={{ color: colors.success }}>{t('orders.proxyBatch.done', { codes: r.codes.join(', '), total: formatPrice(r.total) })}</Text>}
                {r.state === 'otp' && <Text style={{ color: colors.warning }}>{t('orders.proxyBatch.waitingOtp')}</Text>}
                {r.state === 'pending' && <Text style={s.small}>{running ? t('orders.proxyBatch.waiting') : t('orders.proxyBatch.notPlaced')}</Text>}
                {r.state === 'error' && <Text style={{ color: colors.primary }}>{t('orders.proxyBatch.error', { error: r.error })}</Text>}
              </View>
              {r.state === 'done' && r.codes[0] && <Button title={t('orders.proxyBatch.viewOrder')} variant="outline" onPress={() => router.push(`/don-hang/${r.codes[0]}`)} style={{ minHeight: 48 }} />}
              {r.state === 'error' && <Button title={t('orders.proxyBatch.retry')} variant="outline" onPress={() => retry(m.userId)} disabled={running || !!waiting} style={{ minHeight: 48 }} />}
            </View>
          );
        })}
      </ScrollView>
      <View style={s.bottom}>
        {pendingCount > 0 && !waiting && (
          <Button title={doneCount === 0 ? t('orders.proxyBatch.run') : t('orders.proxyBatch.continue')} onPress={() => void runNext()} loading={running} testID="batch-run" />
        )}
        <View style={[s.row, { marginTop: pendingCount > 0 && !waiting ? space.sm : 0 }]}>
          <Button title={t('orders.proxyOrders.title')} variant="outline" onPress={() => router.push('/mua-ho/don-da-dat')} style={{ flex: 1, minHeight: 48 }} />
          <Button title={t('orders.proxyBatch.newList')} variant="outline" onPress={discard} disabled={running} style={{ flex: 1, minHeight: 48 }} testID="batch-discard" />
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
