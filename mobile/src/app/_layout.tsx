import { useTranslation } from '@/i18n';
import { useEffect, useState } from 'react';
import { Stack, router } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { Alert, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import * as Notifications from 'expo-notifications';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { QueryClient, useQuery } from '@tanstack/react-query';
import { PersistQueryClientProvider } from '@tanstack/react-query-persist-client';
import { createAsyncStoragePersister } from '@tanstack/query-async-storage-persister';
import { AuthProvider, useAuth } from '@/lib/auth';
import { linkOf } from '@/lib/push';
import { routeFor } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, styles } from '@/components/ui';
import { api, refreshSession } from '@/lib/api';
import { APP_VERSION, compareVersions, useAppConfig } from '@/lib/appConfig';
import { useIdleTimeout } from '@/lib/idle';
import { ChangePasswordGate, ConsentGate, ForceUpdate, Onboarding, onboardingDone } from '@/features/account/Gates';
import { consentApi } from '@/features/account/api';
import { SafeAreaView } from 'react-native-safe-area-context';
import { recordAppVisit } from '@/features/comms/visits';
import { CaptchaHost } from '@/lib/captcha';
import { withMonitoring } from '@/lib/monitoring';
import { warnIfRooted } from '@/lib/deviceIntegrity';
import type { AuthUser } from '@/lib/types';

const queryClient = new QueryClient({
  defaultOptions: { queries: { staleTime: 60_000, gcTime: 24 * 3600_000, retry: 1 } },
});

// Offline cache (spec 9, weak networks): only the public catalogue (home, categories) is kept on the phone
const persister = createAsyncStoragePersister({ storage: AsyncStorage, key: 'chotet-cache' });
const PERSISTED = new Set(['home', 'categories', 'hot-keywords', 'app-config']);

// Gates render outside the navigator (no header): keep them clear of the notch and the home indicator
const Safe = ({ children }: { children: React.ReactNode }) => (
  <SafeAreaView style={{ flex: 1, backgroundColor: colors.surface }} edges={['top', 'bottom']}>{children}</SafeAreaView>
);

function LockScreen() {
  const { unlock, signOut } = useAuth();
  const { t } = useTranslation();
  useEffect(() => { void unlock(); }, [unlock]);
  return (
    <View style={[styles.center, { backgroundColor: colors.surface }]}>
      <Text style={[styles.title, { marginBottom: space.lg }]}>{t('common.lock.title')}</Text>
      <Button title={t('common.lock.unlock')} onPress={() => void unlock()} testID="unlock" />
      <Button title={t('common.lock.otherAccount')} variant="outline" onPress={() => void signOut()} style={{ marginTop: space.md }} />
    </View>
  );
}

