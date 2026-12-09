import { useState } from 'react';
import { Alert, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { formatDate, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { MediaPicker } from '@/features/orders/MediaPicker';
import { RETURN_REASONS, returnsApi, uploadMedia, type PickedMedia, type ReturnReason, type ReturnType } from '@/features/orders/api';

const MAX_MEDIA = 6;

// M53 – Yêu cầu trả hàng / hoàn tiền (UC47, UC49): items + quantities, reason, description, up to 6 photos / videos, type
export default function ReturnRequestScreen() {
  const { code } = useLocalSearchParams<{ code: string }>();
  const queryClient = useQueryClient();
  const returnable = useQuery({ queryKey: ['returnable', code], queryFn: () => returnsApi.returnable(code) });
  const [qty, setQty] = useState<Record<string, number>>({});
  const [reason, setReason] = useState<ReturnReason | null>(null);
  const [type, setType] = useState<ReturnType>('ReturnAndRefund');
  const [description, setDescription] = useState('');
  const [media, setMedia] = useState<PickedMedia[]>([]);
  const [progress, setProgress] = useState<string | null>(null);

  const submit = useMutation({
    mutationFn: async () => {
      const ids: string[] = [];
      for (const [i, m] of media.entries()) {
        setProgress(`Đang tải ảnh / video ${i + 1}/${media.length}…`);
        ids.push((await uploadMedia('evidence', m)).id);
      }
      setProgress('Đang gửi yêu cầu…');
      const lines = Object.entries(qty).filter(([, n]) => n > 0).map(([orderItemId, quantity]) => ({ orderItemId, quantity }));
      return returnsApi.create(code, { type, reason: reason!, description: description.trim(), lines, evidenceAssetIds: ids });
    },
    onSuccess: (r) => {
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      void queryClient.invalidateQueries({ queryKey: ['order', code] });
      Alert.alert('Trả hàng / hoàn tiền', r.message || 'Đã gửi yêu cầu.', [{ text: 'Xem tiến trình', onPress: () => router.replace(`/tra-hang/${r.data.code}`) }]);
    },
    onError: (e) => Alert.alert('Chưa gửi được yêu cầu', errorMessage(e)),
    onSettled: () => setProgress(null),
  });

  if (returnable.isPending) return <Loading />;
  if (returnable.isError) return <ErrorView error={returnable.error} onRetry={() => void returnable.refetch()} />;
  const r = returnable.data;
  if (!r.canReturn) return <Empty text={r.reason ?? 'Đơn hàng này không thể trả hàng.'} />;

  const chosen = r.lines.filter((l) => (qty[l.orderItemId] ?? 0) > 0);
  const estimate = chosen.reduce((sum, l) => sum + l.unitRefundEstimate * (qty[l.orderItemId] ?? 0), 0);
  const problem = chosen.length === 0 ? 'Chọn sản phẩm cần trả.' : !reason ? 'Chọn lý do.' : description.trim().length < 10 ? 'Mô tả ít nhất 10 ký tự.' : media.length === 0 ? 'Thêm ít nhất 1 ảnh hoặc video minh chứng.' : null;
  const setLine = (id: string, n: number, max: number) => setQty((q) => ({ ...q, [id]: Math.max(0, Math.min(max, n)) }));

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: 'Yêu cầu trả hàng' }} />
      <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
        {!!r.deadline && <Text style={s.deadline}>Hạn gửi yêu cầu: {formatDate(r.deadline)}</Text>}

        <View style={ui.card}>
          <Text style={ui.title}>Sản phẩm cần trả</Text>
          {r.lines.map((l) => {
            const n = qty[l.orderItemId] ?? 0;
            const off = l.returnable === 0;
            return (
              <View key={l.orderItemId} style={[s.line, off && { opacity: 0.5 }]}>
                <Pressable onPress={() => setLine(l.orderItemId, n > 0 ? 0 : l.returnable, l.returnable)} disabled={off} style={s.check}
                  accessibilityRole="checkbox" accessibilityState={{ checked: n > 0, disabled: off }} accessibilityLabel={`Chọn trả ${l.name}`}
                  testID={`return-item-${l.orderItemId}`}>
                  <Ionicons name={n > 0 ? 'checkbox' : 'square-outline'} size={24} color={off ? colors.border : colors.primary} />
                </Pressable>
                <Image source={l.imageUrl} style={s.img} cachePolicy="disk" />
                <View style={{ flex: 1, gap: 2 }}>
                  <Text numberOfLines={2}>{l.name}</Text>
                  {!!l.variant && <Text style={s.small}>{l.variant}</Text>}
                  <Text style={s.small}>{off ? 'Đã trả hết' : `Được trả tối đa ${l.returnable} · ~${formatPrice(l.unitRefundEstimate)}/sp`}</Text>
                  {n > 0 && (
                    <View style={s.qty}>
                      <Pressable style={s.qtyBtn} hitSlop={4} onPress={() => setLine(l.orderItemId, n - 1, l.returnable)} accessibilityLabel="Giảm số lượng trả"><Text style={s.qtyText}>−</Text></Pressable>
                      <Text style={{ minWidth: 32, textAlign: 'center' }}>{n}</Text>
                      <Pressable style={s.qtyBtn} hitSlop={4} onPress={() => setLine(l.orderItemId, n + 1, l.returnable)} disabled={n >= l.returnable} accessibilityLabel="Tăng số lượng trả"><Text style={s.qtyText}>+</Text></Pressable>
                    </View>
                  )}
                </View>
              </View>
            );
          })}
        </View>

        <View style={ui.card}>
          <Text style={ui.title}>Bạn muốn</Text>
          {([['ReturnAndRefund', 'Trả hàng và hoàn tiền', 'Gửi hàng lại cho shop, shop nhận hàng rồi hoàn tiền'],
            ['RefundOnly', 'Chỉ hoàn tiền', 'Không gửi lại hàng (ví dụ: thiếu hàng, hàng không dùng được)']] as const).map(([value, label, hint]) => (
            <Pressable key={value} onPress={() => setType(value)} style={[s.choice, type === value && s.choiceOn]}
              accessibilityRole="radio" accessibilityState={{ selected: type === value }} testID={`return-type-${value}`}>
              <Text style={{ fontWeight: '600' }}>{label}</Text>
              <Text style={s.small}>{hint}</Text>
            </Pressable>
          ))}
        </View>

        <View style={ui.card}>
          <Text style={ui.title}>Lý do</Text>
          {RETURN_REASONS.map((x) => (
            <Pressable key={x.value} onPress={() => setReason(x.value)} style={[s.choice, reason === x.value && s.choiceOn]}
              accessibilityRole="radio" accessibilityState={{ selected: reason === x.value }} testID={`return-reason-${x.value}`}>
              <Text>{x.label}</Text>
            </Pressable>
          ))}
          <Text style={ui.label}>Mô tả</Text>
          <TextInput style={[ui.input, { minHeight: 96, textAlignVertical: 'top', paddingTop: space.sm }]} multiline maxLength={1000}
            value={description} onChangeText={setDescription} placeholder="Mô tả rõ tình trạng hàng nhận được" testID="return-description" />
          <Text style={ui.label}>Ảnh / video minh chứng (tối đa {MAX_MEDIA})</Text>
          <MediaPicker value={media} onChange={setMedia} max={MAX_MEDIA} testID="return-media" />
        </View>
      </ScrollView>
      <View style={s.bottom}>
        <Text style={s.small}>{problem ?? progress ?? `Số tiền hoàn dự kiến: ${formatPrice(estimate)}`}</Text>
        <Button title="Gửi yêu cầu" onPress={() => submit.mutate()} loading={submit.isPending} disabled={!!problem} testID="return-submit" style={{ marginTop: space.sm }} />
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  deadline: { padding: space.md, color: colors.warning },
  line: { flexDirection: 'row', gap: space.sm, marginTop: space.md, alignItems: 'flex-start' },
  check: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  img: { width: 64, height: 64, borderRadius: 4, backgroundColor: colors.bg },
  small: { color: colors.muted, fontSize: 13 },
  qty: { flexDirection: 'row', alignItems: 'center', alignSelf: 'flex-start', borderWidth: 1, borderColor: colors.border, borderRadius: 4, marginTop: 4 },
  qtyBtn: { width: 48, height: 40, alignItems: 'center', justifyContent: 'center' },
  qtyText: { fontSize: 18 },
  choice: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, padding: space.md, marginTop: space.sm, minHeight: 48, justifyContent: 'center' },
  choiceOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  bottom: { padding: space.md, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
});
