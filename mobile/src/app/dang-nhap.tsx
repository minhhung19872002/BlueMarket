import { useState } from 'react';
import { Alert, KeyboardAvoidingView, Platform, Pressable, ScrollView, Text, TextInput, View } from 'react-native';
import { router } from 'expo-router';
import { biometricAvailable, DEVICE, useAuth } from '@/lib/auth';
import { ApiError } from '@/lib/api';
import { auth } from '@/lib/endpoints';
import { session } from '@/lib/session';
import { colors, space } from '@/lib/theme';
import { Button, errorMessage, styles as ui } from '@/components/ui';
import type { AuthResult } from '@/lib/types';

// UC39: SĐT / email / mã đoàn viên + mật khẩu, or a one-time SMS code; then offer biometric sign-in on this phone
export default function SignIn() {
  const { signIn } = useAuth();
  const [mode, setMode] = useState<'password' | 'otp'>('password');
  const [identifier, setIdentifier] = useState('');
  const [secret, setSecret] = useState('');
  const [otpSent, setOtpSent] = useState(false);
  const [busy, setBusy] = useState(false);

  const done = async (result: AuthResult) => {
    await signIn(result);
    if (await biometricAvailable() && !(await session.biometricEnabled())) {
      Alert.alert('Đăng nhập nhanh', 'Dùng vân tay / khuôn mặt cho những lần đăng nhập sau trên điện thoại này?', [
        { text: 'Để sau', style: 'cancel' },
        { text: 'Bật', onPress: () => void session.setBiometric(true) },
      ]);
    }
    if (result.user.mustChangePassword) Alert.alert('Đổi mật khẩu', 'Vui lòng đổi mật khẩu trên website trước khi tiếp tục mua sắm.');
    router.back();
  };

  const run = async (fn: () => Promise<void>) => {
    setBusy(true);
    try { await fn(); } catch (e) {
      // A non-API failure only shows a generic message: keep the cause in the device log for support
      if (!(e instanceof ApiError)) console.error('[dang-nhap]', e instanceof Error ? `${e.name}: ${e.message}
${e.stack}` : e);
      Alert.alert('Đăng nhập', errorMessage(e));
    } finally { setBusy(false); }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <ScrollView contentContainerStyle={{ padding: space.lg }} keyboardShouldPersistTaps="handled">
        <View style={{ flexDirection: 'row', gap: space.md, marginBottom: space.md }}>
          {(['password', 'otp'] as const).map((m) => (
            <Pressable key={m} onPress={() => { setMode(m); setSecret(''); setOtpSent(false); }}>
              <Text style={{ fontWeight: mode === m ? '700' : '400', color: mode === m ? colors.primary : colors.text, fontSize: 16 }}>
                {m === 'password' ? 'Mật khẩu' : 'Mã OTP qua SMS'}
              </Text>
            </Pressable>
          ))}
        </View>
        <Text style={ui.label}>{mode === 'password' ? 'Số điện thoại / email / mã đoàn viên' : 'Số điện thoại'}</Text>
        <TextInput style={ui.input} value={identifier} onChangeText={setIdentifier} autoCapitalize="none" autoComplete="username"
          keyboardType={mode === 'otp' ? 'phone-pad' : 'default'} testID="login-identifier" />
        {mode === 'password' ? (
          <>
            <Text style={ui.label}>Mật khẩu</Text>
            <TextInput style={ui.input} value={secret} onChangeText={setSecret} secureTextEntry autoComplete="password" testID="login-password" />
            <Button title="Đăng nhập" loading={busy} disabled={!identifier || !secret} style={{ marginTop: space.lg }} testID="login-submit"
              onPress={() => void run(async () => done(await auth.login(identifier.trim(), secret, DEVICE)))} />
          </>
        ) : (
          <>
            {otpSent && (
              <>
                <Text style={ui.label}>Mã xác thực (6 số)</Text>
                <TextInput style={ui.input} value={secret} onChangeText={setSecret} keyboardType="number-pad" maxLength={6} autoComplete="sms-otp" textContentType="oneTimeCode" />
              </>
            )}
            {otpSent
              ? <Button title="Đăng nhập" loading={busy} disabled={secret.length !== 6} style={{ marginTop: space.lg }}
                  onPress={() => void run(async () => done(await auth.loginOtp(identifier.trim(), secret, DEVICE)))} />
              : <Button title="Gửi mã OTP" loading={busy} disabled={!identifier} style={{ marginTop: space.lg }}
                  onPress={() => void run(async () => { await auth.sendOtp(identifier.trim(), 'Login'); setOtpSent(true); })} />}
          </>
        )}
        <Text style={[ui.muted, { marginTop: space.xl }]}>
          Tài khoản đoàn viên do công đoàn tạo sẵn: kích hoạt bằng số điện thoại trên website trước lần đăng nhập đầu tiên.
        </Text>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
