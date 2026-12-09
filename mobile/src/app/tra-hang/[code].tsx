import { Alert, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { returnReasonLabel, returnsApi } from '@/features/orders/api';
import { useTranslation } from '@/i18n';

// UC49 – tiến trình trả hàng / hoàn tiền: status, amounts, items, evidence, history; cancel or accept the shop's offer
export default function ReturnProgress() {
  const { t } = useTranslation();
  const { code } = useLocalSearchParams<{ code: string }>();
  const queryClient = useQueryClient();
  const ret = useQuery({ queryKey: ['return', code], queryFn: () => returnsApi.get(code) });
  const act = useMutation({
    mutationFn: (op: 'cancel' | 'accept-offer') => returnsApi.act(code, op),
    onSuccess: (r) => {
      queryClient.setQueryData(['return', code], r.data);
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      if (r.message) Alert.alert(t('orders.actions.return'), r.message);
    },
    onError: (e) => Alert.alert(t('orders.actions.return'), errorMessage(e)),
  });

  if (ret.isPending) return <Loading />;
  if (ret.isError) return <ErrorView error={ret.error} onRetry={() => void ret.refetch()} />;
  const r = ret.data;
  const open = !['Cancelled', 'Refunded', 'Closed'].includes(r.status);
  // The server refuses what the state does not allow; these are the states where the buttons make sense
  const canCancel = ['Requested', 'PartialOffered', 'Rejected', 'AwaitingReturn'].includes(r.status);

  return (
    <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
      <Stack.Screen options={{ title: t('orders.returnDetail.title') }} />
      <View style={[ui.card, { backgroundColor: colors.primary }]}>
        <Text style={s.white} testID="return-status">{r.statusLabel}</Text>
        <Text style={{ color: '#fff' }}>{t('orders.returnDetail.codes', { code: r.code, order: r.orderCode })}</Text>
        {!!r.respondBy && open && <Text style={{ color: '#fff' }}>{t('orders.returnDetail.respondBy', { date: formatDateTime(r.respondBy) })}</Text>}
      </View>
      <View style={ui.card}>
        <Row label={t('orders.returnDetail.type')} value={t(`orders.returnType.${r.type === 'RefundOnly' ? 'RefundOnly' : 'ReturnAndRefund'}`)} />
        <Row label={t('orders.returnForm.reason')} value={returnReasonLabel(r.reason)} />
        <Row label={t('orders.returnDetail.requested')} value={formatPrice(r.requestedAmount)} />
        {r.offeredAmount !== null && <Row label={t('orders.returnDetail.offered')} value={formatPrice(r.offeredAmount)} />}
        {r.refundAmount !== null && <Row label={t('orders.returnDetail.refunded')} value={formatPrice(r.refundAmount)} />}
        <Row label={t('orders.returnDetail.destination')} value={r.refundDestination} />
        {!!r.returnTrackingNo && <Row label={t('orders.returnDetail.tracking')} value={r.returnTrackingNo} selectable />}
        {!!r.shopNote && <Text style={{ marginTop: space.sm }}>{t('orders.returnDetail.shopNote', { note: r.shopNote })}</Text>}
        <Text style={{ marginTop: space.sm, color: colors.muted }}>{r.description}</Text>
      </View>
      <View style={ui.card}>
        <Text style={ui.title}>{r.shopName}</Text>
        {r.items.map((i) => (
          <View key={i.orderItemId} style={s.item}>
            <Image source={i.imageUrl} style={s.img} cachePolicy="disk" />
            <View style={{ flex: 1 }}>
              <Text numberOfLines={2}>{i.name}</Text>
              {!!i.variant && <Text style={s.small}>{i.variant}</Text>}
              <Text>x{i.quantity} · {formatPrice(i.refundAmount)}</Text>
            </View>
          </View>
        ))}
        {r.evidence.length > 0 && (
          <View style={s.media}>
            {r.evidence.map((e, i) => e.type === 'Image'
              ? <Image key={`${e.url}-${i}`} source={e.url} style={s.thumb} cachePolicy="disk" accessibilityLabel={t('orders.returnDetail.evidenceA11y', { n: i + 1 })} />
              : <View key={`${e.url}-${i}`} style={[s.thumb, s.video]}><Text style={{ color: '#fff' }}>{t('orders.returnDetail.video')}</Text></View>)}
          </View>
        )}
      </View>
      <View style={ui.card}>
        <Text style={ui.title}>{t('orders.returnDetail.history')}</Text>
        {r.history.slice().reverse().map((h, i) => (
          <View key={`${h.occurredAt}-${i}`} style={s.step}>
            <View style={[s.dot, i === 0 && { backgroundColor: colors.primary }]} />
            <View style={{ flex: 1 }}>
              <Text style={i === 0 ? { fontWeight: '700' } : undefined}>{h.label}{h.note ? ` — ${h.note}` : ''}</Text>
              <Text style={s.small}>{h.by} · {formatDateTime(h.occurredAt)}</Text>
            </View>
          </View>
        ))}
      </View>
      <View style={{ padding: space.md, gap: space.sm }}>
        {r.status === 'PartialOffered' && r.offeredAmount !== null && (
          <Button title={t('orders.returnDetail.acceptOffer', { amount: formatPrice(r.offeredAmount) })} loading={act.isPending} onPress={() => act.mutate('accept-offer')} testID="return-accept" />
        )}
        {canCancel && (
          <Button title={t('orders.returnDetail.cancel')} variant="outline" loading={act.isPending} testID="return-cancel"
            onPress={() => Alert.alert(t('orders.returnDetail.cancelTitle'), t('orders.returnDetail.cancelConfirm'), [
              { text: t('orders.cart.no'), style: 'cancel' },
              { text: t('orders.returnDetail.cancelTitle'), style: 'destructive', onPress: () => act.mutate('cancel') },
            ])} />
        )}
        <Button title={t('orders.checkout.viewOrder')} variant="outline" onPress={() => router.push(`/don-hang/${r.orderCode}`)} />
      </View>
    </ScrollView>
  );
}

const Row = ({ label, value, selectable }: { label: string; value: string; selectable?: boolean }) => (
  <View style={s.row}>
    <Text style={{ color: colors.muted }}>{label}</Text>
    <Text style={{ flexShrink: 1, textAlign: 'right' }} selectable={selectable}>{value}</Text>
  </View>
);

const s = StyleSheet.create({
  white: { color: '#fff', fontWeight: '700', fontSize: 16 },
  row: { flexDirection: 'row', justifyContent: 'space-between', gap: space.md, marginTop: space.sm },
  item: { flexDirection: 'row', gap: space.md, marginTop: space.sm },
  img: { width: 64, height: 64, borderRadius: 4, backgroundColor: colors.bg },
  small: { color: colors.muted, fontSize: 13 },
  media: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm, marginTop: space.md },
  thumb: { width: 76, height: 76, borderRadius: 4, backgroundColor: colors.bg },
  video: { alignItems: 'center', justifyContent: 'center', backgroundColor: '#555' },
  step: { flexDirection: 'row', gap: space.md, marginTop: space.sm },
  dot: { width: 10, height: 10, borderRadius: 5, backgroundColor: colors.border, marginTop: 5 },
});
