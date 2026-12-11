import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { Countdown } from '@/features/orders/Countdown';
import { giftApi, vouchersApi, voucherValue, type FullWalletVoucher, type GiftVoucherFull } from '@/features/orders/api';
import { openVoucherTarget } from '@/features/orders/voucherLinks';
import { useTranslation } from '@/i18n';

type Tab = 'gift' | 'platform' | 'shop' | 'past';
// Labels are translation keys, resolved at render time so a language switch applies
const TABS: { key: Tab; label: string }[] = [
  { key: 'gift', label: 'orders.wallet.tabs.gift' },
  { key: 'platform', label: 'orders.voucher.platform' },
  { key: 'shop', label: 'orders.voucher.shop' },
  { key: 'past', label: 'orders.wallet.tabs.past' },
];

// M61 – Kho voucher (UC43): e-gift vouchers Công đoàn (số dư, hạn dùng), saved platform / shop codes, used and expired ones
export default function VoucherWallet() {
  const { t } = useTranslation();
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
            <Text style={{ color: '#fff' }}>{t('orders.wallet.usableBalance')}</Text>
            <Text style={{ color: '#fff', fontSize: 24, fontWeight: '700' }} testID="gift-balance">{formatPrice(gifts.data.usableBalance)}</Text>
            <Text style={{ color: '#fff' }}>{t('orders.wallet.giftCount', { count: gifts.data.usableCount })}</Text>
          </View>
          {usable.length === 0 && <Empty text={t('orders.wallet.noGift')} />}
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
      if (pastGifts.length === 0 && codes.length === 0) return <Empty text={t('orders.wallet.noPast')} />;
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
        <Empty text={t('orders.wallet.noSaved')}>
          <Button title={t('orders.wallet.getMore')} variant="outline" onPress={() => router.push('/trung-tam-voucher')} style={{ marginTop: space.md }} />
        </Empty>
      );
    }
    return rows.map((w) => <CodeRow key={w.voucher.id} w={w} />);
  };

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('orders.wallet.title') }} />
      <ScrollView horizontal showsHorizontalScrollIndicator={false} style={s.tabs}>
        {TABS.map((x) => (
          <Pressable key={x.key} onPress={() => setTab(x.key)} style={[s.tab, tab === x.key && s.tabOn]}
            accessibilityRole="tab" accessibilityState={{ selected: tab === x.key }} testID={`wallet-tab-${x.key}`}>
            <Text style={{ color: tab === x.key ? colors.primary : colors.text }}>{t(x.label)}</Text>
          </Pressable>
        ))}
      </ScrollView>
      <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
        <Pressable style={s.hub} onPress={() => router.push('/trung-tam-voucher')} accessibilityRole="link" testID="wallet-hub">
          <Text style={{ color: colors.primary, fontWeight: '600' }}>{t('orders.wallet.hubLink')}</Text>
        </Pressable>
        <TierCard />
        {body()}
      </ScrollView>
    </View>
  );
}

function GiftRow({ g }: { g: GiftVoucherFull }) {
  const { t } = useTranslation();
  return (
    <Pressable style={[ui.card, s.ticket, !g.usable && s.dim]} onPress={() => router.push(`/phieu-qua-tang/${g.id}`)}
      accessibilityRole="button" accessibilityLabel={t('orders.wallet.giftA11y', { name: g.batchName, balance: formatPrice(g.balance) })} testID={`gift-${g.id}`}>
      <Text style={ui.title}>{g.batchName}</Text>
      <Text>{t('orders.wallet.faceValue', { value: formatPrice(g.faceValue) })} · {g.shopCount > 0 ? t('orders.wallet.shopCount', { count: g.shopCount }) : t('orders.wallet.allShops')}</Text>
      <Text style={ui.price}>{t('orders.wallet.left', { amount: formatPrice(g.balance) })}</Text>
      {g.status === 'Used' ? <Text style={s.cond}>{t('orders.wallet.usedUp')}</Text> : g.status === 'Revoked' ? <Text style={s.cond}>{t('orders.wallet.revoked')}</Text> : <Countdown endAt={g.expiresAt} style={{ fontSize: 13 }} />}
      {g.usable && (
        <View style={s.actions}>
          <Button title={t('orders.wallet.details')} variant="outline" onPress={() => router.push(`/phieu-qua-tang/${g.id}`)} style={s.btn} />
          <Button title={t('orders.voucher.useNow')} onPress={() => router.push('/')} style={s.btn} />
        </View>
      )}
    </Pressable>
  );
}

