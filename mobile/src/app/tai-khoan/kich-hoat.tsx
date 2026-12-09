import { useState } from 'react';
import { Alert, KeyboardAvoidingView, Linking, Platform, Pressable, ScrollView, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { ApiError } from '@/lib/api';
import { DEVICE, useAuth } from '@/lib/auth';
import { useAppConfig } from '@/lib/appConfig';
import { colors, space } from '@/lib/theme';
import { Button, Card, styles as ui } from '@/components/ui';
import { authFlowApi, type ActivationPreview } from '@/features/account/api';
import { OtpInput, formatPhone, isPhone, normalisePhone } from '@/features/account/OtpInput';
import { Checkbox, FieldError, f, offerBiometric, useNewPassword, formError } from '@/features/account/forms';

type Step = 'phone' | 'otp' | 'confirm' | 'password';

// M06 / UC40: an account the union imported → OTP Activate → masked name + union to confirm it is theirs → password → signed in.
export default function Activate() {
  const { signIn } = useAuth();
  const params = useLocalSearchParams<{ phone?: string }>();
  const { data: config } = useAppConfig();
  const [step, setStep] = useState<Step>('phone');
  const [phone, setPhone] = useState(params.phone ? formatPhone(params.phone) : '');
  const [code, setCode] = useState('');
  const [ticket, setTicket] = useState<string | null>(null);
  const [preview, setPreview] = useState<ActivationPreview | null>(null);
  const pw = useNewPassword();
  const [accept, setAccept] = useState(false);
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
      const issued = await authFlowApi.sendOtp(target, 'Activate');
      setResendAfter(issued.resendAfterSeconds || 60);
      setSentAt(Date.now());
      return true;
    } catch (e) { setError(formError(e)); return false; }
  };

  const verify = () => run(async () => {
    const r = await authFlowApi.verifyOtp(target, 'Activate', code);
    setTicket(r.ticket);
    setPreview(await authFlowApi.activationPreview(target, r.ticket));
    setStep('confirm');
  });

  const activate = () => run(async () => {
    try {
      const result = await authFlowApi.activate({ phone: target, ticket: ticket ?? '', password: pw.password, acceptTerms: accept, device: DEVICE });
      await signIn(result);
      router.dismissTo('/');
      Alert.alert('Đã kích hoạt tài khoản', 'Chào mừng bạn đến với Chợ Tết Công đoàn 2027.');
      void offerBiometric();
    } catch (e) {
      // The ticket ran out while the password was typed: a new code is needed
      if (e instanceof ApiError && e.status === 409) { setTicket(null); setCode(''); setStep('otp'); }
      throw e;
    }
  });

  const notMe = () => {
    const hotline = config?.hotline;
    Alert.alert('Thông tin không đúng?',
      `Vui lòng không kích hoạt tài khoản này. Hãy liên hệ cán bộ công đoàn cơ sở hoặc tổng đài chăm sóc khách hàng${hotline ? ` ${hotline}` : ''} để được kiểm tra lại số điện thoại.`,
      [
        { text: 'Đóng', style: 'cancel' },
        ...(hotline ? [{ text: 'Gọi tổng đài', onPress: () => void Linking.openURL(`tel:${hotline.replace(/[^\d+]/g, '')}`) }] : []),
      ]);
    setStep('phone'); setTicket(null); setPreview(null); setCode('');
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <Stack.Screen options={{ title: 'Kích hoạt tài khoản' }} />
      <ScrollView contentContainerStyle={{ padding: space.lg, paddingBottom: 48 }} keyboardShouldPersistTaps="handled" style={{ backgroundColor: colors.surface }}>
        {step === 'phone' && (
          <>
            <Text style={{ fontSize: 16, color: colors.text, lineHeight: 24 }}>
              Công đoàn đã tạo sẵn tài khoản cho bạn? Nhập số điện thoại đã đăng ký với công đoàn để nhận mã kích hoạt.
            </Text>
            <Text style={[ui.label, f.label]}>Số điện thoại</Text>
            <TextInput style={[ui.input, f.input]} value={phone} onChangeText={setPhone} keyboardType="phone-pad" autoComplete="tel"
              textContentType="telephoneNumber" placeholder="VD: 0912 345 678" testID="activate-phone" />
            <FieldError text={error} />
            <Button title="Gửi mã kích hoạt" disabled={!isPhone(phone)} loading={busy} style={{ marginTop: space.lg, minHeight: 48 }} testID="activate-send-otp"
              onPress={() => void run(async () => { if (await sendOtp()) { setCode(''); setStep('otp'); } })} />
          </>
        )}

        {step === 'otp' && (
          <>
            <OtpInput value={code} onChange={setCode} phone={target} onResend={sendOtp} resendAfter={resendAfter} sentAt={sentAt} error={error || null} testID="activate-otp" />
            <Button title="Tiếp tục" disabled={code.length !== 6} loading={busy} onPress={() => void verify()} style={{ marginTop: space.lg, minHeight: 48 }} testID="activate-verify" />
            <Button title="Đổi số điện thoại" variant="outline" onPress={() => { setError(''); setStep('phone'); }} style={{ marginTop: space.sm, minHeight: 48 }} />
          </>
        )}

        {step === 'confirm' && preview && (
          <>
            <Text style={[ui.title, { fontSize: 18, marginBottom: space.md }]}>Đây có phải là bạn?</Text>
            <Card style={{ backgroundColor: colors.primarySoft, borderRadius: 8 }}>
              <View style={{ flexDirection: 'row', gap: space.md, alignItems: 'center' }}>
                <Ionicons name="person-circle-outline" size={48} color={colors.primary} />
                <View style={{ flex: 1 }}>
                  <Text style={{ fontSize: 18, fontWeight: '700', color: colors.text }} testID="activate-masked-name">{preview.maskedName}</Text>
                  <Text style={{ fontSize: 16, color: colors.text }}>{preview.maskedPhone}</Text>
                  {!!preview.unionName && <Text style={{ fontSize: 16, color: colors.muted, marginTop: space.xs }}>{preview.unionName}</Text>}
                </View>
              </View>
            </Card>
            <Button title="Đúng là tôi" onPress={() => setStep('password')} style={{ marginTop: space.lg, minHeight: 48 }} testID="activate-is-me" />
            <Button title="Không phải tôi" variant="outline" onPress={notMe} style={{ marginTop: space.sm, minHeight: 48 }} testID="activate-not-me" />
          </>
        )}

        {step === 'password' && (
          <>
            <Text style={{ fontSize: 16, color: colors.text }}>Đặt mật khẩu để đăng nhập những lần sau.</Text>
            {pw.fields('activate')}
            <Checkbox checked={accept} onChange={setAccept} testID="activate-accept"
              label="Tôi đồng ý với điều khoản sử dụng và chính sách xử lý dữ liệu cá nhân." />
            <Pressable onPress={() => router.push('/trang/chinh-sach-bao-mat')} style={f.link} accessibilityRole="link">
              <Text style={f.linkText}>Đọc chính sách bảo mật</Text>
            </Pressable>
            <FieldError text={error} />
            <Button title="Kích hoạt tài khoản" disabled={!pw.valid || !accept} loading={busy} onPress={() => void activate()}
              style={{ marginTop: space.lg, minHeight: 48 }} testID="activate-submit" />
          </>
        )}
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
