import { useState } from 'react';
import { Alert, KeyboardAvoidingView, Platform, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { ApiError } from '@/lib/api';
import { useAuth } from '@/lib/auth';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { deleteAccountApi, profileApi } from '@/features/account/api';
import { OtpInput } from '@/features/account/OtpInput';
import { Checkbox, PasswordInput, f, formError } from '@/features/account/forms';

const CONSEQUENCES = [
  'Bạn không đăng nhập được bằng tài khoản này nữa. Việc xoá không thể hoàn tác.',
  'Phiếu quà tặng Công đoàn, voucher và xu còn lại trong tài khoản sẽ bị huỷ.',
  'Đơn hàng đã đặt vẫn được lưu để đối soát, nhưng thông tin cá nhân được ẩn danh.',
  'Không xoá được khi còn đơn hàng đang xử lý hoặc còn số dư cần hoàn trả.',
];

// M12 (App Store / Google Play rule): explain, then confirm with an SMS code or the password; the server anonymises the account.
export default function DeleteAccount() {
  const { signOut } = useAuth();
  const me = useQuery({ queryKey: ['me'], queryFn: profileApi.me });
  const [understood, setUnderstood] = useState(false);
  const [method, setMethod] = useState<'otp' | 'password'>('otp');
  const [code, setCode] = useState('');
  const [password, setPassword] = useState('');
  const [sent, setSent] = useState(false);
  const [resendAfter, setResendAfter] = useState(60);
  const [sentAt, setSentAt] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  // A refusal from the server (open orders, balance) is shown as a clear block, not a small error line
  const [blocked, setBlocked] = useState<string | null>(null);

  const sendOtp = async (): Promise<boolean> => {
    setError('');
    try {
      const issued = await deleteAccountApi.sendOtp();
      setResendAfter(issued.resendAfterSeconds || 60);
      setSentAt(Date.now());
      setSent(true);
      return true;
    } catch (e) { setError(formError(e)); return false; }
  };

  const remove = async () => {
    setBusy(true); setError(''); setBlocked(null);
    try {
      await deleteAccountApi.remove(method === 'otp' ? { code } : { password });
      await signOut();
      router.dismissTo('/');
      Alert.alert('Đã xoá tài khoản', 'Tài khoản của bạn đã được xoá. Cảm ơn bạn đã tham gia Chợ Tết Công đoàn.');
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) setBlocked(e.message);
      else setError(formError(e));
    } finally { setBusy(false); }
  };

  const confirm = () => Alert.alert('Xoá tài khoản vĩnh viễn?', 'Sau khi xoá, bạn không thể khôi phục tài khoản này.', [
    { text: 'Không xoá', style: 'cancel' },
    { text: 'Xoá tài khoản', style: 'destructive', onPress: () => void remove() },
  ]);

  const ready = understood && (method === 'otp' ? code.length === 6 : password.length > 0);

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <Stack.Screen options={{ title: 'Xoá tài khoản' }} />
      <ScrollView contentContainerStyle={{ padding: space.lg, paddingBottom: 48 }} keyboardShouldPersistTaps="handled" style={{ backgroundColor: colors.surface }}>
        <Ionicons name="warning-outline" size={48} color={colors.primary} style={{ alignSelf: 'center' }} />
        <Text style={[ui.title, { fontSize: 18, textAlign: 'center', marginVertical: space.md }]}>Bạn sắp xoá tài khoản</Text>
        {CONSEQUENCES.map((c) => (
          <View key={c} style={s.bullet}>
            <Text style={s.dot}>•</Text>
            <Text style={s.text}>{c}</Text>
          </View>
        ))}
        <Checkbox checked={understood} onChange={setUnderstood} label="Tôi đã hiểu và vẫn muốn xoá tài khoản." testID="delete-understood" />

        {blocked && (
          <View style={s.blocked} testID="delete-blocked" accessibilityLiveRegion="polite">
            <Text style={{ fontSize: 16, fontWeight: '700', color: colors.primaryDark }}>Chưa xoá được tài khoản</Text>
            <Text style={{ fontSize: 16, color: colors.text, marginTop: space.xs }}>{blocked}</Text>
            <Pressable onPress={() => router.push('/don-hang')} style={f.link} accessibilityRole="link">
              <Text style={f.linkText}>Xem đơn mua</Text>
            </Pressable>
          </View>
        )}

        {understood && (
          <>
            <Text style={[ui.label, f.label, { marginTop: space.lg }]}>Xác nhận bằng</Text>
            <View style={{ flexDirection: 'row', gap: space.sm }}>
              {(['otp', 'password'] as const).map((m) => (
                <Pressable key={m} onPress={() => { setMethod(m); setError(''); }} style={[s.tab, method === m && s.tabOn]} accessibilityRole="radio"
                  accessibilityState={{ selected: method === m }} testID={`delete-method-${m}`}>
                  <Text style={{ fontSize: 16, color: method === m ? colors.primary : colors.text, fontWeight: method === m ? '700' : '400' }}>
                    {m === 'otp' ? 'Mã OTP qua SMS' : 'Mật khẩu'}
                  </Text>
                </Pressable>
              ))}
            </View>
            {method === 'otp' ? (
              sent ? (
                <View style={{ marginTop: space.md }}>
                  <OtpInput value={code} onChange={setCode} phone={me.data?.phone} onResend={sendOtp} resendAfter={resendAfter} sentAt={sentAt} error={error || null} testID="delete-otp" />
                </View>
              ) : (
                <Button title="Gửi mã OTP tới số điện thoại của tôi" variant="outline" loading={busy} style={{ marginTop: space.md, minHeight: 48 }} testID="delete-send-otp"
                  onPress={() => { setBusy(true); void sendOtp().finally(() => setBusy(false)); }} />
              )
            ) : (
              <View style={{ marginTop: space.md }}>
                <PasswordInput value={password} onChangeText={setPassword} placeholder="Mật khẩu hiện tại" testID="delete-password" />
              </View>
            )}
            {!!error && !(method === 'otp' && sent) && <Text style={f.error}>{error}</Text>}
            <Button title="Xoá tài khoản" disabled={!ready} loading={busy && (method === 'password' || sent)} onPress={confirm}
              style={{ marginTop: space.lg, minHeight: 48, backgroundColor: colors.primaryDark }} testID="delete-submit" />
          </>
        )}
        <Button title="Giữ lại tài khoản" variant="outline" onPress={() => router.back()} style={{ marginTop: space.sm, minHeight: 48 }} />
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const s = StyleSheet.create({
  bullet: { flexDirection: 'row', gap: space.sm, marginBottom: space.sm },
  dot: { fontSize: 16, color: colors.primary },
  text: { flex: 1, fontSize: 16, lineHeight: 24, color: colors.text },
  blocked: { backgroundColor: colors.primarySoft, borderRadius: 8, padding: space.md, marginTop: space.md, borderLeftWidth: 4, borderLeftColor: colors.primary },
  tab: { flex: 1, minHeight: 48, borderWidth: 1, borderColor: colors.border, borderRadius: 6, alignItems: 'center', justifyContent: 'center' },
  tabOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
});
