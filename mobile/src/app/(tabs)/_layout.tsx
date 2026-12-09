import { Tabs } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { cart, notifications } from '@/lib/endpoints';
import { colors } from '@/lib/theme';
import { useTranslation } from '@/i18n';

// Spec 9 bottom tabs: Trang chủ, Danh mục, Thông báo, Giỏ hàng, Tôi
const icon = (name: keyof typeof Ionicons.glyphMap) => ({ color, size }: { color: unknown; size: number }) => <Ionicons name={name} color={String(color)} size={size} />;

export default function TabsLayout() {
  const { status } = useAuth();
  const { t } = useTranslation();
  const signedIn = status === 'signedIn';
  const unread = useQuery({ queryKey: ['unread'], queryFn: notifications.unread, enabled: signedIn, refetchInterval: 60_000 });
  const basket = useQuery({ queryKey: ['cart'], queryFn: cart.get, enabled: signedIn });
  const badge = (n?: number) => (n ? (n > 99 ? '99+' : n) : undefined);
  return (
    <Tabs screenOptions={{ tabBarActiveTintColor: colors.primary, headerTintColor: colors.text }}>
      <Tabs.Screen name="index" options={{ title: t('common.tabs.home'), headerShown: false, tabBarIcon: icon('home-outline') }} />
      <Tabs.Screen name="danh-muc" options={{ title: t('common.tabs.categories'), tabBarIcon: icon('grid-outline') }} />
      <Tabs.Screen name="thong-bao" options={{ title: t('common.tabs.notifications'), tabBarIcon: icon('notifications-outline'), tabBarBadge: badge(unread.data?.total) }} />
      <Tabs.Screen name="gio-hang" options={{ title: t('common.tabs.cart'), tabBarIcon: icon('cart-outline'), tabBarBadge: badge(basket.data?.totalQuantity) }} />
      <Tabs.Screen name="toi" options={{ title: t('common.tabs.me'), tabBarIcon: icon('person-outline') }} />
    </Tabs>
  );
}
