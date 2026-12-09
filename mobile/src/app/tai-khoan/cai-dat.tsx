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
import { LANGUAGES, useTranslation } from '@/i18n';

// key = common.settings.categories.<key> (label) and <key>Sub (description), translated at render time
const CATEGORIES: { value: NotificationCategory; key: string }[] = [
  { value: 'Order', key: 'order' },
  { value: 'Wallet', key: 'wallet' },
  { value: 'Promotion', key: 'promotion' },
  { value: 'Activity', key: 'activity' },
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
  const { t } = useTranslation();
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
    onError: (e) => { Alert.alert(t('common.settings.saveFailed'), formError(e)); void prefs.refetch(); },
  });
  const pushOn = (c: NotificationCategory) => prefs.data?.prefs.find((p) => p.category === c && p.channel === 'Push');

  const clearCache = () => Alert.alert(t('common.settings.clearCache'), t('common.settings.clearCacheText'), [
    { text: t('common.actions.cancel'), style: 'cancel' },
    {
      text: t('common.actions.delete'), onPress: () => void (async () => {
        queryClient.clear();
        await AsyncStorage.removeItem('chotet-cache').catch(() => undefined);
        Alert.alert(t('common.settings.clearCache'), t('common.settings.cacheCleared'));
      })(),
    },
  ]);

  const logout = () => Alert.alert(t('common.actions.signOut'), t('common.settings.signOutText'), [
    { text: t('common.actions.cancel'), style: 'cancel' },
    { text: t('common.actions.signOut'), style: 'destructive', onPress: () => void signOut().then(() => router.dismissTo('/')) },
  ]);

  return (
    <ScrollView contentContainerStyle={{ paddingBottom: 48 }}>
      <Stack.Screen options={{ title: t('common.settings.title') }} />

      {signedIn && canBio && (
        <>
          <Section title={t('common.settings.signInSection')} />
          <Row icon="finger-print" label={t('common.settings.biometric')} sub={t('common.settings.biometricSub')}>
            <Switch value={bio} onValueChange={(v) => { setBio(v); void session.setBiometric(v); }} trackColor={{ true: colors.primary }}
              accessibilityLabel={t('common.settings.biometric')} testID="settings-biometric" />
          </Row>
        </>
      )}

      {signedIn && (
        <>
          <Section title={t('common.settings.pushSection')} />
          {prefs.isError ? (
            <Row icon="alert-circle-outline" label={t('common.settings.prefsFailed')} sub={t('common.settings.tapToRetry')} onPress={() => void prefs.refetch()} />
          ) : CATEGORIES.map((c) => {
            const p = pushOn(c.value);
            const label = t(`common.settings.categories.${c.key}`);
            return (
              <Row key={c.value} icon="notifications-outline" label={label} sub={t(`common.settings.categories.${c.key}Sub`)}>
                <Switch value={p?.enabled ?? false} disabled={!p || p.locked} trackColor={{ true: colors.primary }} accessibilityLabel={t('common.settings.pushLabel', { category: label })}
                  onValueChange={(v) => savePref.mutate({ category: c.value, enabled: v })} testID={`settings-push-${c.value.toLowerCase()}`} />
              </Row>
            );
          })}
        </>
      )}

      <Section title={t('common.settings.displaySection')} />
      <Row icon="language-outline" label={t('common.settings.language')} testID="settings-language">
        <View style={{ flexDirection: 'row', gap: space.xs }}>
          {LANGUAGES.map((lng) => {
            const on = settings.language === lng;
            return (
              <Pressable key={lng} onPress={() => void settings.set({ language: lng })} style={[s.chip, on && s.chipOn]} accessibilityRole="radio"
                accessibilityState={{ selected: on }} testID={`settings-language-${lng}`}>
                <Text style={{ fontSize: 14, color: on ? colors.primary : colors.text, fontWeight: on ? '700' : '400' }}>{t(`common.settings.languages.${lng}`)}</Text>
              </Pressable>
            );
          })}
        </View>
      </Row>
      <Row icon="cellular-outline" label={t('common.settings.dataSaver')} sub={t('common.settings.dataSaverSub')}>
        <Switch value={settings.dataSaver} onValueChange={(v) => void settings.set({ dataSaver: v })} trackColor={{ true: colors.primary }}
          accessibilityLabel={t('common.settings.dataSaver')} testID="settings-data-saver" />
      </Row>
      <Row icon="text-outline" label={t('common.settings.largeText')} sub={t('common.settings.largeTextSub')}>
        <Switch value={settings.largeText} onValueChange={(v) => void settings.set({ largeText: v })} trackColor={{ true: colors.primary }}
          accessibilityLabel={t('common.settings.largeText')} testID="settings-large-text" />
      </Row>
      <Row icon="trash-bin-outline" label={t('common.settings.clearCache')} onPress={clearCache} testID="settings-clear-cache" />

      <Section title={t('common.settings.infoSection')} />
      <Row icon="shield-checkmark-outline" label={t('common.settings.privacy')} onPress={() => router.push('/trang/chinh-sach-bao-mat')} testID="settings-privacy" />
      <Row icon="information-circle-outline" label={t('common.settings.version')} sub={APP_VERSION} testID="settings-version" />

      {signedIn && (
        <>
          <Section title={t('common.settings.accountSection')} />
          <Row icon="person-remove-outline" label={t('common.settings.deleteAccount')} onPress={() => router.push('/tai-khoan/xoa-tai-khoan')} testID="settings-delete-account" />
          <View style={{ padding: space.lg }}>
            <Button title={t('common.actions.signOut')} variant="outline" onPress={logout} style={{ minHeight: 48 }} testID="settings-logout" />
          </View>
        </>
      )}
      <Text style={[ui.muted, { margin: space.lg }]}>{t('common.app.footer')}</Text>
    </ScrollView>
  );
}

const s = StyleSheet.create({
  section: { fontSize: 14, fontWeight: '700', color: colors.muted, paddingHorizontal: space.lg, paddingTop: space.lg, paddingBottom: space.xs, textTransform: 'uppercase' },
  row: { flexDirection: 'row', alignItems: 'center', gap: space.md, minHeight: 56, paddingHorizontal: space.lg, paddingVertical: space.sm, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  label: { fontSize: 16, color: colors.text },
  sub: { fontSize: 14, color: colors.muted },
  chip: { minHeight: 40, paddingHorizontal: space.md, borderWidth: 1, borderColor: colors.border, borderRadius: 20, alignItems: 'center', justifyContent: 'center' },
  chipOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
});
