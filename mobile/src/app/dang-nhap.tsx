import { useState } from 'react';
import { Alert, KeyboardAvoidingView, Platform, Pressable, ScrollView, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { router, useNavigation } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { DEVICE, useAuth } from '@/lib/auth';
import { ApiError } from '@/lib/api';
import { auth } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { OtpInput, isPhone, normalisePhone } from '@/features/account/OtpInput';
import { PasswordInput, f, formError, offerBiometric } from '@/features/account/forms';
import type { AuthResult } from '@/lib/types';
import { useTranslation } from '@/i18n';
import { afterSignIn } from '@/lib/format';

// M04 / UC39: SĐT / email / mã đoàn viên + mật khẩu, or a one-time SMS code; then offer biometric sign-in on this phone.
// A default / expired password is handled by the change-password gate after sign-in (M09).
export default function SignIn() {
  const { signIn, expired } = useAuth();
  const { t } = useTranslation();
  const navigation = useNavigation();
  const [mode, setMode] = useState<'password' | 'otp'>('password');
  const [identifier, setIdentifier] = useState('');
  const [secret, setSecret] = useState('');
  const [otpSent, setOtpSent] = useState(false);
  const [resendAfter, setResendAfter] = useState(60);
  const [sentAt, setSentAt] = useState(0);
  const [otpError, setOtpError] = useState('');
  const [busy, setBusy] = useState(false);

  const done = async (result: AuthResult) => {
    await signIn(result);
    void offerBiometric();
    const nav = navigation.getState();
    if (afterSignIn(nav?.routes[nav.index - 1]?.name) === 'back') router.back();
    else router.dismissTo('/');
  };

  const run = async (fn: () => Promise<void>) => {
    setBusy(true); setOtpError('');
    try { await fn(); } catch (e) {
      // A non-API failure only shows a generic message: keep the cause in the device log for support
      if (!(e instanceof ApiError)) console.error('[dang-nhap]', e instanceof Error ? `${e.name}: ${e.message}
${e.stack}` : e);
      if (mode === 'otp' && otpSent) setOtpError(formError(e));
      else Alert.alert(t('common.actions.signIn'), formError(e));
    } finally { setBusy(false); }
  };

  const sendOtp = async (): Promise<boolean> => {
    try {
      const issued = await auth.sendOtp(normalisePhone(identifier), 'Login');
      setResendAfter(issued.resendAfterSeconds || 60);
      setSentAt(Date.now());
      return true;
    } catch (e) {
      if (otpSent) setOtpError(formError(e)); else Alert.alert(t('common.actions.signIn'), formError(e));
      return false;
    }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <ScrollView contentContainerStyle={{ padding: space.lg }} keyboardShouldPersistTaps="handled">
        {expired && (
          <View style={[f.banner, { flexDirection: 'row', gap: space.sm, alignItems: 'center' }]} testID="login-expired" accessibilityLiveRegion="polite">
            <Ionicons name="time-outline" size={22} color={colors.primary} />
            <Text style={{ flex: 1, fontSize: 16, color: colors.text }}>{t('common.session.expiredBanner')}</Text>
          </View>
        )}
        <View style={{ flexDirection: 'row', gap: space.md, marginBottom: space.md }}>
          {(['password', 'otp'] as const).map((m) => (
            <Pressable key={m} style={{ minHeight: 48, justifyContent: 'center' }} accessibilityRole="tab" accessibilityState={{ selected: mode === m }} testID={`login-mode-${m}`}
              onPress={() => { setMode(m); setSecret(''); setOtpSent(false); setOtpError(''); }}>
              <Text style={{ fontWeight: mode === m ? '700' : '400', color: mode === m ? colors.primary : colors.text, fontSize: 16 }}>
                {m === 'password' ? t('common.signIn.modePassword') : t('common.signIn.modeOtp')}
              </Text>
            </Pressable>
          ))}
        </View>
        <Text style={[ui.label, f.label]}>{mode === 'password' ? t('common.signIn.identifier') : t('common.account.phone')}</Text>
        <TextInput style={[ui.input, f.input]} value={identifier} onChangeText={setIdentifier} autoCapitalize="none" autoComplete="username"
          keyboardType={mode === 'otp' ? 'phone-pad' : 'default'} editable={!(mode === 'otp' && otpSent)} testID="login-identifier" />
        {mode === 'password' ? (
          <>
            <Text style={[ui.label, f.label]}>{t('common.signIn.password')}</Text>
            <PasswordInput value={secret} onChangeText={setSecret} testID="login-password" />
            <Pressable onPress={() => router.push('/tai-khoan/quen-mat-khau')} style={[f.link, { alignSelf: 'flex-end' }]} accessibilityRole="link" testID="login-forgot">
              <Text style={f.linkText}>{t('common.signIn.forgot')}</Text>
            </Pressable>
            <Button title={t('common.actions.signIn')} loading={busy} disabled={!identifier || !secret} style={{ marginTop: space.sm, minHeight: 48 }} testID="login-submit"
              onPress={() => void run(async () => done(await auth.login(identifier.trim(), secret, DEVICE)))} />
          </>
        ) : otpSent ? (
          <>
            <View style={{ marginTop: space.lg }}>
              <OtpInput value={secret} onChange={setSecret} phone={normalisePhone(identifier)} onResend={sendOtp} resendAfter={resendAfter} sentAt={sentAt}
                error={otpError || null} testID="login-otp" />
            </View>
            <Button title={t('common.actions.signIn')} loading={busy} disabled={secret.length !== 6} style={{ marginTop: space.lg, minHeight: 48 }} testID="login-otp-submit"
              onPress={() => void run(async () => done(await auth.loginOtp(normalisePhone(identifier), secret, DEVICE)))} />
            <Button title={t('common.account.changePhone')} variant="outline" onPress={() => { setOtpSent(false); setSecret(''); setOtpError(''); }} style={{ marginTop: space.sm, minHeight: 48 }} />
          </>
        ) : (
          <Button title={t('common.signIn.sendOtp')} loading={busy} disabled={!isPhone(identifier)} style={{ marginTop: space.lg, minHeight: 48 }} testID="login-send-otp"
            onPress={() => void run(async () => { if (await sendOtp()) setOtpSent(true); })} />
        )}

        <View style={{ marginTop: space.xl, gap: space.xs }}>
          <Pressable onPress={() => router.push('/tai-khoan/dang-ky')} style={f.link} accessibilityRole="link" testID="login-register">
            <Text style={{ fontSize: 16, color: colors.text }}>{t('common.signIn.noAccount')}<Text style={f.linkText}>{t('common.actions.register')}</Text></Text>
          </Pressable>
          <Pressable onPress={() => router.push('/tai-khoan/kich-hoat')} style={f.link} accessibilityRole="link" testID="login-activate">
            <Text style={f.linkText}>{t('common.signIn.activate')}</Text>
          </Pressable>
        </View>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
