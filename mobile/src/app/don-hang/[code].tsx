import { useState } from 'react';
import { Alert, Pressable, ScrollView, Share, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { formatDate, formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { CancelSheet } from '@/features/orders/CancelSheet';
import { ordersApi, paymentLabel, proxyLabel } from '@/features/orders/api';
import { useTranslation } from '@/i18n';

// M51 – Chi tiết đơn hàng (UC44–UC49, UC53 "theo dõi hành trình"): status, shipment journey + tracking number, receiver, items,
// payment breakdown, times; actions from the server: cancel / cancel request (M52), received, review (M54), return (M53), buy again, chat
export default function OrderDetailScreen() {
  const { t } = useTranslation();
  const { code } = useLocalSearchParams<{ code: string }>();
  const queryClient = useQueryClient();
  const [cancelOpen, setCancelOpen] = useState(false);
  const order = useQuery({ queryKey: ['order', code], queryFn: () => ordersApi.get(code) });
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['orders'] });
    void queryClient.invalidateQueries({ queryKey: ['order-counts'] });
    void order.refetch();
  };
  const act = useMutation({
    mutationFn: (fn: () => Promise<{ message: string }>) => fn(),
    onSuccess: (r) => { if (r.message) Alert.alert(t('orders.list.alertTitle'), r.message); refresh(); },
    onError: (e) => Alert.alert(t('orders.list.alertTitle'), errorMessage(e)),
  });

  if (order.isPending) return <Loading />;
  if (order.isError) return <ErrorView error={order.error} onRetry={() => void order.refetch()} />;
  const o = order.data;
  const forName = proxyLabel(o.proxy);
  const gift = o.paymentMethod === 'GiftVoucher';
  const trackingNo = o.shipment?.trackingNo;

  const received = () => Alert.alert(t('orders.actions.received'), t('orders.detail.receivedConfirm'), [
    { text: t('orders.actions.notYet'), style: 'cancel' },
    { text: t('orders.actions.receivedOk'), onPress: () => act.mutate(() => ordersApi.received(o.code)) },
  ]);
  const buyAgain = () => act.mutate(async () => {
    const r = await ordersApi.buyAgain(o.code);
    void queryClient.invalidateQueries({ queryKey: ['cart'] });
    router.push('/gio-hang');
    const skipped = r.data.skipped.length ? `\n${t('orders.actions.noLongerSold', { items: r.data.skipped.join(', ') })}` : '';
    return { message: `${r.message}${skipped}` };
  });

  return (
    <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
      <Stack.Screen options={{ title: t('orders.detail.title') }} />
      <View style={[ui.card, { backgroundColor: colors.primary }]}>
        <Text style={s.white} testID="order-status">{o.statusLabel}</Text>
        <Text style={{ color: '#fff' }} selectable>{t('orders.detail.code', { code: o.code })}</Text>
        {!!forName && <Text style={{ color: '#fff', fontWeight: '600' }}>{forName}</Text>}
        {!!o.autoCompleteAt && o.status === 'Delivered' && <Text style={{ color: '#fff' }}>{t('orders.detail.autoComplete', { date: formatDate(o.autoCompleteAt) })}</Text>}
      </View>

      {!!o.cancelReason && <View style={ui.card}><Text style={ui.title}>{t('orders.detail.cancelReason')}</Text><Text style={{ marginTop: 4 }}>{o.cancelReason}</Text></View>}
      {o.cancelRequest && o.cancelRequest.status === 'Pending' && (
        <View style={ui.card}>
          <Text style={{ color: colors.warning }}>{t('orders.detail.cancelRequested', { reason: o.cancelRequest.reason, date: formatDateTime(o.cancelRequest.dueAt) })}</Text>
        </View>
      )}
      {o.cancelRequest?.status === 'Rejected' && (
        <View style={ui.card}><Text style={{ color: colors.warning }}>{t('orders.detail.cancelRejected', { reason: o.cancelRequest.rejectReason ?? t('orders.detail.noReason') })}</Text></View>
      )}

      {o.shipment && (
        <View style={ui.card}>
          <Text style={ui.title}>{t('orders.detail.shipping')}</Text>
          <Text style={{ marginTop: 4 }}>{o.shipment.carrierName ?? o.carrierName ?? t('orders.detail.carrier')} · {o.shipment.statusLabel}</Text>
          <Text style={s.small}>{t('orders.checkout.expectedBy', { date: formatDate(o.shipment.expectedDeliveryAt) })}</Text>
          {!!trackingNo && (
            <View style={s.tracking}>
              <Text style={{ flex: 1 }} selectable>{t('orders.detail.trackingNo')}<Text style={{ fontWeight: '700' }}>{trackingNo}</Text></Text>
              <Pressable onPress={() => void Share.share({ message: trackingNo })} style={s.icon} accessibilityRole="button"
                accessibilityLabel={t('orders.detail.shareTracking')} testID="order-tracking-share">
                <Ionicons name="copy-outline" size={22} color={colors.primary} />
              </Pressable>
            </View>
          )}
          {o.shipment.events.slice().reverse().map((e, i) => (
            <View key={`${e.occurredAt}-${i}`} style={s.step}>
              <View style={[s.dot, i === 0 && { backgroundColor: colors.success }]} />
              <View style={{ flex: 1 }}>
                <Text style={i === 0 ? { fontWeight: '700' } : undefined}>{e.label}{e.description ? ` — ${e.description}` : ''}</Text>
                <Text style={s.small}>{[e.location, formatDateTime(e.occurredAt)].filter(Boolean).join(' · ')}</Text>
              </View>
            </View>
          ))}
        </View>
      )}

      <View style={ui.card}>
        <Text style={ui.title}>{forName ? t('orders.detail.receiverProxy') : t('orders.checkout.address')}</Text>
        <Text style={{ marginTop: 4 }}>{o.address.receiverName} · {o.address.phone}</Text>
        <Text style={[ui.muted, { textAlign: 'left' }]}>{o.address.fullAddress}</Text>
        {!!o.buyerNote && <Text style={[s.small, { marginTop: 4 }]}>{t('orders.detail.note', { note: o.buyerNote })}</Text>}
      </View>

      <View style={ui.card}>
        <View style={s.row}>
          <Pressable onPress={() => router.push(`/shop/${o.shopId}` as never)} style={s.shopLink} accessibilityRole="link" accessibilityLabel={t('orders.cart.viewShopA11y', { shop: o.shopName })}>
            <Text style={ui.title} numberOfLines={1}>{o.shopName} ›</Text>
          </Pressable>
          <Pressable onPress={() => router.push(`/chat/shop/${o.shopId}` as never)} style={s.chat} accessibilityRole="button" testID="order-chat">
            <Ionicons name="chatbubble-ellipses-outline" size={18} color={colors.primary} />
            <Text style={{ color: colors.primary }}>{t('orders.detail.chat')}</Text>
          </Pressable>
        </View>
        {o.items.map((i) => (
          <Pressable key={i.id} style={s.item} onPress={() => router.push(`/product/${i.productId}`)} accessibilityRole="link">
            <Image source={i.imageUrl} style={s.img} cachePolicy="disk" />
            <View style={{ flex: 1 }}>
              <Text numberOfLines={2}>{i.name}</Text>
              {!!i.variant && <Text style={[ui.muted, { textAlign: 'left' }]}>{i.variant}</Text>}
              <Text>{formatPrice(i.unitPrice)} × {i.quantity}</Text>
            </View>
          </Pressable>
        ))}
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>{t('orders.detail.payment')}</Text>
        <Row label={t('orders.checkout.subtotal')} value={formatPrice(o.subtotal)} />
        <Row label={t('orders.checkout.shippingFee')} value={formatPrice(o.shippingFee)} />
        {o.shopDiscount > 0 && <Row label={t('orders.checkout.shopDiscount')} value={`-${formatPrice(o.shopDiscount)}`} />}
        {o.platformDiscount > 0 && <Row label={t('orders.checkout.platformDiscount')} value={`-${formatPrice(o.platformDiscount)}`} />}
        {o.shippingDiscount > 0 && <Row label={t('orders.checkout.shippingDiscount')} value={`-${formatPrice(o.shippingDiscount)}`} />}
        {o.coinUsed > 0 && <Row label={t('orders.detail.coins')} value={`-${formatPrice(o.coinUsed)}`} />}
        {/* What the gift vouchers actually paid (older payloads without it: the whole order) */}
        {gift && <Row label={t('orders.detail.giftPaid')} value={`-${formatPrice(o.giftVoucherPaid ?? o.grandTotal)}`} />}
        {gift && (o.giftVoucherRefunded ?? 0) > 0 && <Row label={t('orders.detail.giftRefunded')} value={formatPrice(o.giftVoucherRefunded ?? 0)} />}
        <View style={s.line}>
          <Text style={ui.title}>{t('orders.detail.total')}</Text>
          <Text style={ui.price}>{formatPrice(o.grandTotal)}</Text>
        </View>
        <Row label={t('orders.detail.method')} value={paymentLabel(o.paymentMethod)} />
        <Row label={t('orders.detail.paymentStatus')} value={o.paymentStatus === 'Paid' ? t('orders.detail.paid') : o.paymentStatus === 'Refunded' ? t('orders.detail.refunded') : t('orders.detail.unpaid')} />
        <Row label={t('orders.detail.placedAt')} value={formatDateTime(o.createdAt)} />
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>{t('orders.detail.journey')}</Text>
        {o.history.slice().reverse().map((h, i) => (
          <View key={`${h.occurredAt}-${i}`} style={s.step}>
            <View style={[s.dot, i === 0 && { backgroundColor: colors.primary }]} />
            <View style={{ flex: 1 }}>
              <Text style={i === 0 ? { fontWeight: '700' } : undefined}>{h.toLabel}{h.reason ? ` — ${h.reason}` : ''}</Text>
              <Text style={s.small}>{formatDateTime(h.occurredAt)}</Text>
            </View>
          </View>
        ))}
      </View>

      <View style={{ padding: space.md, gap: space.sm }}>
        {o.actions.confirmReceived && <Button title={t('orders.actions.received')} loading={act.isPending} onPress={received} testID="order-received" />}
        {o.actions.review && <Button title={t('orders.actions.review')} onPress={() => router.push(`/don-hang/danh-gia/${o.code}`)} testID="order-review" />}
        {(o.actions.cancel || o.actions.requestCancel) && (
          <Button title={o.actions.cancel ? t('orders.detail.cancel') : t('orders.detail.requestCancel')} variant="outline" onPress={() => setCancelOpen(true)} testID="order-cancel" />
        )}
        {o.actions.return && <Button title={t('orders.detail.requestReturn')} variant="outline" onPress={() => router.push(`/don-hang/tra-hang/${o.code}`)} testID="order-return" />}
        {o.actions.buyAgain && <Button title={t('orders.actions.buyAgain')} variant="outline" loading={act.isPending} onPress={buyAgain} testID="order-buy-again" />}
      </View>
      <CancelSheet code={o.code} request={!o.actions.cancel} visible={cancelOpen} onClose={() => { setCancelOpen(false); refresh(); }} cancelsWith={o.cancelsWith} />
    </ScrollView>
  );
}

const Row = ({ label, value }: { label: string; value: string }) => (
  <View style={s.line}><Text style={{ color: colors.muted }}>{label}</Text><Text style={{ flexShrink: 1, textAlign: 'right' }}>{value}</Text></View>
);

const s = StyleSheet.create({
  white: { color: '#fff', fontWeight: '700', fontSize: 16 },
  small: { color: colors.muted, fontSize: 12 },
  tracking: { flexDirection: 'row', alignItems: 'center', marginTop: space.sm },
  icon: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  row: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: space.sm },
  shopLink: { flex: 1, minHeight: 48, justifyContent: 'center' },
  chat: { flexDirection: 'row', alignItems: 'center', gap: 4, minHeight: 48, paddingHorizontal: space.sm },
  item: { flexDirection: 'row', gap: space.md, marginTop: space.sm },
  img: { width: 64, height: 64, borderRadius: 4, backgroundColor: colors.bg },
  line: { flexDirection: 'row', justifyContent: 'space-between', gap: space.md, marginTop: space.sm },
  step: { flexDirection: 'row', gap: space.md, marginTop: space.sm },
  dot: { width: 10, height: 10, borderRadius: 5, backgroundColor: colors.border, marginTop: 5 },
});
