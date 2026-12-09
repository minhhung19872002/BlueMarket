import { useState } from 'react';
import { KeyboardAvoidingView, Modal, Platform, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { isPhone, normalisePhone } from '@/features/account/OtpInput';
import { DivisionFields, FieldError, f, type DivisionValue } from '@/features/account/forms';
import type { TypedReceiver } from './proxyReceiver';
import { useTranslation } from '@/i18n';

/**
 * M71 / Q45 "Nhập người nhận khác": name, phone and a two-level address for one checkout, not saved to the address book.
 * The server checks it again like an address (ward of the province, phone format).
 */
export function ReceiverForm({ visible, initial, onDone, onClose }: {
  visible: boolean; initial: TypedReceiver | null; onDone: (r: TypedReceiver) => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState(initial?.receiverName ?? '');
  const [phone, setPhone] = useState(initial?.phone ?? '');
  const [division, setDivision] = useState<DivisionValue>({
    provinceCode: initial?.provinceCode ?? null, provinceName: initial?.provinceName ?? null,
    wardCode: initial?.wardCode ?? null, wardName: initial?.wardName ?? null,
  });
  const [street, setStreet] = useState(initial?.street ?? '');
  const ok = name.trim().length > 0 && isPhone(phone) && !!division.provinceCode && !!division.wardCode && street.trim().length > 0;

  const done = () => onDone({
    receiverName: name.trim(), phone: normalisePhone(phone), provinceCode: division.provinceCode ?? '', wardCode: division.wardCode ?? '',
    street: street.trim(), provinceName: division.provinceName, wardName: division.wardName,
  });

  return (
    <Modal visible={visible} animationType="slide" presentationStyle="pageSheet" onRequestClose={onClose}>
      <SafeAreaView style={{ flex: 1, backgroundColor: colors.bg }} testID="receiver-form">
        <View style={s.head}>
          <Text style={[ui.title, { flex: 1 }]}>{t('orders.receiverForm.title')}</Text>
          <Pressable onPress={onClose} style={s.close} accessibilityRole="button" accessibilityLabel={t('orders.cart.close')}>
            <Ionicons name="close" size={26} color={colors.text} />
          </Pressable>
        </View>
        <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
          <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ padding: space.md }}>
            <Text style={[ui.label, f.label]}>{t('orders.receiverForm.name')}</Text>
            <TextInput style={[ui.input, f.input]} value={name} onChangeText={setName} maxLength={100} autoComplete="name" testID="receiver-name" />
            <Text style={[ui.label, f.label]}>{t('orders.receiverForm.phone')}</Text>
            <TextInput style={[ui.input, f.input]} value={phone} onChangeText={setPhone} keyboardType="phone-pad" autoComplete="tel"
              placeholder={t('orders.receiverForm.phonePlaceholder')} testID="receiver-phone" />
            {phone.length > 0 && !isPhone(phone) && <FieldError text={t('orders.receiverForm.phoneInvalid')} />}
            <DivisionFields value={division} onChange={setDivision} testID="receiver-division" />
            <Text style={[ui.label, f.label]}>{t('orders.receiverForm.street')}</Text>
            <TextInput style={[ui.input, f.input, { minHeight: 72, textAlignVertical: 'top', paddingTop: space.sm }]} value={street}
              onChangeText={setStreet} maxLength={255} multiline testID="receiver-street" />
            <Button title={t('orders.receiverForm.use')} onPress={done} disabled={!ok} style={{ marginTop: space.lg }} testID="receiver-save" />
          </ScrollView>
        </KeyboardAvoidingView>
      </SafeAreaView>
    </Modal>
  );
}

const s = StyleSheet.create({
  head: { flexDirection: 'row', alignItems: 'center', paddingLeft: space.md, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  close: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
});