/** UC62 quyền lợi (Phase 17 item 30): the buyer's CRM tier, its benefits and the vouchers kept for it */
function TierCard() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const tier = useQuery({ queryKey: ['customer-tier'], queryFn: vouchersApi.customerTier });
  const claim = useMutation({
    mutationFn: (id: string) => vouchersApi.claim(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['customer-tier'] });
      void queryClient.invalidateQueries({ queryKey: ['my-vouchers'] });
    },
  });
  const d = tier.data;
  if (!d) return null;
  return (
    <View style={[ui.card, s.tier]} testID="customer-tier">
      <Text style={{ fontWeight: '700', fontSize: 16 }}>{t('orders.wallet.tier', { name: d.name })}</Text>
      {!!d.benefits && <Text style={{ color: colors.muted, marginTop: space.xs }} testID="customer-tier-benefits">{d.benefits}</Text>}
      {d.vouchers.map((w) => (
        <View key={w.voucher.id} style={s.tierRow} testID={`tier-voucher-${w.voucher.code}`}>
          <View style={{ flex: 1 }}>
            <Text style={{ fontWeight: '600' }}>{voucherValue(w.voucher, formatPrice)}</Text>
            <Text style={s.cond}>{w.voucher.code}</Text>
          </View>
          {w.claimed
            ? <Button title={t('orders.voucher.useNow')} variant="outline" onPress={() => openVoucherTarget(w.voucher)} style={s.btn} />
            : <Button title={t('orders.voucher.claim')} onPress={() => claim.mutate(w.voucher.id)} loading={claim.isPending && claim.variables === w.voucher.id}
                style={s.btn} testID={`tier-voucher-claim-${w.voucher.code}`} />}
        </View>
      ))}
    </View>
  );
}

function CodeRow({ w, past }: { w: FullWalletVoucher; past?: boolean }) {
  const { t } = useTranslation();
  const v = w.voucher;
  return (
    <View style={[ui.card, s.ticket, past && s.dim]}>
      <Text style={s.owner}>{v.owner === 'Platform' ? t('orders.voucher.platformWide') : v.shopName ?? t('orders.voucher.shop')}</Text>
      <Text style={ui.title}>{voucherValue(v, formatPrice)}</Text>
      <Text>{v.name}</Text>
      <Text style={s.cond}>{t('orders.voucher.minOrder', { amount: formatPrice(v.minOrder) })}</Text>
      {past ? <Text style={s.cond}>{w.usedByMe > 0 ? t('orders.wallet.used') : t('orders.wallet.expired')}</Text> : <Countdown endAt={v.endAt} style={{ fontSize: 13 }} />}
      {!!w.tierNames?.length && <Text style={{ color: '#b8860b', fontSize: 13, fontWeight: '600' }}>{t('orders.voucher.forTiers', { tiers: w.tierNames.join(', ') })}</Text>}
      {!past && !!w.problem && <Text style={{ color: colors.warning, fontSize: 13 }}>{w.problem}</Text>}
      {!past && <Button title={t('orders.voucher.useNow')} onPress={() => openVoucherTarget(v)} style={{ ...s.btn, marginTop: space.sm }} testID={`wallet-use-${v.code}`} />}
    </View>
  );
}

const s = StyleSheet.create({
  tier: { borderColor: '#f0d58c', borderWidth: 1, backgroundColor: '#fffbea' },
  tierRow: { flexDirection: 'row', alignItems: 'center', gap: space.sm, marginTop: space.sm },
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
