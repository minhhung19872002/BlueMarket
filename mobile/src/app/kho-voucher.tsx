import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { Countdown } from '@/features/orders/Countdown';
import { giftApi, vouchersApi, voucherValue, type FullWalletVoucher, type GiftVoucherFull } from '@/features/orders/api';
import { openVoucherTarget } from '@/features/orders/voucherLinks';

type Tab = 'gift' | 'platform' | 'shop' | 'past';
const TABS: { key: Tab; label: string }[] = [
  { key: 'gift', label: 'Phiếu quà tặng Công đoàn' },
  { key: 'platform', label: 'Voucher sàn' },
  { key: 'shop', label: 'Voucher shop' },
  { key: 'past', label: 'Đã dùng / Hết hạn' },
];

// M61 – Kho voucher (UC43): e-gift vouchers Công đoàn (số dư, hạn dùng), saved platform / shop codes, used and expired ones
export default function VoucherWallet() {
  const [tab, setTab] = useState<Tab>('gift');
  const gifts = useQuery({ queryKey: ['gift-vouchers-full'], queryFn: giftApi.mine });
  const valid = useQuery({ queryKey: ['my-vouchers', 'Valid'], queryFn: () => vouchersApi.mine('Valid'), enabled: tab === 'platform' || tab === 'shop' });
  const used = useQuery({ queryKey: ['my-vouchers', 'Used'], queryFn: () => vouchersApi.mine('Used'), enabled: tab === 'past' });
  const expired = useQuery({ queryKey: ['my-vouchers', 'Expired'], queryFn: () => vouchersApi.mine('Expired'), enabled: tab === 'past' });

  const body = () => {
    if (tab === 'gift') {
      if (gifts.isPending) return <Loading />;
      if (gifts.isError) return <ErrorView error={gifts.error} onRetry={() => void gifts.refetch()} />;
      const usable = gifts.data.items.filter((g) => g.usable);
      return (
        <>
          <View style={[ui.card, { backgroundColor: colors.primary }]}>
            <Text style={{ color: '#fff' }}>Số dư phiếu quà tặng dùng được</Text>
            <Text style={{ color: '#fff', fontSize: 24, fontWeight: '700' }} testID="gift-balance">{formatPrice(gifts.data.usableBalance)}</Text>
            <Text style={{ color: '#fff' }}>{gifts.data.usableCount} phiếu quà tặng</Text>
          </View>
          {usable.length === 0 && <Empty text="Bạn chưa có phiếu quà tặng Công đoàn còn dùng được." />}
          {usable.map((g) => <GiftRow key={g.id} g={g} />)}
        </>
      );
    }
    if (tab === 'past') {
      if (used.isPending || expired.isPending || gifts.isPending) return <Loading />;
      const err = used.error ?? expired.error ?? gifts.error;
      if (err) return <ErrorView error={err} onRetry={() => { void used.refetch(); void expired.refetch(); void gifts.refetch(); }} />;
      const pastGifts = (gifts.data?.items ?? []).filter((g) => !g.usable);
      const codes = [...(used.data ?? []), ...(expired.data ?? [])];
      if (pastGifts.length === 0 && codes.length === 0) return <Empty text="Chưa có voucher đã dùng hoặc hết hạn." />;
      return (
        <>
          {pastGifts.map((g) => <GiftRow key={g.id} g={g} />)}
          {codes.map((w) => <CodeRow key={`${w.voucher.id}-${w.usedByMe}`} w={w} past />)}
        </>
      );
    }
    if (valid.isPending) return <Loading />;
    if (valid.isError) return <ErrorView error={valid.error} onRetry={() => void valid.refetch()} />;
    const rows = valid.data.filter((w) => (tab === 'platform' ? w.voucher.owner === 'Platform' : w.voucher.owner === 'Shop'));
    if (rows.length === 0) {
      return (
        <Empty text="Chưa lưu voucher nào.">
          <Button title="Lấy thêm ở Trung tâm voucher" variant="outline" onPress={() => router.push('/trung-tam-voucher')} style={{ marginTop: space.md }} />
        </Empty>
      );
    }
    return rows.map((w) => <CodeRow key={w.voucher.id} w={w} />);
  };

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: 'Kho voucher' }} />
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={s.tabs}>
        {TABS.map((t) => (
          <Pressable key={t.key} onPress={() => setTab(t.key)} style={[s.tab, tab === t.key && s.tabOn]}
            accessibilityRole="tab" accessibilityState={{ selected: tab === t.key }} testID={`wallet-tab-${t.key}`}>
            <Text style={{ color: tab === t.key ? colors.primary : colors.text }}>{t.label}</Text>
          </Pressable>
        ))}
      </ScrollView>
      <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
        <Pressable style={s.hub} onPress={() => router.push('/trung-tam-voucher')} accessibilityRole="link" testID="wallet-hub">
          <Text style={{ color: colors.primary, fontWeight: '600' }}>Trung tâm voucher — lấy thêm mã giảm giá ›</Text>
        </Pressable>
        {body()}
      </ScrollView>
    </View>
  );
}

