import { useEffect, useState, type ReactNode } from 'react';
import { Alert, Pressable, ScrollView, StyleSheet, Switch, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { biometricAvailable, useAuth } from '@/lib/auth';
import { session } from '@/lib/session';
import { APP_VERSION } from '@/lib/appConfig';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { notificationPrefsApi, type NotificationCategory, type NotificationPref } from '@/features/account/api';
import { useAppSettings } from '@/features/account/settings';
import { formError } from '@/features/account/forms';

const CATEGORIES: { value: NotificationCategory; label: string; sub: string }[] = [
  { value: 'Order', label: 'Đơn hàng', sub: 'Xác nhận, giao hàng, trả hàng' },
  { value: 'Wallet', label: 'Phiếu quà tặng & ví', sub: 'Phiếu quà tặng Công đoàn mới, hoàn tiền' },
  { value: 'Promotion', label: 'Khuyến mãi', sub: 'Voucher, flash sale sắp bắt đầu' },
  { value: 'Activity', label: 'Hệ thống & tài khoản', sub: 'Tin nhắn shop, bảo mật tài khoản' },
];

function Row({ icon, label, sub, children, onPress, testID }: {
  icon: keyof typeof Ionicons.glyphMap; label: string; sub?: string; children?: ReactNode; onPress?: () => void; testID?: string;
}) {
  const body = (
    <>
      <Ionicons name={icon} size={22} color={colors.primary} />
      <View style={{ flex: 1 }}>
        <Text style={s.label}>{label}</Text>
        {!!sub && <Text style={s.sub}>{sub}</Text>}
      </View>
      {children ?? (onPress ? <Ionicons name="chevron-forward" size={20} color={colors.muted} /> : null)}
    </>
  );
  return onPress
    ? <Pressable style={({ pressed }) => [s.row, pressed && { backgroundColor: colors.primarySoft }]} onPress={onPress} accessibilityRole="button" testID={testID}>{body}</Pressable>
    : <View style={s.row} testID={testID}>{body}</View>;
}

const Section = ({ title }: { title: string }) => <Text style={s.section}>{title}</Text>;

// M92: sinh trắc học, thông báo theo nhóm, tiết kiệm dữ liệu, cỡ chữ lớn, xoá bộ nhớ đệm, phiên bản, chính sách, xoá tài khoản, đăng xuất
export default function Settings() {
  const { status, signOut } = useAuth();
  const signedIn = status === 'signedIn';
  const queryClient = useQueryClient();
  const settings = useAppSettings();
  const [canBio, setCanBio] = useState(false);
  const [bio, setBio] = useState(false);
  useEffect(() => {
    void (async () => { setCanBio(await biometricAvailable()); setBio(await session.biometricEnabled()); })();
  }, [status]);

  const prefs = useQuery({ queryKey: ['notification-prefs'], queryFn: notificationPrefsApi.get, enabled: signedIn });
  const savePref = useMutation({
    mutationFn: (p: { category: NotificationCategory; enabled: boolean }) => notificationPrefsApi.save([{ category: p.category, channel: 'Push', enabled: p.enabled }]),
    onMutate: (p) => {
      queryClient.setQueryData<{ prefs: NotificationPref[]; hasEmail: boolean; hasPhone: boolean }>(['notification-prefs'], (old) => old && ({
        ...old, prefs: old.prefs.map((x) => (x.category === p.category && x.channel === 'Push' ? { ...x, enabled: p.enabled } : x)),
      }));
    },
    onError: (e) => { Alert.alert('Chưa lưu được cài đặt', formError(e)); void prefs.refetch(); },
  });
  const pushOn = (c: NotificationCategory) => prefs.data?.prefs.find((p) => p.category === c && p.channel === 'Push');

  const clearCache = () => Alert.alert('Xoá bộ nhớ đệm', 'Dữ liệu tạm (trang chủ, danh mục, ảnh) sẽ được tải lại từ mạng. Tài khoản và giỏ hàng không bị ảnh hưởng.', [
    { text: 'Huỷ', style: 'cancel' },
    {
      text: 'Xoá', onPress: () => void (async () => {
        queryClient.clear();
        await AsyncStorage.removeItem('chotet-cache').catch(() => undefined);
        Alert.alert('Xoá bộ nhớ đệm', 'Đã xoá bộ nhớ đệm.');
      })(),
    },
  ]);

  const logout = () => Alert.alert('Đăng xuất', 'Bạn muốn đăng xuất khỏi điện thoại này?', [
    { text: 'Huỷ', style: 'cancel' },
    { text: 'Đăng xuất', style: 'destructive', onPress: () => void signOut().then(() => router.dismissTo('/')) },
  ]);

  return (
    <ScrollView contentContainerStyle={{ paddingBottom: 48 }}>
      <Stack.Screen options={{ title: 'Cài đặt' }} />

      {signedIn && canBio && (
        <>
          <Section title="Đăng nhập" />
          <Row icon="finger-print" label="Đăng nhập bằng vân tay / khuôn mặt" sub="Mở ứng dụng nhanh, không cần gõ mật khẩu">
            <Switch value={bio} onValueChange={(v) => { setBio(v); void session.setBiometric(v); }} trackColor={{ true: colors.primary }}
              accessibilityLabel="Đăng nhập bằng vân tay / khuôn mặt" testID="settings-biometric" />
          </Row>
        </>
      )}

      {signedIn && (
        <>
          <Section title="Thông báo đẩy" />
          {prefs.isError ? (
            <Row icon="alert-circle-outline" label="Chưa tải được cài đặt thông báo" sub="Bấm để thử lại" onPress={() => void prefs.refetch()} />
          ) : CATEGORIES.map((c) => {
            const p = pushOn(c.value);
            return (
              <Row key={c.value} icon="notifications-outline" label={c.label} sub={c.sub}>
                <Switch value={p?.enabled ?? false} disabled={!p || p.locked} trackColor={{ true: colors.primary }} accessibilityLabel={`Thông báo ${c.label}`}
                  onValueChange={(v) => savePref.mutate({ category: c.value, enabled: v })} testID={`settings-push-${c.value.toLowerCase()}`} />
              </Row>
            );
          })}
        </>
      )}

      <Section title="Hiển thị & dữ liệu" />
      <Row icon="cellular-outline" label="Chế độ tiết kiệm dữ liệu" sub="Ảnh nhỏ hơn, không tự phát video">
        <Switch value={settings.dataSaver} onValueChange={(v) => void settings.set({ dataSaver: v })} trackColor={{ true: colors.primary }}
          accessibilityLabel="Chế độ tiết kiệm dữ liệu" testID="settings-data-saver" />
      </Row>
      <Row icon="text-outline" label="Cỡ chữ lớn" sub="Chữ to hơn, dễ đọc hơn">
        <Switch value={settings.largeText} onValueChange={(v) => void settings.set({ largeText: v })} trackColor={{ true: colors.primary }}
          accessibilityLabel="Cỡ chữ lớn" testID="settings-large-text" />
      </Row>
      <Row icon="trash-bin-outline" label="Xoá bộ nhớ đệm" onPress={clearCache} testID="settings-clear-cache" />

      <Section title="Thông tin" />
      <Row icon="shield-checkmark-outline" label="Chính sách bảo mật" onPress={() => router.push('/trang/chinh-sach-bao-mat')} testID="settings-privacy" />
      <Row icon="information-circle-outline" label="Phiên bản ứng dụng" sub={APP_VERSION} testID="settings-version" />

      {signedIn && (
        <>
          <Section title="Tài khoản" />
          <Row icon="person-remove-outline" label="Xoá tài khoản" onPress={() => router.push('/tai-khoan/xoa-tai-khoan')} testID="settings-delete-account" />
          <View style={{ padding: space.lg }}>
            <Button title="Đăng xuất" variant="outline" onPress={logout} style={{ minHeight: 48 }} testID="settings-logout" />
          </View>
        </>
      )}
      <Text style={[ui.muted, { margin: space.lg }]}>Chợ Tết Công đoàn 2027 · Tổng Liên đoàn Lao động Việt Nam</Text>
    </ScrollView>
  );
}

const s = StyleSheet.create({
  section: { fontSize: 14, fontWeight: '700', color: colors.muted, paddingHorizontal: space.lg, paddingTop: space.lg, paddingBottom: space.xs, textTransform: 'uppercase' },
  row: { flexDirection: 'row', alignItems: 'center', gap: space.md, minHeight: 56, paddingHorizontal: space.lg, paddingVertical: space.sm, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  label: { fontSize: 16, color: colors.text },
  sub: { fontSize: 14, color: colors.muted },
});
