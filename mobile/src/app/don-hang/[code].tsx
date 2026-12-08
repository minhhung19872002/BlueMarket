import { Alert, ScrollView, StyleSheet, Text, View } from 'react-native';
import { Image } from 'expo-image';
import { router, useLocalSearchParams } from 'expo-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { orders } from '@/lib/endpoints';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';

const CANCEL_REASONS = ['Muốn thay đổi địa chỉ giao hàng', 'Muốn đổi sản phẩm', 'Tìm thấy giá tốt hơn', 'Không còn nhu cầu'];

// Order detail: items, address, journey (UC46), cancel (UC44), confirm received, buy again (UC47 / UC48)
export default function OrderDetailScreen() {
  const { code } = useLocalSearchParams<{ code: string }>();
  const queryClient = useQueryClient();
  const order = useQuery({ queryKey: ['order', code], queryFn: () => orders.get(code) });
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ['orders'] }); void order.refetch(); };
  const act = useMutation({
    mutationFn: (fn: () => Promise<{ message: string }>) => fn(),
    onSuccess: (r) => { if (r.message) Alert.alert('Đơn hàng', r.message); refresh(); },
    onError: (e) => Alert.alert('Đơn hàng', errorMessage(e)),
  });

  if (order.isPending) return <Loading />;
  if (order.isError) return <ErrorView error={order.error} onRetry={() => void order.refetch()} />;
  const o = order.data;
  const cancel = () => Alert.alert('Huỷ đơn hàng', 'Chọn lý do huỷ', [
    ...CANCEL_REASONS.map((reason) => ({ text: reason, onPress: () => act.mutate(() => orders.cancel(o.code, reason)) })),
    { text: 'Không huỷ', style: 'cancel' as const },
  ]);

  return (
    <ScrollView>
      <View style={[ui.card, { backgroundColor: colors.primary }]}>
        <Text style={{ color: '#fff', fontWeight: '700', fontSize: 16 }}>{o.statusLabel}</Text>
        <Text style={{ color: '#fff' }}>Mã đơn {o.code}</Text>
      </View>
      <View style={ui.card}>
        <Text style={ui.title}>Địa chỉ nhận hàng</Text>
        <Text style={{ marginTop: 4 }}>{o.address.receiverName} · {o.address.phone}</Text>
        <Text style={[ui.muted, { textAlign: 'left' }]}>{o.address.fullAddress}</Text>
      </View>
      <View style={ui.card}>
        <Text style={ui.title}>{o.shopName}</Text>
        {o.items.map((i) => (
          <View key={i.id} style={s.item}>
            <Image source={i.imageUrl} style={s.img} cachePolicy="disk" />
            <View style={{ flex: 1 }}>
              <Text numberOfLines={2}>{i.name}</Text>
              {!!i.variant && <Text style={[ui.muted, { textAlign: 'left' }]}>{i.variant}</Text>}
              <Text>{formatPrice(i.unitPrice)} × {i.quantity}</Text>
            </View>
          </View>
        ))}
        <View style={s.row}><Text>Phí vận chuyển</Text><Text>{formatPrice(o.shippingFee)}</Text></View>
        <View style={s.row}><Text style={ui.title}>Thành tiền</Text><Text style={ui.price}>{formatPrice(o.grandTotal)}</Text></View>
      </View>
      <View style={ui.card}>
        <Text style={ui.title}>Hành trình đơn hàng</Text>
        {o.history.slice().reverse().map((h, i) => (
          <View key={`${h.occurredAt}-${i}`} style={s.step}>
            <View style={[s.dot, i === 0 && { backgroundColor: colors.primary }]} />
            <View style={{ flex: 1 }}>
              <Text style={i === 0 ? { fontWeight: '700' } : undefined}>{h.toLabel}{h.reason ? ` — ${h.reason}` : ''}</Text>
              <Text style={[ui.muted, { textAlign: 'left', fontSize: 12 }]}>{formatDateTime(h.occurredAt)}</Text>
            </View>
          </View>
        ))}
      </View>
      <View style={{ padding: space.md, gap: space.sm }}>
        {o.actions.confirmReceived && <Button title="Đã nhận được hàng" loading={act.isPending} onPress={() => act.mutate(() => orders.received(o.code))} />}
        {o.actions.cancel && <Button title="Huỷ đơn hàng" variant="outline" loading={act.isPending} onPress={cancel} testID="order-cancel" />}
        {o.actions.buyAgain && (
          <Button title="Mua lại" variant="outline" loading={act.isPending}
            onPress={() => act.mutate(async () => { const r = await orders.buyAgain(o.code); router.push('/gio-hang'); return r; })} />
        )}
      </View>
    </ScrollView>
  );
}

const s = StyleSheet.create({
  item: { flexDirection: 'row', gap: space.md, marginTop: space.sm },
  img: { width: 64, height: 64, borderRadius: 4, backgroundColor: colors.bg },
  row: { flexDirection: 'row', justifyContent: 'space-between', marginTop: space.sm },
  step: { flexDirection: 'row', gap: space.md, marginTop: space.sm },
  dot: { width: 10, height: 10, borderRadius: 5, backgroundColor: colors.border, marginTop: 5 },
});
