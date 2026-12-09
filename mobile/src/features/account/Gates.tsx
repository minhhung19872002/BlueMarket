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
import { useTranslation } from '@/i18n';

/** M01: this version is below the minimum the server accepts — only the store button. */
export function ForceUpdate({ config }: { config: AppConfig }) {
  const url = Platform.OS === 'ios' ? config.appStoreUrl : config.googlePlayUrl;
  const { t } = useTranslation();
  return (
    <View style={[ui.center, { backgroundColor: colors.surface }]} testID="force-update">
      <Ionicons name="cloud-download-outline" size={56} color={colors.primary} />
      <Text style={[ui.title, { marginVertical: space.md, textAlign: 'center' }]}>{t('common.gates.updateTitle')}</Text>
      <Text style={ui.muted}>
        {t('common.gates.updateText', { current: APP_VERSION, min: config.minVersion })}
      </Text>
      {url && <Button title={Platform.OS === 'ios' ? t('common.gates.openAppStore') : t('common.gates.openPlayStore')} onPress={() => void Linking.openURL(url)} style={{ marginTop: space.lg }} />}
    </View>
  );
}

const ONBOARDED_KEY = 'onboarding-done';
export const onboardingDone = async () => (await AsyncStorage.getItem(ONBOARDED_KEY)) === '1';

// key = common.gates.slides.<key>.title / .text (translated at render time)
const SLIDES: { icon: keyof typeof Ionicons.glyphMap; key: string }[] = [
  { icon: 'storefront-outline', key: 'what' },
  { icon: 'gift-outline', key: 'gift' },
  { icon: 'people-outline', key: 'proxy' },
];

/** M02: three short pages, shown once; "Bỏ qua" ends it at once. */
export function Onboarding({ onDone }: { onDone: () => void }) {
  const [i, setI] = useState(0);
  const { t } = useTranslation();
  const finish = async () => { await AsyncStorage.setItem(ONBOARDED_KEY, '1'); onDone(); };
  const slide = SLIDES[i];
  return (
    <View style={{ flex: 1, backgroundColor: colors.surface, padding: space.xl, justifyContent: 'space-between' }} testID="onboarding">
      <Text style={{ alignSelf: 'flex-end', color: colors.muted, fontSize: 16, padding: space.sm }} onPress={() => void finish()} accessibilityRole="button">{t('common.gates.skip')}</Text>
      <View style={{ alignItems: 'center' }}>
        <Ionicons name={slide.icon} size={96} color={colors.primary} />
        <Text style={[ui.title, { fontSize: 22, marginVertical: space.lg, textAlign: 'center' }]}>{t(`common.gates.slides.${slide.key}.title`)}</Text>
        <Text style={{ fontSize: 17, lineHeight: 26, textAlign: 'center', color: colors.text }}>{t(`common.gates.slides.${slide.key}.text`)}</Text>
      </View>
      <View>
        <View style={{ flexDirection: 'row', justifyContent: 'center', gap: space.sm, marginBottom: space.lg }}>
          {SLIDES.map((_, k) => <View key={k} style={{ width: 10, height: 10, borderRadius: 5, backgroundColor: k === i ? colors.primary : colors.border }} />)}
        </View>
        <Button title={i < SLIDES.length - 1 ? t('common.gates.next') : t('common.gates.start')} testID="onboarding-next"
          onPress={() => (i < SLIDES.length - 1 ? setI(i + 1) : void finish())} />
      </View>
    </View>
  );
}

/** M03: the current privacy policy must be accepted before the app opens (Nghị định 13/2023). */
export function ConsentGate() {
  const { signOut } = useAuth();
  const { t } = useTranslation();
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
        <Text style={[ui.title, { fontSize: 18, marginBottom: space.md }]}>{page.data?.title ?? t('common.gates.consentTitle')}</Text>
        {page.isLoading ? <Loading /> : page.error ? <ErrorView error={page.error} onRetry={() => void page.refetch()} /> : <HtmlView html={page.data?.content ?? ''} />}
      </ScrollView>
      <View style={{ padding: space.lg, borderTopWidth: 1, borderTopColor: colors.border }}>
        <Text onPress={() => setAgree(!agree)} style={{ fontSize: 15, marginBottom: space.md }} accessibilityRole="checkbox" testID="consent-check">
          <Ionicons name={agree ? 'checkbox' : 'square-outline'} size={18} color={colors.primary} /> {t('common.gates.consentCheck')}
        </Text>
        {!!error && <Text style={{ color: colors.primary, marginBottom: space.sm }}>{error}</Text>}
        <Button title={t('common.gates.consentAccept')} disabled={!agree} loading={busy} onPress={() => void accept()} testID="consent-accept" />
        <Button title={t('common.gates.consentDecline')} variant="outline" onPress={() => void signOut()} style={{ marginTop: space.sm }} />
      </View>
    </View>
  );
}

/** M09: first sign-in with a default password, or an expired one (ATTT 1.3) — nothing else until it is changed. */
export function ChangePasswordGate({ onChanged }: { onChanged: () => void }) {
  const { signOut } = useAuth();
  const { t } = useTranslation();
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
      <Text style={[ui.title, { fontSize: 18, textAlign: 'center', marginVertical: space.md }]}>{t('common.gates.mustChangeTitle')}</Text>
      <Text style={ui.muted}>{t('common.gates.mustChangeText')}</Text>
      <Text style={ui.label}>{t('common.gates.currentPassword')}</Text>
      <TextInput style={ui.input} value={current} onChangeText={setCurrent} secureTextEntry testID="cp-current" />
      <Text style={ui.label}>{t('common.gates.newPassword')}</Text>
      <TextInput style={ui.input} value={next} onChangeText={setNext} secureTextEntry autoComplete="new-password" testID="cp-new" />
      {checks.map((c) => (
        <Text key={c.label} style={{ color: c.ok ? colors.success : colors.muted, marginTop: 2 }}>{c.ok ? '✓' : '•'} {c.label}</Text>
      ))}
      <Text style={ui.label}>{t('common.gates.newPasswordAgain')}</Text>
      <TextInput style={ui.input} value={again} onChangeText={setAgain} secureTextEntry testID="cp-again" />
      {again.length > 0 && again !== next && <Text style={{ color: colors.primary, marginTop: 2 }}>{t('common.forms.passwordMismatch')}</Text>}
      {!!error && <Text style={{ color: colors.primary, marginTop: space.md }}>{error}</Text>}
      <Button title={t('common.gates.changePassword')} disabled={!ok} loading={busy} onPress={() => void submit()} style={{ marginTop: space.lg }} testID="cp-submit" />
      <Button title={t('common.actions.signOut')} variant="outline" onPress={() => void signOut()} style={{ marginTop: space.sm }} />
    </ScrollView>
  );
}
