import { useState } from 'react';
import { Linking, Platform, ScrollView, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import Ionicons from '@expo/vector-icons/Ionicons';
import { HtmlView } from '@/components/HtmlView';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { APP_VERSION, passwordChecks, useAppConfig, type AppConfig } from '@/lib/appConfig';
import { useAuth } from '@/lib/auth';
import { colors, space } from '@/lib/theme';
import { consentApi, passwordApi, PRIVACY_SLUG } from './api';

/** M01: this version is below the minimum the server accepts — only the store button. */
export function ForceUpdate({ config }: { config: AppConfig }) {
  const url = Platform.OS === 'ios' ? config.appStoreUrl : config.googlePlayUrl;
  return (
    <View style={[ui.center, { backgroundColor: colors.surface }]} testID="force-update">
      <Ionicons name="cloud-download-outline" size={56} color={colors.primary} />
      <Text style={[ui.title, { marginVertical: space.md, textAlign: 'center' }]}>Cần cập nhật ứng dụng</Text>
      <Text style={ui.muted}>
        Phiên bản {APP_VERSION} đã cũ. Vui lòng cập nhật lên phiên bản {config.minVersion} trở lên để tiếp tục mua sắm an toàn.
      </Text>
      {url && <Button title={Platform.OS === 'ios' ? 'Mở App Store' : 'Mở CH Play'} onPress={() => void Linking.openURL(url)} style={{ marginTop: space.lg }} />}
    </View>
  );
}

const ONBOARDED_KEY = 'onboarding-done';
export const onboardingDone = async () => (await AsyncStorage.getItem(ONBOARDED_KEY)) === '1';

const SLIDES: { icon: keyof typeof Ionicons.glyphMap; title: string; text: string }[] = [
  { icon: 'storefront-outline', title: 'Chợ Tết Công đoàn là gì?', text: 'Phiên chợ trực tuyến của Tổng Liên đoàn Lao động Việt Nam: hàng Việt chất lượng, giá ưu đãi cho đoàn viên, người lao động dịp Tết.' },
  { icon: 'gift-outline', title: 'Dùng phiếu quà tặng Công đoàn', text: 'Phiếu quà tặng có sẵn trong Kho voucher. Khi thanh toán, chọn phiếu và nhập mã OTP gửi về số điện thoại của bạn.' },
  { icon: 'people-outline', title: 'Mua hộ cho người thân, đồng nghiệp', text: 'Cán bộ công đoàn cơ sở có thể đặt hàng hộ và nhận hàng hộ cho đoàn viên ở vùng sâu, vùng xa.' },
];

/** M02: three short pages, shown once; "Bỏ qua" ends it at once. */
export function Onboarding({ onDone }: { onDone: () => void }) {
  const [i, setI] = useState(0);
  const finish = async () => { await AsyncStorage.setItem(ONBOARDED_KEY, '1'); onDone(); };
  const slide = SLIDES[i];
  return (
    <View style={{ flex: 1, backgroundColor: colors.surface, padding: space.xl, justifyContent: 'space-between' }} testID="onboarding">
      <Text style={{ alignSelf: 'flex-end', color: colors.muted, fontSize: 16, padding: space.sm }} onPress={() => void finish()} accessibilityRole="button">Bỏ qua</Text>
      <View style={{ alignItems: 'center' }}>
        <Ionicons name={slide.icon} size={96} color={colors.primary} />
        <Text style={[ui.title, { fontSize: 22, marginVertical: space.lg, textAlign: 'center' }]}>{slide.title}</Text>
        <Text style={{ fontSize: 17, lineHeight: 26, textAlign: 'center', color: colors.text }}>{slide.text}</Text>
      </View>
      <View>
        <View style={{ flexDirection: 'row', justifyContent: 'center', gap: space.sm, marginBottom: space.lg }}>
          {SLIDES.map((_, k) => <View key={k} style={{ width: 10, height: 10, borderRadius: 5, backgroundColor: k === i ? colors.primary : colors.border }} />)}
        </View>
        <Button title={i < SLIDES.length - 1 ? 'Tiếp theo' : 'Bắt đầu mua sắm'} testID="onboarding-next"
          onPress={() => (i < SLIDES.length - 1 ? setI(i + 1) : void finish())} />
      </View>
    </View>
  );
}

/** M03: the current privacy policy must be accepted before the app opens (Nghị định 13/2023). */
export function ConsentGate() {
  const { signOut } = useAuth();
  const client = useQueryClient();
  const page = useQuery({ queryKey: ['cms', PRIVACY_SLUG], queryFn: () => consentApi.page(PRIVACY_SLUG) });
  const [agree, setAgree] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const accept = async () => {
    setBusy(true); setError('');
    try { client.setQueryData(['consent'], await consentApi.accept()); } catch (e) { setError(errorMessage(e)); } finally { setBusy(false); }
  };
  return (
    <View style={{ flex: 1, backgroundColor: colors.surface }} testID="consent-gate">
      <ScrollView contentContainerStyle={{ padding: space.lg }}>
        <Text style={[ui.title, { fontSize: 18, marginBottom: space.md }]}>{page.data?.title ?? 'Chính sách xử lý dữ liệu cá nhân'}</Text>
        {page.isLoading ? <Loading /> : page.error ? <ErrorView error={page.error} onRetry={() => void page.refetch()} /> : <HtmlView html={page.data?.content ?? ''} />}
      </ScrollView>
      <View style={{ padding: space.lg, borderTopWidth: 1, borderTopColor: colors.border }}>
        <Text onPress={() => setAgree(!agree)} style={{ fontSize: 15, marginBottom: space.md }} accessibilityRole="checkbox" testID="consent-check">
          <Ionicons name={agree ? 'checkbox' : 'square-outline'} size={18} color={colors.primary} /> Tôi đã đọc và đồng ý cho xử lý dữ liệu cá nhân theo chính sách trên.
        </Text>
        {!!error && <Text style={{ color: colors.primary, marginBottom: space.sm }}>{error}</Text>}
        <Button title="Đồng ý và tiếp tục" disabled={!agree} loading={busy} onPress={() => void accept()} testID="consent-accept" />
        <Button title="Không đồng ý, đăng xuất" variant="outline" onPress={() => void signOut()} style={{ marginTop: space.sm }} />
      </View>
    </View>
  );
}

/** M09: first sign-in with a default password, or an expired one (ATTT 1.3) — nothing else until it is changed. */
export function ChangePasswordGate({ onChanged }: { onChanged: () => void }) {
  const { signOut } = useAuth();
  const { data: config } = useAppConfig();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [again, setAgain] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const checks = passwordChecks(config?.passwordRules, next);
  const ok = current.length > 0 && checks.every((c) => c.ok) && next === again;
  const submit = async () => {
    setBusy(true); setError('');
    try { await passwordApi.change(current, next); onChanged(); } catch (e) { setError(errorMessage(e)); } finally { setBusy(false); }
  };
  return (
    <ScrollView style={{ backgroundColor: colors.surface }} contentContainerStyle={{ padding: space.lg }} testID="change-password-gate" keyboardShouldPersistTaps="handled">
      <Ionicons name="lock-closed-outline" size={48} color={colors.primary} style={{ alignSelf: 'center' }} />
      <Text style={[ui.title, { fontSize: 18, textAlign: 'center', marginVertical: space.md }]}>Bạn cần đổi mật khẩu</Text>
      <Text style={ui.muted}>Mật khẩu hiện tại là mật khẩu mặc định hoặc đã hết hạn. Vui lòng đặt mật khẩu mới để tiếp tục.</Text>
      <Text style={ui.label}>Mật khẩu hiện tại</Text>
      <TextInput style={ui.input} value={current} onChangeText={setCurrent} secureTextEntry testID="cp-current" />
      <Text style={ui.label}>Mật khẩu mới</Text>
      <TextInput style={ui.input} value={next} onChangeText={setNext} secureTextEntry autoComplete="new-password" testID="cp-new" />
      {checks.map((c) => (
        <Text key={c.label} style={{ color: c.ok ? colors.success : colors.muted, marginTop: 2 }}>{c.ok ? '✓' : '•'} {c.label}</Text>
      ))}
      <Text style={ui.label}>Nhập lại mật khẩu mới</Text>
      <TextInput style={ui.input} value={again} onChangeText={setAgain} secureTextEntry testID="cp-again" />
      {again.length > 0 && again !== next && <Text style={{ color: colors.primary, marginTop: 2 }}>Mật khẩu nhập lại chưa khớp.</Text>}
      {!!error && <Text style={{ color: colors.primary, marginTop: space.md }}>{error}</Text>}
      <Button title="Đổi mật khẩu" disabled={!ok} loading={busy} onPress={() => void submit()} style={{ marginTop: space.lg }} testID="cp-submit" />
      <Button title="Đăng xuất" variant="outline" onPress={() => void signOut()} style={{ marginTop: space.sm }} />
    </ScrollView>
  );
}
