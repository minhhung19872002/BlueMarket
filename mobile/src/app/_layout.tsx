import { useEffect } from 'react';
import { Stack, router } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { View, Text } from 'react-native';
import * as Notifications from 'expo-notifications';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { QueryClient } from '@tanstack/react-query';
import { PersistQueryClientProvider } from '@tanstack/react-query-persist-client';
import { createAsyncStoragePersister } from '@tanstack/query-async-storage-persister';
import { AuthProvider, useAuth } from '@/lib/auth';
import { linkOf } from '@/lib/push';
import { routeFor } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, styles } from '@/components/ui';

const queryClient = new QueryClient({
  defaultOptions: { queries: { staleTime: 60_000, gcTime: 24 * 3600_000, retry: 1 } },
});

// Offline cache (spec 9, weak networks): only the public catalogue (home, categories) is kept on the phone
const persister = createAsyncStoragePersister({ storage: AsyncStorage, key: 'chotet-cache' });
const PERSISTED = new Set(['home', 'categories', 'hot-keywords']);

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
  const { status } = useAuth();

  // A tapped push notification opens the screen it is about
  useEffect(() => {
    const sub = Notifications.addNotificationResponseReceivedListener((r) => {
      const to = routeFor(linkOf(r.notification));
      if (to) router.push(to as never);
    });
    return () => sub.remove();
  }, []);

  if (status === 'locked') return <LockScreen />;
  return (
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
  );
}

export default function RootLayout() {
  return (
    <PersistQueryClientProvider
      client={queryClient}
      persistOptions={{ persister, maxAge: 24 * 3600_000, dehydrateOptions: { shouldDehydrateQuery: (q) => PERSISTED.has(String(q.queryKey[0])) && q.state.status === 'success' } }}
    >
      <AuthProvider>
        <StatusBar style="dark" />
        <Shell />
      </AuthProvider>
    </PersistQueryClientProvider>
  );
}
