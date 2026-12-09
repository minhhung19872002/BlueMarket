import '@/i18n';
import { useEffect, useState } from 'react';
import { Stack, router } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { Alert, View } from 'react-native';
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

function LockScreen() {
  const { unlock, signOut } = useAuth();
  useEffect(() => { void unlock(); }, [unlock]);
  return (
    <View style={[styles.center, { backgroundColor: colors.surface }]}>
      <Text style={[styles.title, { marginBottom: space.lg }]}>Mở khoá bằng vân tay / khuôn mặt</Text>
      <Button title="Mở khoá" onPress={() => void unlock()} testID="unlock" />
      <Button title="Đăng nhập bằng tài khoản khác" variant="outline" onPress={() => void signOut()} style={{ marginTop: space.md }} />
    </View>
  );
}

function Shell() {
  const { status, expire } = useAuth();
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
    void expire().then(() => Alert.alert('Phiên làm việc đã hết hạn', 'Vui lòng đăng nhập lại để tiếp tục.'));
  });

  // A tapped push notification opens the screen it is about
  useEffect(() => {
    const sub = Notifications.addNotificationResponseReceivedListener((r) => {
      const to = routeFor(linkOf(r.notification));
      if (to) router.push(to as never);
    });
    return () => sub.remove();
  }, []);

  if (config.data && compareVersions(APP_VERSION, config.data.minVersion) < 0) return <ForceUpdate config={config.data} />;
  if (onboarded === null || status === 'checking') return null;
  if (!onboarded) return <Onboarding onDone={() => setOnboarded(true)} />;
  if (status === 'locked') return <LockScreen />;
  if (signedIn && consent.data && !consent.data.accepted) return <ConsentGate />;
  if (signedIn && me.data?.mustChangePassword) return (
    <ChangePasswordGate onChanged={() => {
      // The old access token still carries "must change password": take a fresh one before anything else is called
      void refreshSession().then(() => Promise.all([me.refetch(), consent.refetch()]));
    }} />
  );
  return (
    <View style={{ flex: 1 }} onTouchStart={touch}>
    <Stack screenOptions={{ headerTintColor: colors.primary, headerBackTitle: 'Quay lại', contentStyle: { backgroundColor: colors.bg } }}>
      <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
      <Stack.Screen name="product/[id]" options={{ title: 'Chi tiết sản phẩm' }} />
      <Stack.Screen name="danh-muc/[slug]" options={{ title: 'Danh mục' }} />
      <Stack.Screen name="tim-kiem" options={{ title: 'Tìm kiếm' }} />
      <Stack.Screen name="tim-kiem-anh" options={{ title: 'Tìm bằng hình ảnh' }} />
      <Stack.Screen name="quet-qr" options={{ title: 'Quét mã QR sản phẩm' }} />
      <Stack.Screen name="dang-nhap" options={{ title: 'Đăng nhập', presentation: 'modal' }} />
      <Stack.Screen name="thanh-toan" options={{ title: 'Thanh toán' }} />
      <Stack.Screen name="don-hang/index" options={{ title: 'Đơn mua' }} />
      <Stack.Screen name="don-hang/[code]" options={{ title: 'Chi tiết đơn hàng' }} />
      <Stack.Screen name="kho-voucher" options={{ title: 'Kho voucher' }} />
      <Stack.Screen name="mua-ho" options={{ title: 'Mua hộ đoàn viên' }} />
    </Stack>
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
