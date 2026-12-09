import { Alert, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { RETURN_REASONS, returnsApi } from '@/features/orders/api';

// UC49 – tiến trình trả hàng / hoàn tiền: status, amounts, items, evidence, history; cancel or accept the shop's offer
export default function ReturnProgress() {
  const { code } = useLocalSearchParams<{ code: string }>();
  const queryClient = useQueryClient();
  const ret = useQuery({ queryKey: ['return', code], queryFn: () => returnsApi.get(code) });
  const act = useMutation({
    mutationFn: (op: 'cancel' | 'accept-offer') => returnsApi.act(code, op),
    onSuccess: (r) => {
      queryClient.setQueryData(['return', code], r.data);
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      if (r.message) Alert.alert('Trả hàng', r.message);
    },
    onError: (e) => Alert.alert('Trả hàng', errorMessage(e)),
  });

  if (ret.isPending) return <Loading />;
  if (ret.isError) return <ErrorView error={ret.error} onRetry={() => void ret.refetch()} />;
  const r = ret.data;
  const open = !['Cancelled', 'Refunded', 'Closed'].includes(r.status);
  // The server refuses what the state does not allow; these are the states where the buttons make sense
  const canCancel = ['Requested', 'PartialOffered', 'Rejected', 'AwaitingReturn'].includes(r.status);

  return (
    <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
      <Stack.Screen options={{ title: 'Tiến trình trả hàng' }} />
      <View style={[ui.card, { backgroundColor: colors.primary }]}>
        <Text style={s.white} testID="return-status">{r.statusLabel}</Text>
        <Text style={{ color: '#fff' }}>Mã yêu cầu {r.code} · Đơn {r.orderCode}</Text>
        {!!r.respondBy && open && <Text style={{ color: '#fff' }}>Shop phản hồi trước {formatDateTime(r.respondBy)}</Text>}
      </View>
      <View style={ui.card}>
        <Row label="Hình thức" value={r.type === 'RefundOnly' ? 'Chỉ hoàn tiền' : 'Trả hàng và hoàn tiền'} />
        <Row label="Lý do" value={RETURN_REASONS.find((x) => x.value === r.reason)?.label ?? r.reason} />
        <Row label="Số tiền yêu cầu" value={formatPrice(r.requestedAmount)} />
        {r.offeredAmount !== null && <Row label="Shop đề nghị hoàn" value={formatPrice(r.offeredAmount)} />}
        {r.refundAmount !== null && <Row label="Đã hoàn" value={formatPrice(r.refundAmount)} />}
        <Row label="Hoàn về" value={r.refundDestination} />
        {!!r.returnTrackingNo && <Row label="Mã vận đơn trả hàng" value={r.returnTrackingNo} selectable />}
        {!!r.shopNote && <Text style={{ marginTop: space.sm }}>Shop ghi chú: {r.shopNote}</Text>}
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
              ? <Image key={`${e.url}-${i}`} source={e.url} style={s.thumb} cachePolicy="disk" accessibilityLabel={`Ảnh minh chứng ${i + 1}`} />
              : <View key={`${e.url}-${i}`} style={[s.thumb, s.video]}><Text style={{ color: '#fff' }}>Video</Text></View>)}
          </View>
        )}
      </View>
      <View style={ui.card}>
        <Text style={ui.title}>Quá trình xử lý</Text>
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
          <Button title={`Đồng ý mức hoàn ${formatPrice(r.offeredAmount)}`} loading={act.isPending} onPress={() => act.mutate('accept-offer')} testID="return-accept" />
        )}
        {canCancel && (
          <Button title="Huỷ yêu cầu trả hàng" variant="outline" loading={act.isPending} testID="return-cancel"
            onPress={() => Alert.alert('Huỷ yêu cầu', 'Bạn chắc chắn muốn huỷ yêu cầu trả hàng này?', [
              { text: 'Không', style: 'cancel' },
              { text: 'Huỷ yêu cầu', style: 'destructive', onPress: () => act.mutate('cancel') },
            ])} />
        )}
        <Button title="Xem đơn hàng" variant="outline" onPress={() => router.push(`/don-hang/${r.orderCode}`)} />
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
