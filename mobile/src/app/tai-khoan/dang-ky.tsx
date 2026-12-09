import { useState } from 'react';
import { Alert, KeyboardAvoidingView, Platform, Pressable, ScrollView, TextInput } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { ApiError } from '@/lib/api';
import { DEVICE, useAuth } from '@/lib/auth';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { authFlowApi } from '@/features/account/api';
import { OtpInput, isPhone, normalisePhone } from '@/features/account/OtpInput';
import { Checkbox, DivisionFields, FieldError, UnionPicker, f, offerBiometric, useNewPassword, type DivisionValue, formError } from '@/features/account/forms';
import { useTranslation } from '@/i18n';

// M05 / UC40: họ tên, SĐT, mật khẩu, công đoàn cơ sở, tỉnh / xã → OTP Register → verify → register → signed in.
// A number already in the imported member list is sent to the activation screen (M06) instead.
export default function Register() {
  const { signIn } = useAuth();
  const { t } = useTranslation();
  const [step, setStep] = useState<'form' | 'otp'>('form');
  const [fullName, setFullName] = useState('');
  const [phone, setPhone] = useState('');
  const pw = useNewPassword();
  const [division, setDivision] = useState<DivisionValue>({ provinceCode: null, provinceName: null, wardCode: null, wardName: null });
  const [unionOrg, setUnionOrg] = useState<{ id: string; name: string } | null>(null);
  const [memberCode, setMemberCode] = useState('');
  const [accept, setAccept] = useState(false);
  const [code, setCode] = useState('');
  // Kept once the code is checked, so a retry after a refused form does not re-check a used code
  const [ticket, setTicket] = useState<string | null>(null);
  const [resendAfter, setResendAfter] = useState(60);
  const [sentAt, setSentAt] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  const target = normalisePhone(phone);
  const formOk = fullName.trim().length > 1 && isPhone(phone) && pw.valid && accept;

  const goActivate = () => router.replace({ pathname: '/tai-khoan/kich-hoat', params: { phone: target } });

  const sendOtp = async (): Promise<boolean> => {
    setError('');
    try {
      const issued = await authFlowApi.sendOtp(target, 'Register');
      setResendAfter(issued.resendAfterSeconds || 60);
      setSentAt(Date.now());
      setTicket(null);
      return true;
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && e.message.toLowerCase().includes('kích hoạt')) {
        Alert.alert(t('common.register.existingTitle'), t('common.register.existingText'), [
          { text: t('common.actions.later'), style: 'cancel' },
          { text: t('common.register.activateNow'), onPress: goActivate },
        ]);
      } else setError(formError(e));
      return false;
    }
  };

  const start = async () => {
    setBusy(true);
    try { if (await sendOtp()) { setCode(''); setStep('otp'); } } finally { setBusy(false); }
  };

  const finish = async () => {
    setBusy(true); setError('');
    try {
      const tk = ticket ?? (await authFlowApi.verifyOtp(target, 'Register', code)).ticket;
      setTicket(tk);
      const result = await authFlowApi.register({
        target, ticket: tk, password: pw.password, fullName: fullName.trim(), acceptTerms: accept, device: DEVICE,
        member: { unionOrganizationId: unionOrg?.id ?? null, provinceCode: division.provinceCode, wardCode: division.wardCode, memberCode: memberCode.trim() || null },
      });
      await signIn(result);
      router.dismissTo('/');
      Alert.alert(t('common.register.successTitle'), t('common.app.welcome'));
      void offerBiometric();
    } catch (e) {
      // A field error from the form means going back to fix it
      if (e instanceof ApiError && e.fieldErrors.some((x) => !/code|ticket/i.test(x.field))) setStep('form');
      // An expired ticket needs a new code
      if (e instanceof ApiError && e.status === 409 && /xác thực/i.test(e.message)) setTicket(null);
      setError(formError(e));
    } finally { setBusy(false); }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <Stack.Screen options={{ title: t('common.register.title') }} />
      <ScrollView contentContainerStyle={{ padding: space.lg, paddingBottom: 48 }} keyboardShouldPersistTaps="handled" style={{ backgroundColor: colors.surface }}>
        {step === 'form' ? (
          <>
            <Text style={[ui.label, f.label]}>{t('common.account.fullName')}</Text>
            <TextInput style={[ui.input, f.input]} value={fullName} onChangeText={setFullName} autoComplete="name" textContentType="name" testID="register-name" />
            <Text style={[ui.label, f.label]}>{t('common.account.phone')}</Text>
            <TextInput style={[ui.input, f.input]} value={phone} onChangeText={setPhone} keyboardType="phone-pad" autoComplete="tel" textContentType="telephoneNumber"
              placeholder={t('common.account.phonePlaceholder')} testID="register-phone" />
            {phone.length > 0 && !isPhone(phone) && <FieldError text={t('common.account.phoneInvalid')} />}
            {pw.fields('register')}
            <DivisionFields value={division} onChange={setDivision} testID="register-division" />
            <UnionPicker value={unionOrg} provinceCode={division.provinceCode} onChange={setUnionOrg} testID="register-union" />
            <Text style={[ui.label, f.label]}>{t('common.register.memberCode')}</Text>
            <TextInput style={[ui.input, f.input]} value={memberCode} onChangeText={setMemberCode} autoCapitalize="characters" maxLength={30} testID="register-member-code" />
            <Checkbox checked={accept} onChange={setAccept} testID="register-accept"
              label={t('common.account.acceptTerms')} />
            <Pressable onPress={() => router.push('/trang/chinh-sach-bao-mat')} style={f.link} accessibilityRole="link">
              <Text style={f.linkText}>{t('common.account.readPrivacy')}</Text>
            </Pressable>
            <FieldError text={error} />
            <Button title={t('common.account.sendCode')} disabled={!formOk} loading={busy} onPress={() => void start()} style={{ marginTop: space.lg, minHeight: 48 }} testID="register-send-otp" />
            <Pressable onPress={goActivate} style={[f.link, { marginTop: space.md }]} accessibilityRole="link" testID="register-go-activate">
              <Text style={f.linkText}>{t('common.register.goActivate')}</Text>
            </Pressable>
          </>
        ) : (
          <>
            <OtpInput value={code} onChange={(c) => { setCode(c); setTicket(null); }} phone={target} onResend={sendOtp} resendAfter={resendAfter} sentAt={sentAt} error={error || null} testID="register-otp" />
            <Button title={t('common.register.submit')} disabled={code.length !== 6} loading={busy} onPress={() => void finish()}
              style={{ marginTop: space.lg, minHeight: 48 }} testID="register-submit" />
            <Button title={t('common.register.editInfo')} variant="outline" onPress={() => { setError(''); setStep('form'); }} style={{ marginTop: space.sm, minHeight: 48 }} />
          </>
        )}
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