function Shell() {
  const { status, expire } = useAuth();
  const { t } = useTranslation();
  const signedIn = status === 'signedIn';
  const config = useAppConfig();
  const [onboarded, setOnboarded] = useState<boolean | null>(null);
  useEffect(() => { void onboardingDone().then(setOnboarded); }, []);
  // UC56: one visit per app launch (anonymous id kept on the phone)
  useEffect(() => { void recordAppVisit().catch(() => undefined); }, []);
  useEffect(() => { void warnIfRooted(); }, []);
  // M03 / M09: a signed-in user first accepts the current privacy policy, then replaces a default or expired password
  const consent = useQuery({ queryKey: ['consent'], queryFn: consentApi.status, enabled: signedIn });
  const me = useQuery({ queryKey: ['me'], queryFn: () => api<AuthUser>('/account/me'), enabled: signedIn });
  // ATTT 2.1: the server's idle timeout, counted from the last touch (and time in the background)
  const touch = useIdleTimeout(config.data?.idleTimeoutMinutes, signedIn, () => {
    void expire().then(() => Alert.alert(t('common.session.expiredTitle'), t('common.session.expiredText')));
  });

  // A tapped push notification opens the screen it is about
  useEffect(() => {
    const sub = Notifications.addNotificationResponseReceivedListener((r) => {
      const to = routeFor(linkOf(r.notification));
      if (to) router.push(to as never);
    });
    return () => sub.remove();
  }, []);

  if (config.data && compareVersions(APP_VERSION, config.data.minVersion) < 0) return <Safe><ForceUpdate config={config.data} /></Safe>;
  if (onboarded === null || status === 'checking') return null;
  const intro = <Safe><Onboarding onDone={() => setOnboarded(true)} /></Safe>;
  // The lock / consent / password gates replace the app: nothing under them may call the API
  const gated = status === 'locked' || (signedIn && consent.data && !consent.data.accepted) || (signedIn && me.data?.mustChangePassword);
  if (!onboarded && gated) return intro;
  if (status === 'locked') return <Safe><LockScreen /></Safe>;
  if (signedIn && consent.data && !consent.data.accepted) return <Safe><ConsentGate /></Safe>;
  if (signedIn && me.data?.mustChangePassword) return (
    <Safe><ChangePasswordGate onChanged={() => {
      // The old access token still carries "must change password": take a fresh one before anything else is called
      void refreshSession().then(() => Promise.all([me.refetch(), consent.refetch()]));
    }} /></Safe>
  );
  return (
    <View style={{ flex: 1 }} onTouchStart={touch}>
      {/* The intro lies over the app instead of replacing it (L253): when it closed, the navigator mounted from scratch and
          dropped the first tap on a tab or a checkbox while it set itself up. Hidden from accessibility until then. */}
      <View style={{ flex: 1 }} accessibilityElementsHidden={!onboarded} importantForAccessibility={onboarded ? 'auto' : 'no-hide-descendants'}>
      {/* headerTransparent: false — with Liquid Glass (iOS 26) expo-router makes a header without a background transparent
          and lays the screen out under it: the first line of every stack screen (sign-in tabs, form labels) sat under the bar
          and could not be tapped (L240). An opaque bar keeps the content below it on every iOS version. */}
    <Stack screenOptions={{ headerTransparent: false, headerTintColor: colors.primary, headerBackTitle: t('common.actions.back'), contentStyle: { backgroundColor: colors.bg } }}>
      <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
      <Stack.Screen name="product/[id]" options={{ title: t('common.nav.productDetail') }} />
      <Stack.Screen name="danh-muc/[slug]" options={{ title: t('common.nav.category') }} />
      <Stack.Screen name="tim-kiem" options={{ title: t('common.nav.search') }} />
      <Stack.Screen name="tim-kiem-anh" options={{ title: t('common.nav.imageSearch') }} />
      <Stack.Screen name="quet-qr" options={{ title: t('common.nav.scanQr') }} />
      <Stack.Screen name="dang-nhap" options={{ title: t('common.nav.signIn'), presentation: 'modal' }} />
      <Stack.Screen name="thanh-toan" options={{ title: t('common.nav.checkout') }} />
      <Stack.Screen name="don-hang/index" options={{ title: t('common.nav.orders') }} />
      <Stack.Screen name="don-hang/[code]" options={{ title: t('common.nav.orderDetail') }} />
      <Stack.Screen name="kho-voucher" options={{ title: t('common.nav.voucherWallet') }} />
      <Stack.Screen name="mua-ho" options={{ title: t('common.nav.proxyOrder') }} />
    </Stack>
      </View>
      {!onboarded && <View style={StyleSheet.absoluteFill}>{intro}</View>}
    </View>
  );
}

function RootLayout() {
  return (
    <PersistQueryClientProvider
      client={queryClient}
      persistOptions={{ persister, maxAge: 24 * 3600_000, dehydrateOptions: { shouldDehydrateQuery: (q) => PERSISTED.has(String(q.queryKey[0])) && q.state.status === 'success' } }}
    >
      <AuthProvider>
        <StatusBar style="dark" />
        <Shell />
        <CaptchaHost />
      </AuthProvider>
    </PersistQueryClientProvider>
  );
}

export default withMonitoring(RootLayout);
