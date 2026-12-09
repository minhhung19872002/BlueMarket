import { useEffect, useState } from 'react';
import { KeyboardAvoidingView, Platform, Pressable, ScrollView, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { addressApi, type AddressType } from '@/features/account/api';
import { isPhone, normalisePhone } from '@/features/account/OtpInput';
import { Checkbox, DivisionFields, FieldError, f, formError, type DivisionValue } from '@/features/account/forms';
import { useTranslation } from '@/i18n';

// The server's AddressType: Home / Office / Union (nhận tại công đoàn cơ sở)
// label = key under common.address.types (translated at render time)
const TYPES: { value: AddressType; label: string }[] = [
  { value: 'Home', label: 'home' },
  { value: 'Office', label: 'office' },
  { value: 'Union', label: 'union' },
];

// M60 / UC42: thêm (no id) or sửa (?id=) một địa chỉ nhận hàng — họ tên, SĐT, tỉnh → xã, địa chỉ chi tiết, loại, mặc định
export default function EditAddress() {
  const { id } = useLocalSearchParams<{ id?: string }>();
  const queryClient = useQueryClient();
  const { t } = useTranslation();
  const list = useQuery({ queryKey: ['address-book'], queryFn: addressApi.list, enabled: !!id });
  const existing = id ? list.data?.find((a) => a.id === id) : undefined;

  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [division, setDivision] = useState<DivisionValue>({ provinceCode: null, provinceName: null, wardCode: null, wardName: null });
  const [street, setStreet] = useState('');
  const [type, setType] = useState<AddressType>('Home');
  const [isDefault, setIsDefault] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  // Fill the form once the address is known (an address on old units keeps them only if still valid — the server says needsUpdate)
  useEffect(() => {
    if (!existing) return;
    setName(existing.receiverName);
    setPhone(existing.phone);
    setDivision(existing.needsUpdate
      ? { provinceCode: null, provinceName: null, wardCode: null, wardName: null }
      : { provinceCode: existing.provinceCode, provinceName: existing.provinceName, wardCode: existing.wardCode, wardName: existing.wardName });
    setStreet(existing.street);
    setType(existing.type);
    setIsDefault(existing.isDefault);
  }, [existing]);

  const title = id ? t('common.address.editTitle') : t('common.address.addNew');
  if (id && list.isPending) return <><Stack.Screen options={{ title }} /><Loading /></>;
  if (id && list.isError) return <><Stack.Screen options={{ title }} /><ErrorView error={list.error} onRetry={() => void list.refetch()} /></>;
  if (id && !existing) return <><Stack.Screen options={{ title }} /><Empty text={t('common.address.notFound')} /></>;

  const ok = name.trim().length > 0 && isPhone(phone) && !!division.provinceCode && !!division.wardCode && street.trim().length > 0;

  const save = async () => {
    setBusy(true); setError('');
    const body = {
      receiverName: name.trim(), phone: normalisePhone(phone), provinceCode: division.provinceCode ?? '', wardCode: division.wardCode ?? '',
      street: street.trim(), lat: null, lng: null, type, isDefault,
    };
    try {
      if (id) await addressApi.update(id, body); else await addressApi.create(body);
      void queryClient.invalidateQueries({ queryKey: ['address-book'] });
      void queryClient.invalidateQueries({ queryKey: ['addresses'] });
      router.back();
    } catch (e) { setError(formError(e)); } finally { setBusy(false); }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <Stack.Screen options={{ title }} />
      <ScrollView contentContainerStyle={{ padding: space.lg, paddingBottom: 48 }} keyboardShouldPersistTaps="handled" style={{ backgroundColor: colors.surface }}>
        {existing?.needsUpdate && (
          <View style={f.banner}><Text style={{ fontSize: 15, color: colors.text }}>{t('common.address.changedBanner')}</Text></View>
        )}
        <Text style={[ui.label, f.label]}>{t('common.address.receiverName')}</Text>
        <TextInput style={[ui.input, f.input]} value={name} onChangeText={setName} maxLength={100} autoComplete="name" testID="address-name" />
        <Text style={[ui.label, f.label]}>{t('common.account.phone')}</Text>
        <TextInput style={[ui.input, f.input]} value={phone} onChangeText={setPhone} keyboardType="phone-pad" autoComplete="tel" placeholder={t('common.account.phonePlaceholder')} testID="address-phone" />
        {phone.length > 0 && !isPhone(phone) && <FieldError text={t('common.account.phoneInvalid')} />}
        <DivisionFields value={division} onChange={setDivision} testID="address-division" />
        <Text style={[ui.label, f.label]}>{t('common.address.street')}</Text>
        <TextInput style={[ui.input, f.input, { minHeight: 72, textAlignVertical: 'top', paddingTop: space.sm }]} value={street} onChangeText={setStreet}
          placeholder={t('common.address.streetPlaceholder')} multiline maxLength={255} testID="address-street" />
        <Text style={[ui.label, f.label]}>{t('common.address.type')}</Text>
        <View style={{ flexDirection: 'row', gap: space.sm }}>
          {TYPES.map((ty) => {
            const on = type === ty.value;
            return (
              <Pressable key={ty.value} onPress={() => setType(ty.value)} accessibilityRole="radio" accessibilityState={{ selected: on }} testID={`address-type-${ty.value.toLowerCase()}`}
                style={{ flex: 1, minHeight: 48, borderWidth: 1, borderRadius: 6, alignItems: 'center', justifyContent: 'center',
                  borderColor: on ? colors.primary : colors.border, backgroundColor: on ? colors.primarySoft : colors.surface }}>
                <Text style={{ fontSize: 16, color: on ? colors.primary : colors.text, fontWeight: on ? '700' : '400' }}>{t(`common.address.types.${ty.label}`)}</Text>
              </Pressable>
            );
          })}
        </View>
        {!existing?.isDefault && <Checkbox checked={isDefault} onChange={setIsDefault} label={t('common.address.makeDefault')} testID="address-default" />}
        <FieldError text={error} />
        <Button title={id ? t('common.address.save') : t('common.address.add')} disabled={!ok} loading={busy} onPress={() => void save()} style={{ marginTop: space.lg, minHeight: 48 }} testID="address-save" />
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
