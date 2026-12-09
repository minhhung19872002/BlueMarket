import { useState } from 'react';
import { Alert, Modal, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { Button, errorMessage, styles as ui } from '@/components/ui';
import { CANCEL_REASONS, ordersApi } from './api';
import { useTranslation } from '@/i18n';

/**
 * M52 – Huỷ đơn (UC44, UC45): a reason from GET /orders/cancel-reasons (built-in list if it cannot be loaded) + an optional note. `request` = the shop is already preparing the
 * parcel: a cancel request the shop answers within 24 h instead of an immediate cancel.
 */
export function CancelSheet({ code, request, visible, onClose, cancelsWith }: {
  code: string; request: boolean; visible: boolean; onClose: () => void; cancelsWith?: string[] | null;
}) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const reasons = useQuery({ queryKey: ['cancel-reasons'], queryFn: ordersApi.cancelReasons, staleTime: 3600_000, enabled: visible });
  const list = reasons.data?.length ? reasons.data : CANCEL_REASONS;
  const [picked, setReason] = useState<string | null>(null);
  const reason = picked && list.includes(picked) ? picked : list[0];
  const [note, setNote] = useState('');
  const send = useMutation({
    mutationFn: () => {
      const full = note.trim() ? `${reason} — ${note.trim()}` : reason;
      return request ? ordersApi.requestCancel(code, full) : ordersApi.cancel(code, full);
    },
    onSuccess: (r) => {
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      void queryClient.invalidateQueries({ queryKey: ['order', code] });
      void queryClient.invalidateQueries({ queryKey: ['order-counts'] });
      void queryClient.invalidateQueries({ queryKey: ['gift-vouchers-full'] });
      void queryClient.invalidateQueries({ queryKey: ['gift-voucher'] });
      onClose();
      Alert.alert(t('orders.list.alertTitle'), r.message || (request ? t('orders.cancel.requested') : t('orders.cancel.cancelled')));
    },
    onError: (e) => Alert.alert(t('orders.list.alertTitle'), errorMessage(e)),
  });

  return (
    <Modal visible={visible} animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <SafeAreaView style={{ flex: 1, backgroundColor: colors.bg }} testID="cancel-sheet">
        <View style={s.head}>
          <Text style={[ui.title, { flex: 1 }]}>{request ? t('orders.detail.requestCancel') : t('orders.detail.cancel')}</Text>
          <Pressable onPress={onClose} style={s.close} accessibilityRole="button" accessibilityLabel={t('orders.cart.close')}>
            <Ionicons name="close" size={26} color={colors.text} />
          </Pressable>
        </View>
        <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ padding: space.md }}>
          {request && <Text style={s.info}>{t('orders.cancel.preparing')}</Text>}
          {!!cancelsWith?.length && <Text style={s.info}>{t('orders.cancel.cancelsWith', { codes: cancelsWith.join(', ') })}</Text>}
          <Text style={ui.label}>{t('orders.detail.cancelReason')}</Text>
          {list.map((r) => (
            <Pressable key={r} onPress={() => setReason(r)} style={[s.choice, reason === r && s.on]} accessibilityRole="radio" accessibilityState={{ selected: reason === r }}>
              <Ionicons name={reason === r ? 'radio-button-on' : 'radio-button-off'} size={20} color={colors.primary} />
              <Text style={{ flex: 1 }}>{r}</Text>
            </Pressable>
          ))}
          <Text style={ui.label}>{t('orders.cancel.note')}</Text>
          <TextInput style={ui.input} value={note} onChangeText={setNote} maxLength={200} placeholder={t('orders.cancel.notePlaceholder')} testID="cancel-note" />
          <Text style={[s.info, { marginTop: space.md }]}>{t('orders.cancel.refundInfo')}</Text>
          <Button title={request ? t('orders.cancel.sendRequest') : t('orders.detail.cancel')} onPress={() => send.mutate()} loading={send.isPending} style={{ marginTop: space.md }}
            testID="cancel-confirm" />
          <Button title={t('orders.cancel.notNow')} variant="outline" onPress={onClose} style={{ marginTop: space.sm }} />
        </ScrollView>
      </SafeAreaView>
    </Modal>
  );
}

const s = StyleSheet.create({
  head: { flexDirection: 'row', alignItems: 'center', paddingLeft: space.md, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  close: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  info: { color: colors.warning },
  choice: { flexDirection: 'row', alignItems: 'center', gap: space.sm, minHeight: 48, padding: space.sm, marginTop: space.xs, borderRadius: 4, backgroundColor: colors.surface },
  on: { backgroundColor: colors.primarySoft },
});
