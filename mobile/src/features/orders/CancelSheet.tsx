import { useState } from 'react';
import { Alert, Modal, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { Button, errorMessage, styles as ui } from '@/components/ui';
import { CANCEL_REASONS, ordersApi } from './api';

/**
 * M52 – Huỷ đơn (UC44, UC45): a reason from GET /orders/cancel-reasons (built-in list if it cannot be loaded) + an optional note. `request` = the shop is already preparing the
 * parcel: a cancel request the shop answers within 24 h instead of an immediate cancel.
 */
export function CancelSheet({ code, request, visible, onClose, cancelsWith }: {
  code: string; request: boolean; visible: boolean; onClose: () => void; cancelsWith?: string[] | null;
}) {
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
      Alert.alert('Đơn hàng', r.message || (request ? 'Đã gửi yêu cầu huỷ.' : 'Đã huỷ đơn hàng.'));
    },
    onError: (e) => Alert.alert('Đơn hàng', errorMessage(e)),
  });

  return (
    <Modal visible={visible} animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <SafeAreaView style={{ flex: 1, backgroundColor: colors.bg }} testID="cancel-sheet">
        <View style={s.head}>
          <Text style={[ui.title, { flex: 1 }]}>{request ? 'Yêu cầu huỷ đơn' : 'Huỷ đơn hàng'}</Text>
          <Pressable onPress={onClose} style={s.close} accessibilityRole="button" accessibilityLabel="Đóng">
            <Ionicons name="close" size={26} color={colors.text} />
          </Pressable>
        </View>
        <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ padding: space.md }}>
          {request && <Text style={s.info}>Shop đang chuẩn bị hàng: yêu cầu huỷ sẽ được shop phản hồi trong 24 giờ.</Text>}
          {!!cancelsWith?.length && <Text style={s.info}>Các đơn cùng lần thanh toán cũng sẽ bị huỷ: {cancelsWith.join(', ')}</Text>}
          <Text style={ui.label}>Lý do huỷ</Text>
          {list.map((r) => (
            <Pressable key={r} onPress={() => setReason(r)} style={[s.choice, reason === r && s.on]} accessibilityRole="radio" accessibilityState={{ selected: reason === r }}>
              <Ionicons name={reason === r ? 'radio-button-on' : 'radio-button-off'} size={20} color={colors.primary} />
              <Text style={{ flex: 1 }}>{r}</Text>
            </Pressable>
          ))}
          <Text style={ui.label}>Ghi chú (không bắt buộc)</Text>
          <TextInput style={ui.input} value={note} onChangeText={setNote} maxLength={200} placeholder="Thêm ghi chú cho shop" testID="cancel-note" />
          <Text style={[s.info, { marginTop: space.md }]}>Phiếu quà tặng Công đoàn và voucher đã dùng cho đơn sẽ được hoàn lại theo quy định.</Text>
          <Button title={request ? 'Gửi yêu cầu huỷ' : 'Huỷ đơn hàng'} onPress={() => send.mutate()} loading={send.isPending} style={{ marginTop: space.md }}
            testID="cancel-confirm" />
          <Button title="Không phải bây giờ" variant="outline" onPress={onClose} style={{ marginTop: space.sm }} />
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
