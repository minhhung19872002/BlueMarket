import { useState } from 'react';
import { FlatList, Modal, Pressable, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { formatDate, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { voucherValue, type VoucherOption } from '@/features/orders/api';
import { useTranslation } from '@/i18n';

// M42 – Chọn mã giảm giá (UC52): type a code + "Áp dụng", or pick from the vouchers the checkout quote lists;
// unusable ones are dimmed with the server's reason ("Đơn tối thiểu 200.000₫"…). The quote decides, never the phone.
export function VoucherPicker({ visible, title, options, selectedCode, onApply, onClose, testID }: {
  visible: boolean;
  title: string;
  options: VoucherOption[];
  selectedCode: string | null;
  onApply: (code: string | null) => void;
  onClose: () => void;
  testID?: string;
}) {
  const { t } = useTranslation();
  const [code, setCode] = useState('');
  const [query, setQuery] = useState('');
  const k = query.trim().toLowerCase();
  const shown = options
    .filter((o) => !k || o.code.toLowerCase().includes(k) || o.name.toLowerCase().includes(k))
    .sort((a, b) => Number(b.usable) - Number(a.usable) || b.discount - a.discount);

  const apply = (c: string | null) => { onApply(c); setCode(''); onClose(); };

  return (
    <Modal visible={visible} animationType="slide" onRequestClose={onClose} presentationStyle="pageSheet">
      <SafeAreaView style={{ flex: 1, backgroundColor: colors.bg }} testID={testID}>
        <View style={s.header}>
          <Text style={[ui.title, { flex: 1 }]}>{title}</Text>
          <Pressable onPress={onClose} style={s.close} accessibilityRole="button" accessibilityLabel={t('orders.cart.close')}>
            <Ionicons name="close" size={26} color={colors.text} />
          </Pressable>
        </View>
        <View style={[ui.card, { marginBottom: 0 }]}>
          <Text style={{ fontWeight: '600' }}>{t('orders.voucherPicker.enterCode')}</Text>
          <View style={s.row}>
            <TextInput style={[ui.input, { flex: 1 }]} value={code} onChangeText={(v) => setCode(v.toUpperCase())} autoCapitalize="characters"
              placeholder={t('orders.voucherPicker.code')} accessibilityLabel={t('orders.voucherPicker.code')} testID={testID ? `${testID}-code` : undefined} />
            <Button title={t('orders.voucherPicker.apply')} onPress={() => apply(code.trim())} disabled={!code.trim()} style={{ minHeight: 48 }}
              testID={testID ? `${testID}-apply` : undefined} />
          </View>
          {options.length > 5 && (
            <TextInput style={[ui.input, { marginTop: space.sm }]} value={query} onChangeText={setQuery} placeholder={t('orders.voucherPicker.searchPlaceholder')}
              accessibilityLabel={t('orders.voucherPicker.searchA11y')} />
          )}
        </View>
        <FlatList
          data={shown}
          keyExtractor={(o) => o.id}
          contentContainerStyle={{ paddingBottom: space.xl }}
          ListEmptyComponent={<Text style={[ui.muted, { padding: space.xl }]}>{t('orders.voucherPicker.empty')}</Text>}
          renderItem={({ item: o }) => {
            const on = o.code === selectedCode;
            return (
              <Pressable disabled={!o.usable} onPress={() => apply(on ? null : o.code)} style={[ui.card, s.ticket, on && s.on, !o.usable && s.off]}
                accessibilityRole="radio" accessibilityState={{ selected: on, disabled: !o.usable }} testID={`voucher-option-${o.code}`}>
                <View style={{ flex: 1, gap: 2 }}>
                  <Text style={ui.title}>{voucherValue(o, formatPrice)}</Text>
                  <Text>{o.name}</Text>
                  <Text style={s.small}>{t('orders.voucherPicker.conditions', { min: formatPrice(o.minOrder), date: formatDate(o.endAt) })}</Text>
                  {o.usable && o.discount > 0 && <Text style={{ color: colors.success }}>{t('orders.voucherPicker.saves', { amount: formatPrice(o.discount) })}</Text>}
                  {!o.usable && !!o.problem && <Text style={{ color: colors.warning }}>{o.problem}</Text>}
                </View>
                <Ionicons name={on ? 'radio-button-on' : 'radio-button-off'} size={24} color={o.usable ? colors.primary : colors.border} />
              </Pressable>
            );
          }}
        />
        {!!selectedCode && (
          <View style={s.bottom}>
            <Button title={t('orders.voucherPicker.clear')} variant="outline" onPress={() => apply(null)} testID={testID ? `${testID}-clear` : undefined} />
          </View>
        )}
      </SafeAreaView>
    </Modal>
  );
}

const s = StyleSheet.create({
  header: { flexDirection: 'row', alignItems: 'center', paddingLeft: space.md, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  close: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  row: { flexDirection: 'row', gap: space.sm, marginTop: space.sm, alignItems: 'center' },
  ticket: { flexDirection: 'row', alignItems: 'center', gap: space.md, borderLeftWidth: 4, borderLeftColor: colors.primary, marginHorizontal: space.sm, marginTop: space.sm, borderRadius: 4 },
  on: { backgroundColor: colors.primarySoft },
  off: { opacity: 0.5, borderLeftColor: colors.border },
  small: { color: colors.muted, fontSize: 13 },
  bottom: { padding: space.md, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
});
