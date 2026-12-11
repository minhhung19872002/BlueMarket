import { useEffect, useMemo, useRef, useState } from 'react';
import { useSecureScreen } from '@/lib/secureScreen';
import { Alert, Modal, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '@/lib/api';
import { account, checkout, union } from '@/lib/endpoints';
import { proxyMember, useProxyMember } from '@/lib/proxyMember';
import { formatDate, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { VoucherPicker } from '@/components/VoucherPicker';
import { checkoutApi, newIdempotencyKey, type FullCheckoutRequest, type FullQuote, type PlacedResult } from '@/features/orders/api';
import { loadReceiver, receiverBody, typedReceiver, type TypedReceiver } from '@/features/orders/proxyReceiver';
import { carriedVoucher } from '@/features/orders/carriedVoucher';
import { ReceiverForm } from '@/features/orders/ReceiverForm';
import type { AuthUser, PaymentMethod } from '@/lib/types';
import i18n, { useTranslation } from '@/i18n';

type Picker = { kind: 'platform' } | { kind: 'freeship' } | { kind: 'shop'; shopId: string } | null;

/** Resolves with the buyer's answer to an Alert */
const ask = (title: string, message: string, ok: string) =>
  new Promise<boolean>((resolve) => Alert.alert(title, message, [
    { text: i18n.t('orders.checkout.review'), style: 'cancel', onPress: () => resolve(false) },
    { text: ok, onPress: () => resolve(true) },
  ], { cancelable: false }));

// M41 / M72 – Thanh toán (UC52, UC53): address, items per shop (shop voucher, note, expected delivery), platform voucher (M42),
// e-gift vouchers Công đoàn with the OTP sent to their owner (spec 7.1, 7.2), payment, totals; re-quoted right before placing.
// M43 – success: one order per shop. Every place request carries the Idempotency-Key.
export default function CheckoutScreen() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [addressId, setAddressId] = useState<string | null>(null);
  const [method, setMethod] = useState<PaymentMethod | null>(null);
  const [shopVouchers, setShopVouchers] = useState<Record<string, string | null>>({});
  const [notes, setNotes] = useState<Record<string, string>>({});
  // UC43: a code brought by "Mua ngay" from the voucher wallet starts applied
  const [market] = useState(() => carriedVoucher.takeMarket());
  const [platformCode, setPlatformCode] = useState<string | null>(market.platform);
  const [freeshipCode, setFreeshipCode] = useState<string | null>(market.freeship);
  const [giftIds, setGiftIds] = useState<string[] | null>(null);
  const [otp, setOtp] = useState('');
  const [otpPhone, setOtpPhone] = useState<string | null>(null);
  const [picker, setPicker] = useState<Picker>(null);
  const [addressOpen, setAddressOpen] = useState(false);
  // Q45: a receiver typed in for a proxy order (not in any address book)
  const [typed, setTypedState] = useState<TypedReceiver | null>(typedReceiver.get());
  const [receiverOpen, setReceiverOpen] = useState(false);
  const setTyped = (r: TypedReceiver | null) => { typedReceiver.set(r); setTypedState(r); };
  const [placed, setPlaced] = useState<{ result: PlacedResult; quote: FullQuote; forName: string | null } | null>(null);
  // One key per attempt: a double tap or a retry after a timeout never places twice; a refused price (409) gets a new one
  const key = useRef(newIdempotencyKey());

  // UC53: buying for a member — their addresses are offered too, their vouchers and their phone receive the OTP
  const proxy = useProxyMember();
  const forMemberId = proxy?.userId ?? null;
  const me = useQuery({ queryKey: ['me'], queryFn: () => api<AuthUser>('/account/me') });
  const addresses = useQuery({ queryKey: ['addresses'], queryFn: account.addresses });
  const memberAddresses = useQuery({ queryKey: ['union-member-addresses', forMemberId], queryFn: () => union.addresses(forMemberId!), enabled: !!forMemberId });

  // M71: the receiver chosen last time for proxy orders (member's default address, or one of the officer's)
  const preset = useRef(false);
  useEffect(() => {
    if (!forMemberId || preset.current || !memberAddresses.data || !addresses.data) return;
    preset.current = true;
    void loadReceiver().then((r) => {
      if (r.mode === 'member') {
        const a = memberAddresses.data.find((x) => x.isDefault) ?? memberAddresses.data[0];
        if (a) setAddressId((cur) => cur ?? a.id);
      } else if (r.addressId && addresses.data.some((x) => x.id === r.addressId)) {
        setAddressId((cur) => cur ?? r.addressId);
      }
    });
  }, [forMemberId, memberAddresses.data, addresses.data]);

  const request: FullCheckoutRequest = useMemo(() => ({
    addressId,
    receiver: forMemberId && typed ? receiverBody(typed) : null,
    shops: Object.entries(shopVouchers).map(([shopId, voucherCode]) => ({ shopId, voucherCode })),
    platformVoucherCode: platformCode,
    freeshipVoucherCode: freeshipCode,
    useCoins: false,
    paymentMethod: method ?? 'Cod',
    giftVoucherIds: method === 'GiftVoucher' ? giftIds : null,
    proxyForUserId: forMemberId,
  }), [addressId, shopVouchers, platformCode, freeshipCode, method, giftIds, forMemberId, typed]);
  const quote = useQuery({ queryKey: ['checkout-quote', request], queryFn: () => checkoutApi.quote(request), placeholderData: (prev) => prev, staleTime: 0 });
  // UC43: a shop voucher brought from the wallet goes on its shop once that shop is in the order
  useEffect(() => {
    const carried = (quote.data?.shops ?? []).flatMap((sh) => {
      if (shopVouchers[sh.shopId] !== undefined) return [];
      const code = carriedVoucher.takeShop(sh.shopId);
      return code ? [[sh.shopId, code] as const] : [];
    });
    if (carried.length > 0) setShopVouchers((prev) => ({ ...prev, ...Object.fromEntries(carried) }));
  }, [quote.data, shopVouchers]);

  // D11: no screenshots while the gift voucher OTP is on screen
  useSecureScreen(!!otpPhone);
  const resetOtp = () => { setOtp(''); setOtpPhone(null); };
  const sendOtp = useMutation({
    mutationFn: () => checkout.giftOtp(forMemberId),
    onSuccess: (r) => setOtpPhone(r.data.maskedPhone),
    onError: (e) => Alert.alert(t('orders.checkout.otpTitle'), errorMessage(e)),
  });

  const place = useMutation({
    mutationFn: async () => {
      const q = quote.data!;
      const body: FullCheckoutRequest = {
        ...request,
        paymentMethod: q.paymentMethod,
        // A typed receiver has no address id: the receiver itself is sent again
        addressId: request.receiver ? null : request.addressId ?? q.address?.id ?? null,
        shops: q.shops.map((s) => ({ shopId: s.shopId, carrierCode: s.carrierCode, voucherCode: shopVouchers[s.shopId] ?? null, note: notes[s.shopId]?.trim() || null })),
      };
      // Prices, stock and vouchers checked again right before placing; a change is shown and confirmed (M41)
      const fresh = await checkoutApi.quote(body);
      if (!fresh.canPlace) {
        queryClient.setQueryData(['checkout-quote', request], fresh);
        throw new Error(fresh.problems[0] ?? t('orders.checkout.changedReview'));
      }
      if (fresh.grandTotal !== q.grandTotal) {
        const ok = await ask(t('orders.checkout.changedTitle'),
          `${t('orders.checkout.changedTotals', { before: formatPrice(q.grandTotal), now: formatPrice(fresh.grandTotal) })}\n${fresh.problems.join('\n')}`.trim(),
          t('orders.checkout.placeAtNewPrice'));
        queryClient.setQueryData(['checkout-quote', request], fresh);
        if (!ok) return null;
      }
      const ticket = fresh.paymentMethod === 'GiftVoucher' ? (await checkout.giftVerify(otp, forMemberId)).ticket : null;
      const result = await checkoutApi.place(key.current, body, fresh.grandTotal, ticket);
      return { result, quote: fresh };
    },
    onSuccess: (r) => {
      if (!r) return;
      void queryClient.invalidateQueries({ queryKey: ['cart'] });
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      void queryClient.invalidateQueries({ queryKey: ['gift-vouchers-full'] });
      if (forMemberId) {
        void queryClient.invalidateQueries({ queryKey: ['union-orders'] });
        proxyMember.set(null);
      }
      setPlaced({ ...r, forName: r.quote.proxyFor?.fullName ?? null });
    },
    onError: (e) => {
      if (e instanceof ApiError && e.status === 409) { key.current = newIdempotencyKey(); resetOtp(); }
      Alert.alert(t('orders.checkout.placeFailed'), e instanceof ApiError ? errorMessage(e) : e instanceof Error ? e.message : errorMessage(e));
      void quote.refetch();
    },
  });

  if (placed) return <Success {...placed} />;
  if (quote.isPending) return <Loading />;
  if (quote.isError) return <ErrorView error={quote.error} onRetry={() => void quote.refetch()} />;
  const q = quote.data;
  const gift = q.paymentMethod === 'GiftVoucher';
  const chosenGifts = q.gift?.vouchers.filter((v) => v.selected) ?? [];
  const giftLeft = chosenGifts.reduce((n, v) => n + v.balance, 0) - (q.gift?.covered ?? 0);
  const toggleGift = (id: string) => {
    const ids = chosenGifts.map((v) => v.id);
    setGiftIds(ids.includes(id) ? ids.filter((x) => x !== id) : [...ids, id]);
  };
  const discount = q.shopDiscount + q.platformDiscount + q.shippingDiscount;
  const pickerShop = picker?.kind === 'shop' ? q.shops.find((s) => s.shopId === picker.shopId) : undefined;
  const ownerName = q.gift?.ownerName ?? q.proxyFor?.fullName ?? '';

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: q.proxyFor ? t('orders.checkout.titleProxy') : t('orders.checkout.title') }} />
      <ScrollView keyboardShouldPersistTaps="handled">
        {q.proxyFor && (
          <View style={[ui.card, { backgroundColor: colors.primarySoft }]} testID="checkout-proxy">
            <Text style={ui.title}>{t('orders.checkout.proxyHeading')}</Text>
            <Party label={t('orders.checkout.orderedBy')} value={me.data?.fullName ?? t('orders.checkout.me')} />
            <Party label={t('orders.checkout.proxyMember')} value={[q.proxyFor.fullName, q.proxyFor.maskedPhone, q.proxyFor.memberCode && t('orders.checkout.memberCode', { code: q.proxyFor.memberCode })].filter(Boolean).join(' · ')} />
            {!!q.proxyFor.unionName && <Party label={t('orders.checkout.unionUnit')} value={q.proxyFor.unionName} />}
            <Party label={t('orders.checkout.receiver')} value={q.address ? `${q.address.receiverName}` : t('orders.checkout.notChosen')} />
            <Button title={t('orders.checkout.buyForMyself')} variant="outline" onPress={() => { proxyMember.set(null); setAddressId(null); setTyped(null); resetOtp(); setGiftIds(null); }}
              style={{ marginTop: space.md }} testID="proxy-clear" />
          </View>
        )}

        <Pressable style={ui.card} onPress={() => setAddressOpen(true)} accessibilityRole="button" accessibilityLabel={t('orders.checkout.changeAddressA11y')} testID="checkout-address">
          <View style={s.rowCenter}>
            <Ionicons name="location-outline" size={22} color={colors.primary} />
            <Text style={[ui.title, { flex: 1 }]}>{t('orders.checkout.address')}</Text>
            <Text style={{ color: colors.primary }}>{t('orders.checkout.change')}</Text>
          </View>
          {q.address ? (
            <>
              <Text style={{ marginTop: 4, fontWeight: '600' }}>{q.address.receiverName} · {q.address.phone}</Text>
              <Text style={s.small}>{q.address.fullAddress}</Text>
            </>
          ) : <Text style={{ color: colors.warning, marginTop: 4 }}>{t('orders.checkout.noAddress')}</Text>}
        </Pressable>

        {q.shops.map((shop) => {
          const carrier = shop.shippingOptions.find((o) => o.code === shop.carrierCode) ?? shop.shippingOptions[0];
          return (
            <View key={shop.shopId} style={ui.card}>
              <Text style={ui.title}>{shop.shopName}</Text>
              {shop.lines.map((l) => (
                <View key={l.skuId} style={s.line}>
                  <Text style={{ flex: 1 }} numberOfLines={2}>{l.name}{l.variant ? ` (${l.variant})` : ''} × {l.quantity}</Text>
                  <Text>{formatPrice(l.unitPrice * l.quantity)}</Text>
                </View>
              ))}
              {carrier && <Text style={s.ship}>{t('orders.checkout.carrierLine', { carrier: carrier.name, fee: formatPrice(shop.shippingFee), date: formatDate(carrier.expectedDate) })}</Text>}
              {!!shop.expectedShipDate && <Text style={s.small}>{t('orders.checkout.shopShipsBy', { date: formatDate(shop.expectedShipDate) })}</Text>}
              <Pressable style={s.pick} onPress={() => setPicker({ kind: 'shop', shopId: shop.shopId })} accessibilityRole="button" testID={`shop-voucher-${shop.shopId}`}>
                <Ionicons name="pricetag-outline" size={18} color={colors.primary} />
                <Text style={{ flex: 1 }}>{t('orders.checkout.shopVoucher')}</Text>
                <Text style={{ color: shop.shopVoucher ? colors.success : colors.muted }}>
                  {shop.shopVoucher ? `-${formatPrice(shop.shopDiscount)}` : shop.shopVoucherOptions.some((o) => o.usable) ? t('orders.checkout.chooseCode') : t('orders.checkout.noneAvailable')}
                </Text>
              </Pressable>
              <TextInput style={[ui.input, { marginTop: space.sm }]} value={notes[shop.shopId] ?? ''} maxLength={200}
                onChangeText={(v) => setNotes((n) => ({ ...n, [shop.shopId]: v }))} placeholder={t('orders.checkout.notePlaceholder')}
                accessibilityLabel={t('orders.checkout.noteA11y', { shop: shop.shopName })} testID={`shop-note-${shop.shopId}`} />
            </View>
          );
        })}

        <View style={ui.card}>
          <Pressable style={s.pick} onPress={() => setPicker({ kind: 'platform' })} accessibilityRole="button" testID="platform-voucher">
            <Ionicons name="ticket-outline" size={18} color={colors.primary} />
            <Text style={{ flex: 1, fontWeight: '600' }}>{t('orders.checkout.platformVoucher')}</Text>
            <Text style={{ color: platformCode ? colors.success : colors.muted }}>{platformCode ? `${platformCode} · -${formatPrice(q.platformDiscount)}` : t('orders.checkout.chooseOrEnterCode')}</Text>
          </Pressable>
          {q.freeshipVouchers.length > 0 && (
            <Pressable style={s.pick} onPress={() => setPicker({ kind: 'freeship' })} accessibilityRole="button" testID="freeship-voucher">
              <Ionicons name="car-outline" size={18} color={colors.primary} />
              <Text style={{ flex: 1, fontWeight: '600' }}>{t('orders.checkout.freeshipVoucher')}</Text>
              <Text style={{ color: freeshipCode ? colors.success : colors.muted }}>{freeshipCode ? `-${formatPrice(q.shippingDiscount)}` : t('orders.checkout.choose')}</Text>
            </Pressable>
          )}
        </View>

        <View style={ui.card}>
          <Text style={ui.title}>{t('orders.checkout.paymentMethod')}</Text>
          {q.paymentMethods.filter((m) => m.code === 'Cod' || m.code === 'GiftVoucher' || m.available).map((m) => {
            const on = q.paymentMethod === m.code;
            return (
              <Pressable key={m.code} disabled={!m.available} onPress={() => { setMethod(m.code); resetOtp(); }}
                style={[s.choice, on && s.choiceOn, !m.available && { opacity: 0.5 }]} accessibilityRole="radio" accessibilityState={{ selected: on }}
                testID={`pay-${m.code}`}>
                <Text style={{ fontWeight: '600' }}>{m.name}</Text>
                {!!m.reason && <Text style={ui.muted}>{m.reason}</Text>}
              </Pressable>
            );
          })}
          {gift && q.gift && (
            <View style={{ marginTop: space.md }} testID="gift-section">
              <Text style={{ fontWeight: '600' }}>{t('orders.checkout.giftOf', { name: q.gift.ownerName })}</Text>
              {q.gift.vouchers.map((v) => (
                <Pressable key={v.id} disabled={!v.applies} onPress={() => { toggleGift(v.id); resetOtp(); }}
                  style={[s.choice, s.rowCenter, v.selected && s.choiceOn, !v.applies && { opacity: 0.5 }]}
                  accessibilityRole="checkbox" accessibilityState={{ checked: v.selected, disabled: !v.applies }} testID={`gift-option-${v.id}`}>
                  <Ionicons name={v.selected ? 'checkbox' : 'square-outline'} size={22} color={v.applies ? colors.primary : colors.border} />
                  <View style={{ flex: 1 }}>
                    <Text>{v.batchName} · {v.code}</Text>
                    <Text style={s.small}>{t('orders.checkout.giftBalance', { balance: formatPrice(v.balance), date: formatDate(v.expiresAt) })}</Text>
                    {!v.applies && !!v.reason && <Text style={{ color: colors.warning, fontSize: 13 }}>{v.reason}</Text>}
                  </View>
                </Pressable>
              ))}
              <Text style={{ marginTop: space.sm }}>{t('orders.checkout.giftCovered')}<Text style={ui.price}>{formatPrice(q.gift.covered)}</Text></Text>
              <Text style={s.small}>{t('orders.checkout.giftLeft', { amount: formatPrice(Math.max(0, giftLeft)) })}</Text>
              {q.gift.missing > 0 && <Text style={{ color: colors.warning }}>{t('orders.checkout.giftMissing', { amount: formatPrice(q.gift.missing) })}</Text>}
              {otpPhone ? (
                <>
                  <Text style={ui.label}>
                    {q.proxyFor ? t('orders.checkout.otpSentProxy', { name: ownerName, phone: otpPhone }) : t('orders.checkout.otpSent', { phone: otpPhone })}
                  </Text>
                  <TextInput style={ui.input} value={otp} onChangeText={setOtp} keyboardType="number-pad" maxLength={6} autoComplete="sms-otp"
                    textContentType="oneTimeCode" accessibilityLabel={t('orders.checkout.otpTitle')} testID="gift-otp" />
                  <Pressable onPress={() => sendOtp.mutate()} disabled={sendOtp.isPending} style={s.resend} accessibilityRole="button">
                    <Text style={{ color: colors.primary }}>{t('orders.checkout.resend')}</Text>
                  </Pressable>
                </>
              ) : (
                <Button title={t('orders.checkout.sendOtpTo', { to: q.proxyFor ? ownerName : q.gift.maskedPhone ?? t('orders.checkout.voucherOwner') })} variant="outline" loading={sendOtp.isPending}
                  onPress={() => sendOtp.mutate()} style={{ marginTop: space.md }} testID="gift-otp-send" />
              )}
            </View>
          )}
        </View>

        <View style={ui.card}>
          <Row label={t('orders.checkout.subtotal')} value={formatPrice(q.subtotal)} />
          <Row label={t('orders.checkout.shippingFee')} value={formatPrice(q.shippingFee)} />
          {q.shopDiscount > 0 && <Row label={t('orders.checkout.shopDiscount')} value={`-${formatPrice(q.shopDiscount)}`} />}
          {q.platformDiscount > 0 && <Row label={t('orders.checkout.platformDiscount')} value={`-${formatPrice(q.platformDiscount)}`} />}
          {q.shippingDiscount > 0 && <Row label={t('orders.checkout.shippingDiscount')} value={`-${formatPrice(q.shippingDiscount)}`} />}
          <Row label={t('orders.checkout.grandTotal')} value={formatPrice(q.grandTotal)} strong />
          {gift && q.gift && (
            <>
              <Row label={t('orders.checkout.giftDeduction')} value={`-${formatPrice(q.gift.covered)}`} />
              <Row label={t('orders.checkout.remaining')} value={formatPrice(Math.max(0, q.grandTotal - q.gift.covered))} />
            </>
          )}
          {discount > 0 && <Text style={{ color: colors.success, marginTop: 4 }}>{t('orders.checkout.youSave', { amount: formatPrice(discount) })}</Text>}
          {q.problems.map((p) => <Text key={p} style={{ color: colors.warning, marginTop: 4 }}>{p}</Text>)}
        </View>
      </ScrollView>
      <View style={s.bottom}>
        <Button
          title={t('orders.checkout.placeOrder', { total: formatPrice(q.grandTotal) })}
          onPress={() => place.mutate()}
          loading={place.isPending}
          disabled={!q.canPlace || quote.isFetching || (gift && otp.length !== 6)}
          style={{ flex: 1 }}
          testID="place-order"
        />
      </View>

      <VoucherPicker
        visible={picker !== null}
        title={picker?.kind === 'shop' ? t('orders.checkout.voucherOf', { shop: pickerShop?.shopName ?? 'shop' }) : picker?.kind === 'freeship' ? t('orders.checkout.freeshipVoucher') : t('orders.checkout.platformVoucher')}
        options={picker?.kind === 'shop' ? pickerShop?.shopVoucherOptions ?? [] : picker?.kind === 'freeship' ? q.freeshipVouchers : q.platformVouchers}
        selectedCode={picker?.kind === 'shop' ? shopVouchers[picker.shopId] ?? null : picker?.kind === 'freeship' ? freeshipCode : platformCode}
        onApply={(code) => {
          if (picker?.kind === 'shop') setShopVouchers((v) => ({ ...v, [picker.shopId]: code }));
          else if (picker?.kind === 'freeship') setFreeshipCode(code);
          else setPlatformCode(code);
        }}
        onClose={() => setPicker(null)}
        testID="voucher-picker"
      />

      <Modal visible={addressOpen} animationType="slide" presentationStyle="pageSheet" onRequestClose={() => setAddressOpen(false)}>
        <SafeAreaView style={{ flex: 1, backgroundColor: colors.bg }}>
          <View style={s.modalHead}>
            <Text style={[ui.title, { flex: 1 }]}>{t('orders.checkout.chooseAddress')}</Text>
            <Pressable onPress={() => setAddressOpen(false)} style={s.close} accessibilityRole="button" accessibilityLabel={t('orders.checkout.close')}>
              <Ionicons name="close" size={26} color={colors.text} />
            </Pressable>
          </View>
          <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
            {forMemberId && (memberAddresses.data ?? []).length > 0 && <Text style={s.group}>{t('orders.checkout.memberAddresses')}</Text>}
            {forMemberId && (memberAddresses.data ?? []).map((a) => (
              <AddressChoice key={a.id} on={!request.receiver && q.address?.id === a.id} title={`${a.receiverName}${a.maskedPhone ? ` · ${a.maskedPhone}` : ''}`}
                text={[a.street, a.wardName, a.provinceName].filter(Boolean).join(', ')} onPress={() => { setTyped(null); setAddressId(a.id); setAddressOpen(false); }} />
            ))}
            <Text style={s.group}>{forMemberId ? t('orders.checkout.myAddressesProxy') : t('orders.checkout.myAddresses')}</Text>
            {addresses.isPending ? <Loading /> : (addresses.data ?? []).map((a) => (
              <AddressChoice key={a.id} on={!request.receiver && q.address?.id === a.id} title={`${a.receiverName} · ${a.phone}${a.isDefault ? t('orders.checkout.defaultSuffix') : ''}`}
                text={[a.street, a.wardName, a.provinceName].filter(Boolean).join(', ')} onPress={() => { setTyped(null); setAddressId(a.id); setAddressOpen(false); }} />
            ))}
            {forMemberId && (
              <>
                <Text style={s.group}>{t('orders.checkout.otherReceiver')}</Text>
                {typed && (
                  <AddressChoice on={!!request.receiver} title={`${typed.receiverName} · ${typed.phone}`}
                    text={[typed.street, typed.wardName, typed.provinceName].filter(Boolean).join(', ')} onPress={() => setAddressOpen(false)} />
                )}
                <View style={{ paddingHorizontal: space.md, paddingTop: space.sm }}>
                  <Button title={typed ? t('orders.checkout.editOtherReceiver') : t('orders.checkout.enterOtherReceiver')} variant="outline" testID="checkout-receiver-other"
                    onPress={() => { setAddressOpen(false); setReceiverOpen(true); }} />
                </View>
              </>
            )}
            <View style={{ padding: space.md }}>
              <Button title={t('orders.checkout.addAddress')} variant="outline" testID="checkout-address-add"
                onPress={() => { setAddressOpen(false); router.push('/so-dia-chi/sua' as never); }} />
            </View>
          </ScrollView>
        </SafeAreaView>
      </Modal>
      {receiverOpen && (
        <ReceiverForm visible initial={typed} onClose={() => setReceiverOpen(false)}
          onDone={(r) => { setTyped(r); setReceiverOpen(false); }} />
      )}
    </View>
  );
}

