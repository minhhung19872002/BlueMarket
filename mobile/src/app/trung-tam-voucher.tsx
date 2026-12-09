import { useState } from 'react';
import { Alert, FlatList, Pressable, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { Countdown } from '@/features/orders/Countdown';
import { vouchersApi, voucherValue, type FullWalletVoucher } from '@/features/orders/api';
import { openVoucherTarget } from '@/features/orders/voucherLinks';

type Filter = 'all' | 'platform' | 'shop';
const FILTERS: { key: Filter; label: string }[] = [
  { key: 'all', label: 'Tất cả' },
  { key: 'platform', label: 'Voucher sàn' },
  { key: 'shop', label: 'Voucher shop' },
];

// M63 – Trung tâm voucher (UC35): running public vouchers of the platform and of shops, search, filter, "Lấy mã", countdown
export default function VoucherHub() {
  const { status } = useAuth();
  const queryClient = useQueryClient();
  const [keyword, setKeyword] = useState('');
  const [q, setQ] = useState('');
  const [filter, setFilter] = useState<Filter>('all');
  const list = useQuery({ queryKey: ['voucher-hub', q], queryFn: () => vouchersApi.hub(q) });
  const claim = useMutation({
    mutationFn: (id: string) => vouchersApi.claim(id),
    onSuccess: (_, id) => {
      queryClient.setQueryData<FullWalletVoucher[]>(['voucher-hub', q], (old) => old?.map((w) => (w.voucher.id === id ? { ...w, claimed: true } : w)));
      void queryClient.invalidateQueries({ queryKey: ['my-vouchers'] });
    },
    onError: (e) => Alert.alert('Lấy mã', errorMessage(e)),
  });

  const items = (list.data ?? []).filter((w) => filter === 'all' || (filter === 'platform' ? w.voucher.owner === 'Platform' : w.voucher.owner === 'Shop'));

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: 'Trung tâm voucher' }} />
      <View style={[ui.card, { marginBottom: 0 }]}>
        <View style={s.search}>
          <TextInput style={[ui.input, { flex: 1 }]} value={keyword} onChangeText={setKeyword} placeholder="Tìm voucher, mã hoặc tên shop"
            returnKeyType="search" onSubmitEditing={() => setQ(keyword.trim())} accessibilityLabel="Tìm voucher" testID="voucher-hub-search" />
          <Button title="Tìm" onPress={() => setQ(keyword.trim())} style={{ minHeight: 48 }} />
        </View>
        <View style={s.filters}>
          {FILTERS.map((f) => (
            <Pressable key={f.key} onPress={() => setFilter(f.key)} style={[s.chip, filter === f.key && s.chipOn]}
              accessibilityRole="radio" accessibilityState={{ selected: filter === f.key }} testID={`voucher-hub-filter-${f.key}`}>
              <Text style={{ color: filter === f.key ? colors.primary : colors.text }}>{f.label}</Text>
            </Pressable>
          ))}
        </View>
      </View>
      {list.isPending ? <Loading /> : list.isError ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <FlatList
          data={items}
          keyExtractor={(w) => w.voucher.id}
          refreshing={list.isRefetching}
          onRefresh={() => void list.refetch()}
          ListEmptyComponent={<Empty text={q ? 'Không tìm thấy voucher phù hợp.' : 'Hiện chưa có voucher nào.'} />}
          renderItem={({ item }) => (
            <VoucherRow w={item} signedIn={status === 'signedIn'} claiming={claim.isPending && claim.variables === item.voucher.id}
              onClaim={() => (status === 'signedIn' ? claim.mutate(item.voucher.id) : router.push('/dang-nhap'))} />
          )}
        />
      )}
    </View>
  );
}

function VoucherRow({ w, signedIn, claiming, onClaim }: { w: FullWalletVoucher; signedIn: boolean; claiming: boolean; onClaim: () => void }) {
  const v = w.voucher;
  const left = v.totalQuota ? Math.max(0, v.totalQuota - v.usedCount) : null;
  return (
    <View style={[ui.card, s.ticket]} testID={`voucher-${v.code}`}>
      <Text style={s.owner}>{v.owner === 'Platform' ? 'Voucher toàn sàn' : v.shopName ?? 'Voucher shop'}</Text>
      <Text style={ui.title}>{voucherValue(v, formatPrice)}</Text>
      <Text>{v.name}</Text>
      <Text style={s.cond}>Đơn tối thiểu {formatPrice(v.minOrder)}{left !== null ? ` · còn ${left} lượt` : ''}</Text>
      <Countdown endAt={v.endAt} style={{ fontSize: 13 }} />
      {!!w.problem && signedIn && <Text style={{ color: colors.warning, fontSize: 13 }}>{w.problem}</Text>}
      <View style={s.actions}>
        {w.claimed
          ? <Text style={s.saved} testID={`voucher-saved-${v.code}`}>Đã lưu</Text>
          : <Button title="Lấy mã" onPress={onClaim} loading={claiming} style={s.btn} testID={`voucher-claim-${v.code}`} />}
        <Button title="Mua ngay" variant="outline" onPress={() => openVoucherTarget(v)} style={s.btn} testID={`voucher-buy-${v.code}`} />
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  search: { flexDirection: 'row', gap: space.sm, alignItems: 'center' },
  filters: { flexDirection: 'row', gap: space.sm, marginTop: space.md },
  chip: { minHeight: 40, paddingHorizontal: space.md, justifyContent: 'center', borderRadius: 20, borderWidth: 1, borderColor: colors.border },
  chipOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  ticket: { borderLeftWidth: 4, borderLeftColor: colors.primary, marginHorizontal: space.sm, marginTop: space.sm, borderRadius: 4, gap: 2 },
  owner: { color: colors.primary, fontSize: 13, fontWeight: '600' },
  cond: { color: colors.muted, fontSize: 13 },
  actions: { flexDirection: 'row', gap: space.sm, marginTop: space.sm, alignItems: 'center' },
  btn: { flex: 1, minHeight: 48 },
  saved: { flex: 1, textAlign: 'center', color: colors.success, fontWeight: '700' },
});
