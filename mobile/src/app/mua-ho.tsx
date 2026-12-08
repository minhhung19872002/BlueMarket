import { useState } from 'react';
import { FlatList, Pressable, StyleSheet, Text, TextInput, View } from 'react-native';
import { router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { union } from '@/lib/endpoints';
import { formatPrice } from '@/lib/format';
import { proxyMember, useProxyMember } from '@/lib/proxyMember';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';

// UC53 on the app: a union officer finds a member of their organisation, then fills the cart and pays for them
// (address of the member or of the officer, the member's e-gift vouchers with the OTP sent to the member's phone).
export default function UnionBuyScreen() {
  const current = useProxyMember();
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const me = useQuery({ queryKey: ['union-me'], queryFn: union.me });
  const members = useQuery({
    queryKey: ['union-members', search], queryFn: () => union.members(search, 1), enabled: me.data?.isOfficer === true,
  });

  if (me.isPending) return <Loading />;
  if (me.isError) return <ErrorView error={me.error} onRetry={() => void me.refetch()} />;
  if (!me.data.isOfficer) return <Empty text="Chức năng dành cho cán bộ công đoàn cơ sở. Liên hệ quản trị để được chỉ định." />;

  return (
    <View style={{ flex: 1 }}>
      <View style={ui.card}>
        <Text>Đơn vị: <Text style={{ fontWeight: '700' }}>{me.data.unionName}</Text> · {me.data.memberCount} đoàn viên</Text>
        {current && (
          <View style={s.current}>
            <Text>Đang mua hộ cho <Text style={{ fontWeight: '700' }}>{current.fullName}</Text></Text>
            <Button title="Thôi mua hộ" variant="outline" onPress={() => proxyMember.set(null)} style={{ marginTop: space.sm }} testID="proxy-clear" />
          </View>
        )}
        <View style={s.search}>
          <TextInput style={[ui.input, { flex: 1 }]} value={keyword} onChangeText={setKeyword} placeholder="Tên, số điện thoại hoặc mã đoàn viên"
            returnKeyType="search" onSubmitEditing={() => setSearch(keyword.trim())} accessibilityLabel="Tìm đoàn viên" />
          <Button title="Tìm" onPress={() => setSearch(keyword.trim())} />
        </View>
      </View>
      {members.isPending ? <Loading /> : members.isError ? <ErrorView error={members.error} onRetry={() => void members.refetch()} /> : (
        <FlatList
          data={members.data.items}
          keyExtractor={(m) => m.userId}
          ListEmptyComponent={<Empty text="Không tìm thấy đoàn viên." />}
          renderItem={({ item: m }) => (
            <Pressable style={s.row} accessibilityRole="button" testID="union-buy-for"
              onPress={() => {
                proxyMember.set({ userId: m.userId, fullName: m.fullName, maskedPhone: m.maskedPhone, unionName: m.unionName });
                router.push('/gio-hang');
              }}>
              <View style={{ flex: 1 }}>
                <Text style={{ fontWeight: '600' }}>{m.fullName}</Text>
                <Text style={ui.muted}>{[m.maskedPhone, m.memberCode, m.unionName].filter(Boolean).join(' · ')}</Text>
                <Text style={ui.muted}>{m.giftCount > 0 ? `Phiếu quà tặng: ${formatPrice(m.giftBalance)} (${m.giftCount} phiếu)` : 'Không có phiếu quà tặng'}</Text>
              </View>
              <Text style={{ color: colors.primary, fontWeight: '600' }}>Mua hộ</Text>
            </Pressable>
          )}
        />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  current: { marginTop: space.md, padding: space.md, backgroundColor: colors.primarySoft, borderRadius: 4 },
  search: { flexDirection: 'row', gap: space.sm, marginTop: space.md, alignItems: 'center' },
  row: { flexDirection: 'row', alignItems: 'center', gap: space.md, padding: space.md, backgroundColor: colors.surface,
    borderBottomWidth: 1, borderBottomColor: colors.border },
});