/** M43 – Đặt hàng thành công: one order per shop, amounts, expected delivery */
function Success({ result, quote, forName }: { result: PlacedResult; quote: FullQuote; forName: string | null }) {
  const { t } = useTranslation();
  return (
    <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
      <Stack.Screen options={{ title: t('orders.checkout.success'), headerBackVisible: false }} />
      <View style={[ui.card, s.success]}>
        <Ionicons name="checkmark-circle" size={56} color={colors.success} />
        <Text style={[ui.title, { fontSize: 20 }]} testID="order-success">{t('orders.checkout.success')}</Text>
        {!!forName && <Text>{t('orders.checkout.proxyOrderFor', { name: forName })}</Text>}
        <Text style={s.small}>{t('orders.checkout.successTotal', { total: formatPrice(result.grandTotal) })}</Text>
      </View>
      {result.orders.map((o) => {
        const shop = quote.shops.find((s) => s.shopId === o.shopId);
        const carrier = shop?.shippingOptions.find((c) => c.code === shop.carrierCode) ?? shop?.shippingOptions[0];
        return (
          <View key={o.id} style={ui.card}>
            <View style={s.line}>
              <Text style={{ fontWeight: '700', flex: 1 }}>{o.shopName}</Text>
              <Text style={ui.price}>{formatPrice(o.grandTotal)}</Text>
            </View>
            <Text selectable>{t('orders.checkout.orderCode', { code: o.code })}</Text>
            {carrier && <Text style={s.ship}>{t('orders.checkout.expectedBy', { date: formatDate(carrier.expectedDate) })}</Text>}
            <Button title={t('orders.checkout.viewOrder')} variant="outline" onPress={() => router.replace(`/don-hang/${o.code}`)} style={{ marginTop: space.sm }}
              testID={`success-order-${o.code}`} />
          </View>
        );
      })}
      <View style={{ padding: space.md, gap: space.sm }}>
        {/* "Xem đơn mua" is the label the Maestro purchase flow taps */}
        <Button title={t('orders.checkout.viewOrders')} onPress={() => router.replace('/don-hang')} testID="success-orders" />
        <Button title={t('orders.checkout.continueShopping')} variant="outline" onPress={() => router.replace('/')} testID="success-continue" />
      </View>
    </ScrollView>
  );
}

