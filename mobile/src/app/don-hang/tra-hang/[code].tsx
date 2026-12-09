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
import { RETURN_REASONS, returnReasonLabel, returnsApi, uploadMedia, type PickedMedia, type ReturnReason, type ReturnType } from '@/features/orders/api';
import { useTranslation } from '@/i18n';

const MAX_MEDIA = 6;

// M53 – Yêu cầu trả hàng / hoàn tiền (UC47, UC49): items + quantities, reason, description, up to 6 photos / videos, type
export default function ReturnRequestScreen() {
  const { t } = useTranslation();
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
        setProgress(t('orders.returnForm.uploading', { current: i + 1, total: media.length }));
        ids.push((await uploadMedia('evidence', m)).id);
      }
      setProgress(t('orders.returnForm.sending'));
      const lines = Object.entries(qty).filter(([, n]) => n > 0).map(([orderItemId, quantity]) => ({ orderItemId, quantity }));
      return returnsApi.create(code, { type, reason: reason!, description: description.trim(), lines, evidenceAssetIds: ids });
    },
    onSuccess: (r) => {
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      void queryClient.invalidateQueries({ queryKey: ['order', code] });
      Alert.alert(t('orders.returnForm.alertTitle'), r.message || t('orders.returnForm.sent'), [{ text: t('orders.list.viewProgress'), onPress: () => router.replace(`/tra-hang/${r.data.code}`) }]);
    },
    onError: (e) => Alert.alert(t('orders.returnForm.failed'), errorMessage(e)),
    onSettled: () => setProgress(null),
  });

  if (returnable.isPending) return <Loading />;
  if (returnable.isError) return <ErrorView error={returnable.error} onRetry={() => void returnable.refetch()} />;
  const r = returnable.data;
  if (!r.canReturn) return <Empty text={r.reason ?? t('orders.returnForm.cannotReturn')} />;

  const chosen = r.lines.filter((l) => (qty[l.orderItemId] ?? 0) > 0);
  const estimate = chosen.reduce((sum, l) => sum + l.unitRefundEstimate * (qty[l.orderItemId] ?? 0), 0);
  const problem = chosen.length === 0 ? t('orders.returnForm.pickItems') : !reason ? t('orders.returnForm.pickReason') : description.trim().length < 10 ? t('orders.returnForm.describeMore') : media.length === 0 ? t('orders.returnForm.addEvidence') : null;
  const setLine = (id: string, n: number, max: number) => setQty((q) => ({ ...q, [id]: Math.max(0, Math.min(max, n)) }));

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('orders.returnForm.title') }} />
      <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
        {!!r.deadline && <Text style={s.deadline}>{t('orders.returnForm.deadline', { date: formatDate(r.deadline) })}</Text>}

        <View style={ui.card}>
          <Text style={ui.title}>{t('orders.returnForm.items')}</Text>
          {r.lines.map((l) => {
            const n = qty[l.orderItemId] ?? 0;
            const off = l.returnable === 0;
            return (
              <View key={l.orderItemId} style={[s.line, off && { opacity: 0.5 }]}>
                <Pressable onPress={() => setLine(l.orderItemId, n > 0 ? 0 : l.returnable, l.returnable)} disabled={off} style={s.check}
                  accessibilityRole="checkbox" accessibilityState={{ checked: n > 0, disabled: off }} accessibilityLabel={t('orders.returnForm.pickItemA11y', { name: l.name })}
                  testID={`return-item-${l.orderItemId}`}>
                  <Ionicons name={n > 0 ? 'checkbox' : 'square-outline'} size={24} color={off ? colors.border : colors.primary} />
                </Pressable>
                <Image source={l.imageUrl} style={s.img} cachePolicy="disk" />
                <View style={{ flex: 1, gap: 2 }}>
                  <Text numberOfLines={2}>{l.name}</Text>
                  {!!l.variant && <Text style={s.small}>{l.variant}</Text>}
                  <Text style={s.small}>{off ? t('orders.returnForm.allReturned') : t('orders.returnForm.maxReturnable', { count: l.returnable, price: formatPrice(l.unitRefundEstimate) })}</Text>
                  {n > 0 && (
                    <View style={s.qty}>
                      <Pressable style={s.qtyBtn} hitSlop={4} onPress={() => setLine(l.orderItemId, n - 1, l.returnable)} accessibilityLabel={t('orders.returnForm.decrease')}><Text style={s.qtyText}>−</Text></Pressable>
                      <Text style={{ minWidth: 32, textAlign: 'center' }}>{n}</Text>
                      <Pressable style={s.qtyBtn} hitSlop={4} onPress={() => setLine(l.orderItemId, n + 1, l.returnable)} disabled={n >= l.returnable} accessibilityLabel={t('orders.returnForm.increase')}><Text style={s.qtyText}>+</Text></Pressable>
                    </View>
                  )}
                </View>
              </View>
            );
          })}
        </View>

        <View style={ui.card}>
          <Text style={ui.title}>{t('orders.returnForm.youWant')}</Text>
          {(['ReturnAndRefund', 'RefundOnly'] as const).map((value) => (
            <Pressable key={value} onPress={() => setType(value)} style={[s.choice, type === value && s.choiceOn]}
              accessibilityRole="radio" accessibilityState={{ selected: type === value }} testID={`return-type-${value}`}>
              <Text style={{ fontWeight: '600' }}>{t(`orders.returnType.${value}`)}</Text>
              <Text style={s.small}>{t(`orders.returnType.${value}Hint`)}</Text>
            </Pressable>
          ))}
        </View>

        <View style={ui.card}>
          <Text style={ui.title}>{t('orders.returnForm.reason')}</Text>
          {RETURN_REASONS.map((x) => (
            <Pressable key={x} onPress={() => setReason(x)} style={[s.choice, reason === x && s.choiceOn]}
              accessibilityRole="radio" accessibilityState={{ selected: reason === x }} testID={`return-reason-${x}`}>
              <Text>{returnReasonLabel(x)}</Text>
            </Pressable>
          ))}
          <Text style={ui.label}>{t('orders.returnForm.description')}</Text>
          <TextInput style={[ui.input, { minHeight: 96, textAlignVertical: 'top', paddingTop: space.sm }]} multiline maxLength={1000}
            value={description} onChangeText={setDescription} placeholder={t('orders.returnForm.descriptionPlaceholder')} testID="return-description" />
          <Text style={ui.label}>{t('orders.returnForm.evidence', { max: MAX_MEDIA })}</Text>
          <MediaPicker value={media} onChange={setMedia} max={MAX_MEDIA} testID="return-media" />
        </View>
      </ScrollView>
      <View style={s.bottom}>
        <Text style={s.small}>{problem ?? progress ?? t('orders.returnForm.estimate', { amount: formatPrice(estimate) })}</Text>
        <Button title={t('orders.returnForm.submit')} onPress={() => submit.mutate()} loading={submit.isPending} disabled={!!problem} testID="return-submit" style={{ marginTop: space.sm }} />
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