function GiftRow({ g }: { g: GiftVoucherFull }) {
  return (
    <Pressable style={[ui.card, s.ticket, !g.usable && s.dim]} onPress={() => router.push(`/phieu-qua-tang/${g.id}`)}
      accessibilityRole="button" accessibilityLabel={`Phiếu quà tặng ${g.batchName}, còn ${formatPrice(g.balance)}`} testID={`gift-${g.id}`}>
      <Text style={ui.title}>{g.batchName}</Text>
      <Text>Mệnh giá {formatPrice(g.faceValue)} · {g.shopCount > 0 ? `${g.shopCount} shop áp dụng` : 'Mọi shop tham gia'}</Text>
      <Text style={ui.price}>Còn {formatPrice(g.balance)}</Text>
      {g.status === 'Used' ? <Text style={s.cond}>Đã dùng hết</Text> : g.status === 'Revoked' ? <Text style={s.cond}>Đã bị thu hồi</Text> : <Countdown endAt={g.expiresAt} style={{ fontSize: 13 }} />}
      {g.usable && (
        <View style={s.actions}>
          <Button title="Xem chi tiết" variant="outline" onPress={() => router.push(`/phieu-qua-tang/${g.id}`)} style={s.btn} />
          <Button title="Dùng ngay" onPress={() => router.push('/')} style={s.btn} />
        </View>
      )}
    </Pressable>
  );
}

function CodeRow({ w, past }: { w: FullWalletVoucher; past?: boolean }) {
  const v = w.voucher;
  return (
    <View style={[ui.card, s.ticket, past && s.dim]}>
      <Text style={s.owner}>{v.owner === 'Platform' ? 'Voucher toàn sàn' : v.shopName ?? 'Voucher shop'}</Text>
      <Text style={ui.title}>{voucherValue(v, formatPrice)}</Text>
      <Text>{v.name}</Text>
      <Text style={s.cond}>Đơn tối thiểu {formatPrice(v.minOrder)}</Text>
      {past ? <Text style={s.cond}>{w.usedByMe > 0 ? 'Đã dùng' : 'Đã hết hạn'}</Text> : <Countdown endAt={v.endAt} style={{ fontSize: 13 }} />}
      {!past && !!w.problem && <Text style={{ color: colors.warning, fontSize: 13 }}>{w.problem}</Text>}
      {!past && <Button title="Dùng ngay" onPress={() => openVoucherTarget(v)} style={{ ...s.btn, marginTop: space.sm }} testID={`wallet-use-${v.code}`} />}
    </View>
  );
}

const s = StyleSheet.create({
  tabs: { flexGrow: 0, backgroundColor: colors.surface },
  tab: { paddingHorizontal: space.md, minHeight: 48, justifyContent: 'center' },
  tabOn: { borderBottomWidth: 2, borderBottomColor: colors.primary },
  hub: { padding: space.md, minHeight: 48, justifyContent: 'center' },
  ticket: { borderLeftWidth: 4, borderLeftColor: colors.primary, marginHorizontal: space.sm, borderRadius: 4, gap: 2 },
  dim: { opacity: 0.55 },
  owner: { color: colors.primary, fontSize: 13, fontWeight: '600' },
  cond: { color: colors.muted, fontSize: 13 },
  actions: { flexDirection: 'row', gap: space.sm, marginTop: space.sm },
  btn: { flex: 1, minHeight: 48 },
});
