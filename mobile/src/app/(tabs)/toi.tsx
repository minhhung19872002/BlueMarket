import { useEffect, useState } from 'react';
import { Pressable, ScrollView, StyleSheet, Switch, Text, View } from 'react-native';
import { router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { api } from '@/lib/api';
import { union } from '@/lib/endpoints';
import { biometricAvailable, useAuth } from '@/lib/auth';
import { session } from '@/lib/session';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import type { AuthUser } from '@/lib/types';

const Item = ({ icon, label, onPress }: { icon: keyof typeof Ionicons.glyphMap; label: string; onPress: () => void }) => (
  <Pressable style={s.item} onPress={onPress} accessibilityRole="button">
    <Ionicons name={icon} size={20} color={colors.primary} />
    <Text style={{ flex: 1 }}>{label}</Text>
    <Ionicons name="chevron-forward" size={18} color={colors.muted} />
  </Pressable>
);

// UC41 / UC43 / UC44–49 entry points, biometric sign-in switch (UC39), sign out
export default function Me() {
  const { status, signOut } = useAuth();
  const signedIn = status === 'signedIn';
  const me = useQuery({ queryKey: ['me'], queryFn: () => api<AuthUser>('/account/me'), enabled: signedIn });
  // UC53: "Mua hộ đoàn viên" only for union officers
  const officer = useQuery({ queryKey: ['union-me'], queryFn: union.me, enabled: signedIn, staleTime: 300_000 });
  const [canBio, setCanBio] = useState(false);
  const [bio, setBio] = useState(false);
  useEffect(() => {
    void (async () => { setCanBio(await biometricAvailable()); setBio(await session.biometricEnabled()); })();
  }, [status]);

  return (
    <ScrollView>
      <View style={s.head}>
        <Ionicons name="person-circle" size={56} color="#fff" />
        {signedIn
          ? <Text style={s.name}>{me.data?.fullName ?? '…'}</Text>
          : <Button title="Đăng nhập" variant="outline" onPress={() => router.push('/dang-nhap')} testID="me-login" />}
      </View>
      {signedIn && (
        <View style={{ marginTop: space.sm }}>
          <Item icon="receipt-outline" label="Đơn mua" onPress={() => router.push('/don-hang')} />
          <Item icon="gift-outline" label="Kho voucher & phiếu quà tặng Công đoàn" onPress={() => router.push('/kho-voucher')} />
          {officer.data?.isOfficer && <Item icon="people-outline" label="Mua hộ, nhận hộ đoàn viên" onPress={() => router.push('/mua-ho')} />}
          <Item icon="qr-code-outline" label="Quét mã QR sản phẩm" onPress={() => router.push('/quet-qr')} />
          <Item icon="camera-outline" label="Tìm sản phẩm bằng hình ảnh" onPress={() => router.push('/tim-kiem-anh')} />
          {canBio && (
            <View style={s.item}>
              <Ionicons name="finger-print" size={20} color={colors.primary} />
              <Text style={{ flex: 1 }}>Đăng nhập bằng vân tay / khuôn mặt</Text>
              <Switch value={bio} onValueChange={(v) => { setBio(v); void session.setBiometric(v); }} trackColor={{ true: colors.primary }} />
            </View>
          )}
          <View style={{ padding: space.lg }}>
            <Button title="Đăng xuất" variant="outline" onPress={() => void signOut()} />
          </View>
        </View>
      )}
      <Text style={[ui.muted, { margin: space.lg }]}>Chợ Tết Công đoàn 2027 · Tổng Liên đoàn Lao động Việt Nam</Text>
    </ScrollView>
  );
}

const s = StyleSheet.create({
  head: { backgroundColor: colors.primary, padding: space.lg, flexDirection: 'row', alignItems: 'center', gap: space.md },
  name: { color: '#fff', fontSize: 18, fontWeight: '700' },
  item: { flexDirection: 'row', alignItems: 'center', gap: space.md, padding: space.md, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
});
