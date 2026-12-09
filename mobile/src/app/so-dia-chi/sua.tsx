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

// The server's AddressType: Home / Office / Union (nhận tại công đoàn cơ sở)
const TYPES: { value: AddressType; label: string }[] = [
  { value: 'Home', label: 'Nhà riêng' },
  { value: 'Office', label: 'Cơ quan' },
  { value: 'Union', label: 'Công đoàn cơ sở' },
];

// M60 / UC42: thêm (no id) or sửa (?id=) một địa chỉ nhận hàng — họ tên, SĐT, tỉnh → xã, địa chỉ chi tiết, loại, mặc định
export default function EditAddress() {
  const { id } = useLocalSearchParams<{ id?: string }>();
  const queryClient = useQueryClient();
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

  const title = id ? 'Sửa địa chỉ' : 'Thêm địa chỉ mới';
  if (id && list.isPending) return <><Stack.Screen options={{ title }} /><Loading /></>;
  if (id && list.isError) return <><Stack.Screen options={{ title }} /><ErrorView error={list.error} onRetry={() => void list.refetch()} /></>;
  if (id && !existing) return <><Stack.Screen options={{ title }} /><Empty text="Không tìm thấy địa chỉ này." /></>;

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
          <View style={f.banner}><Text style={{ fontSize: 15, color: colors.text }}>Tỉnh, xã của địa chỉ này đã thay đổi sau sáp nhập. Vui lòng chọn lại.</Text></View>
        )}
        <Text style={[ui.label, f.label]}>Họ tên người nhận</Text>
        <TextInput style={[ui.input, f.input]} value={name} onChangeText={setName} maxLength={100} autoComplete="name" testID="address-name" />
        <Text style={[ui.label, f.label]}>Số điện thoại</Text>
        <TextInput style={[ui.input, f.input]} value={phone} onChangeText={setPhone} keyboardType="phone-pad" autoComplete="tel" placeholder="VD: 0912 345 678" testID="address-phone" />
        {phone.length > 0 && !isPhone(phone) && <FieldError text="Số điện thoại gồm 10 số, bắt đầu bằng 0." />}
        <DivisionFields value={division} onChange={setDivision} testID="address-division" />
        <Text style={[ui.label, f.label]}>Địa chỉ chi tiết</Text>
        <TextInput style={[ui.input, f.input, { minHeight: 72, textAlignVertical: 'top', paddingTop: space.sm }]} value={street} onChangeText={setStreet}
          placeholder="Số nhà, tên đường, thôn / xóm" multiline maxLength={255} testID="address-street" />
        <Text style={[ui.label, f.label]}>Loại địa chỉ</Text>
        <View style={{ flexDirection: 'row', gap: space.sm }}>
          {TYPES.map((t) => {
            const on = type === t.value;
            return (
              <Pressable key={t.value} onPress={() => setType(t.value)} accessibilityRole="radio" accessibilityState={{ selected: on }} testID={`address-type-${t.value.toLowerCase()}`}
                style={{ flex: 1, minHeight: 48, borderWidth: 1, borderRadius: 6, alignItems: 'center', justifyContent: 'center',
                  borderColor: on ? colors.primary : colors.border, backgroundColor: on ? colors.primarySoft : colors.surface }}>
                <Text style={{ fontSize: 16, color: on ? colors.primary : colors.text, fontWeight: on ? '700' : '400' }}>{t.label}</Text>
              </Pressable>
            );
          })}
        </View>
        {!existing?.isDefault && <Checkbox checked={isDefault} onChange={setIsDefault} label="Đặt làm địa chỉ mặc định" testID="address-default" />}
        <FieldError text={error} />
        <Button title={id ? 'Lưu địa chỉ' : 'Thêm địa chỉ'} disabled={!ok} loading={busy} onPress={() => void save()} style={{ marginTop: space.lg, minHeight: 48 }} testID="address-save" />
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
