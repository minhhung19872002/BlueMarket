import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { router, type Href } from 'expo-router';
import { Image } from '@/components/AppImage';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { api } from '@/lib/api';
import { union } from '@/lib/endpoints';
import { useAuth } from '@/lib/auth';
import { useFeature } from '@/lib/appConfig';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import type { AuthUser, OrderTab } from '@/lib/types';

interface Membership { tierLabel: string }
interface UnionMembership { unionPath: string | null }

const Item = ({ icon, label, to, testID }: { icon: keyof typeof Ionicons.glyphMap; label: string; to: Href; testID?: string }) => (
  <Pressable style={s.item} onPress={() => router.push(to)} accessibilityRole="button" testID={testID}>
    <Ionicons name={icon} size={22} color={colors.primary} />
    <Text style={s.itemText}>{label}</Text>
    <Ionicons name="chevron-forward" size={18} color={colors.muted} />
  </Pressable>
);

// Shortcuts to the order tabs (UC44–UC49)
const ORDER_SHORTCUTS: { tab: OrderTab; label: string; icon: keyof typeof Ionicons.glyphMap }[] = [
  { tab: 'Processing', label: 'Chờ xử lý', icon: 'time-outline' },
  { tab: 'Shipping', label: 'Đang giao', icon: 'car-outline' },
  { tab: 'Completed', label: 'Đã giao', icon: 'checkmark-done-outline' },
  { tab: 'Cancelled', label: 'Đã huỷ', icon: 'close-circle-outline' },
  { tab: 'Returns', label: 'Trả hàng', icon: 'return-down-back-outline' },
];

// M90: profile header (avatar, name, union unit, tier), order shortcuts and every account entry point
export default function Me() {
  const { status, signOut } = useAuth();
  const signedIn = status === 'signedIn';
  const me = useQuery({ queryKey: ['me'], queryFn: () => api<AuthUser>('/account/me'), enabled: signedIn });
  const tier = useQuery({ queryKey: ['membership'], queryFn: () => api<Membership>('/account/membership'), enabled: signedIn, staleTime: 600_000 });
  const unit = useQuery({ queryKey: ['union-membership'], queryFn: () => api<UnionMembership | null>('/account/union-membership'), enabled: signedIn, staleTime: 600_000 });
  // UC53: "Mua hộ đoàn viên" only for union officers (and when the feature is on)
  const proxyOn = useFeature('proxy-order');
  const chatOn = useFeature('chat');
  const officer = useQuery({ queryKey: ['union-me'], queryFn: union.me, enabled: signedIn && proxyOn, staleTime: 300_000 });

  return (
    <ScrollView>
      <View style={s.head}>
        {me.data?.avatarUrl
          ? <Image source={{ uri: me.data.avatarUrl }} style={s.avatar} accessibilityLabel="Ảnh đại diện" />
          : <Ionicons name="person-circle" size={60} color="#fff" />}
        {signedIn ? (
          <Pressable style={{ flex: 1 }} onPress={() => router.push('/tai-khoan/thong-tin')} accessibilityRole="button" testID="me-profile">
            <Text style={s.name}>{me.data?.fullName ?? '…'}</Text>
            {!!unit.data?.unionPath && <Text style={s.sub} numberOfLines={2}>{unit.data.unionPath}</Text>}
            {!!tier.data && <Text style={s.tier}>Hạng {tier.data.tierLabel}</Text>}
          </Pressable>
        ) : (
          <View style={{ flex: 1, gap: space.sm }}>
            <Button title="Đăng nhập" variant="outline" onPress={() => router.push('/dang-nhap')} testID="me-login" />
            <Button title="Đăng ký" variant="outline" onPress={() => router.push('/tai-khoan/dang-ky')} testID="me-register" />
          </View>
        )}
      </View>

      {signedIn && (
        <>
          <View style={s.section}>
            <Pressable style={s.sectionHead} onPress={() => router.push('/don-hang')} accessibilityRole="button" testID="me-orders">
              <Text style={ui.title}>Đơn mua</Text>
              <Text style={{ color: colors.muted }}>Xem tất cả ›</Text>
            </Pressable>
            <View style={s.shortcuts}>
              {ORDER_SHORTCUTS.map((o) => (
                <Pressable key={o.tab} style={s.shortcut} accessibilityRole="button"
                  onPress={() => router.push({ pathname: '/don-hang', params: { tab: o.tab } })}>
                  <Ionicons name={o.icon} size={24} color={colors.primary} />
                  <Text style={s.shortcutText}>{o.label}</Text>
                </Pressable>
              ))}
            </View>
          </View>

          <View style={{ marginTop: space.sm }}>
            <Item icon="gift-outline" label="Phiếu quà tặng & kho voucher" to="/kho-voucher" />
            <Item icon="pricetags-outline" label="Trung tâm voucher" to="/trung-tam-voucher" />
            <Item icon="heart-outline" label="Sản phẩm yêu thích" to="/yeu-thich" />
            <Item icon="location-outline" label="Sổ địa chỉ" to="/so-dia-chi" />
            {chatOn && <Item icon="chatbubbles-outline" label="Tin nhắn với shop" to="/chat" />}
            {officer.data?.isOfficer && <Item icon="people-outline" label="Mua hộ, nhận hộ đoàn viên" to="/mua-ho" testID="me-proxy" />}
          </View>
        </>
      )}

      <View style={{ marginTop: space.sm }}>
        <Item icon="newspaper-outline" label="Tin tức" to="/tin-tuc" />
        <Item icon="help-circle-outline" label="Trung tâm trợ giúp" to="/tro-giup" />
        <Item icon="call-outline" label="Liên hệ" to="/lien-he" />
        <Item icon="information-circle-outline" label="Giới thiệu chương trình" to="/gioi-thieu" />
        {signedIn && <Item icon="settings-outline" label="Cài đặt" to="/tai-khoan/cai-dat" testID="me-settings" />}
      </View>

      {signedIn && (
        <View style={{ padding: space.lg }}>
          <Button title="Đăng xuất" variant="outline" onPress={() => void signOut()} testID="me-logout" />
        </View>
      )}
      <Text style={[ui.muted, { margin: space.lg }]}>Chợ Tết Công đoàn 2027 · Tổng Liên đoàn Lao động Việt Nam</Text>
    </ScrollView>
  );
}

const s = StyleSheet.create({
  head: { backgroundColor: colors.primary, padding: space.lg, flexDirection: 'row', alignItems: 'center', gap: space.md },
  avatar: { width: 60, height: 60, borderRadius: 30, backgroundColor: '#fff' },
  name: { color: '#fff', fontSize: 18, fontWeight: '700' },
  sub: { color: '#fff', opacity: 0.9, marginTop: 2 },
  tier: { color: colors.primary, backgroundColor: '#fff', alignSelf: 'flex-start', paddingHorizontal: space.sm, borderRadius: 10, marginTop: space.xs, fontSize: 13, overflow: 'hidden' },
  section: { backgroundColor: colors.surface, marginTop: space.sm },
  sectionHead: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', padding: space.md, minHeight: 48 },
  shortcuts: { flexDirection: 'row', justifyContent: 'space-around', paddingBottom: space.md },
  shortcut: { alignItems: 'center', minWidth: 60, minHeight: 56, justifyContent: 'center' },
  shortcutText: { fontSize: 12, marginTop: 4, color: colors.text, textAlign: 'center' },
  item: { flexDirection: 'row', alignItems: 'center', gap: space.md, padding: space.md, minHeight: 52, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  itemText: { flex: 1, fontSize: 16, color: colors.text },
});
