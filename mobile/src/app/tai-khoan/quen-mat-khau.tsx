import { useState } from 'react';
import { Alert, KeyboardAvoidingView, Platform, ScrollView, TextInput } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { ApiError } from '@/lib/api';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { authFlowApi } from '@/features/account/api';
import { OtpInput, isPhone, normalisePhone } from '@/features/account/OtpInput';
import { FieldError, f, useNewPassword, formError } from '@/features/account/forms';
import { useTranslation } from '@/i18n';

// M08 / UC40: SĐT → OTP ResetPassword → new password (server rules) → back to sign-in.
export default function ForgotPassword() {
  const { t } = useTranslation();
  const [step, setStep] = useState<'phone' | 'otp' | 'password'>('phone');
  const [phone, setPhone] = useState('');
  const [code, setCode] = useState('');
  const [ticket, setTicket] = useState<string | null>(null);
  const pw = useNewPassword();
  const [resendAfter, setResendAfter] = useState(60);
  const [sentAt, setSentAt] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const target = normalisePhone(phone);

  const run = async (fn: () => Promise<void>) => {
    setBusy(true); setError('');
    try { await fn(); } catch (e) { setError(formError(e)); } finally { setBusy(false); }
  };

  const sendOtp = async (): Promise<boolean> => {
    setError('');
    try {
      const issued = await authFlowApi.forgotPassword(target);
      setResendAfter(issued.resendAfterSeconds || 60);
      setSentAt(Date.now());
      return true;
    } catch (e) { setError(formError(e)); return false; }
  };

  const reset = () => run(async () => {
    try {
      const r = await authFlowApi.resetPassword(target, ticket ?? '', pw.password);
      Alert.alert(t('common.forgot.doneTitle'), r.message || t('common.forgot.doneText'), [{ text: t('common.actions.signIn'), onPress: () => router.back() }]);
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) { setTicket(null); setCode(''); setStep('otp'); }
      throw e;
    }
  });

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <Stack.Screen options={{ title: t('common.forgot.title') }} />
      <ScrollView contentContainerStyle={{ padding: space.lg, paddingBottom: 48 }} keyboardShouldPersistTaps="handled" style={{ backgroundColor: colors.surface }}>
        {step === 'phone' && (
          <>
            <Text style={{ fontSize: 16, color: colors.text, lineHeight: 24 }}>{t('common.forgot.intro')}</Text>
            <Text style={[ui.label, f.label]}>{t('common.account.phone')}</Text>
            <TextInput style={[ui.input, f.input]} value={phone} onChangeText={setPhone} keyboardType="phone-pad" autoComplete="tel"
              textContentType="telephoneNumber" placeholder={t('common.account.phonePlaceholder')} testID="forgot-phone" />
            <FieldError text={error} />
            <Button title={t('common.account.sendCode')} disabled={!isPhone(phone)} loading={busy} style={{ marginTop: space.lg, minHeight: 48 }} testID="forgot-send-otp"
              onPress={() => void run(async () => { if (await sendOtp()) { setCode(''); setStep('otp'); } })} />
          </>
        )}
        {step === 'otp' && (
          <>
            <OtpInput value={code} onChange={setCode} phone={target} onResend={sendOtp} resendAfter={resendAfter} sentAt={sentAt} error={error || null} testID="forgot-otp" />
            <Button title={t('common.actions.continue')} disabled={code.length !== 6} loading={busy} style={{ marginTop: space.lg, minHeight: 48 }} testID="forgot-verify"
              onPress={() => void run(async () => { setTicket((await authFlowApi.verifyOtp(target, 'ResetPassword', code)).ticket); setStep('password'); })} />
            <Button title={t('common.account.changePhone')} variant="outline" onPress={() => { setError(''); setStep('phone'); }} style={{ marginTop: space.sm, minHeight: 48 }} />
          </>
        )}
        {step === 'password' && (
          <>
            {pw.fields('forgot')}
            <FieldError text={error} />
            <Button title={t('common.forgot.submit')} disabled={!pw.valid} loading={busy} onPress={() => void reset()} style={{ marginTop: space.lg, minHeight: 48 }} testID="forgot-submit" />
          </>
        )}
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