const AddressChoice = ({ on, title, text, onPress }: { on: boolean; title: string; text: string; onPress: () => void }) => (
  <Pressable onPress={onPress} style={[ui.card, s.rowCenter, { marginHorizontal: space.sm, borderRadius: 4 }, on && s.choiceOn]}
    accessibilityRole="radio" accessibilityState={{ selected: on }}>
    <Ionicons name={on ? 'radio-button-on' : 'radio-button-off'} size={22} color={colors.primary} />
    <View style={{ flex: 1 }}>
      <Text style={{ fontWeight: '600' }}>{title}</Text>
      <Text style={s.small}>{text}</Text>
    </View>
  </Pressable>
);

const Party = ({ label, value }: { label: string; value: string }) => (
  <Text style={{ marginTop: 4 }}><Text style={{ color: colors.muted }}>{label}: </Text>{value}</Text>
);

const Row = ({ label, value, strong }: { label: string; value: string; strong?: boolean }) => (
  <View style={s.line}>
    <Text style={strong ? ui.title : undefined}>{label}</Text>
    <Text style={strong ? [ui.price, { fontSize: 18 }] : undefined}>{value}</Text>
  </View>
);

const s = StyleSheet.create({
  choice: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, padding: space.md, marginTop: space.sm, minHeight: 48 },
  choiceOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  rowCenter: { flexDirection: 'row', alignItems: 'center', gap: space.sm },
  line: { flexDirection: 'row', justifyContent: 'space-between', gap: space.md, marginTop: space.sm },
  ship: { marginTop: space.sm, color: colors.success },
  small: { color: colors.muted, fontSize: 13 },
  pick: { flexDirection: 'row', alignItems: 'center', gap: space.sm, minHeight: 48, borderTopWidth: 1, borderTopColor: colors.border, marginTop: space.sm },
  resend: { minHeight: 48, justifyContent: 'center', alignSelf: 'flex-start' },
  bottom: { padding: space.sm, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
  modalHead: { flexDirection: 'row', alignItems: 'center', paddingLeft: space.md, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  close: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  group: { paddingHorizontal: space.md, paddingTop: space.md, paddingBottom: space.xs, color: colors.muted, fontWeight: '600' },
  success: { alignItems: 'center', gap: space.xs, paddingVertical: space.xl },
});
