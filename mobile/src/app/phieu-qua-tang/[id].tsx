import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { formatDate, formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, styles as ui } from '@/components/ui';
import { Countdown } from '@/features/orders/Countdown';
import { giftApi } from '@/features/orders/api';
import { useSecureScreen } from '@/lib/secureScreen';
import { useTranslation } from '@/i18n';

/** Only the last 4 characters stay visible until the owner holds the code */
const mask = (code: string) => (code.length <= 4 ? code : `${'•'.repeat(Math.min(code.length - 4, 8))}${code.slice(-4)}`);

// M62 – Chi tiết phiếu quà tặng Công đoàn (UC43, spec 7.1): value, balance, expiry, scope, usage history, masked code
export default function GiftVoucherDetail() {
  const { t } = useTranslation();
  const { id } = useLocalSearchParams<{ id: string }>();
  const [reveal, setReveal] = useState(false);
  // The voucher code is shown here: no screenshots / app switcher preview
  useSecureScreen();
  const detail = useQuery({ queryKey: ['gift-voucher', id], queryFn: () => giftApi.one(id) });

  if (detail.isPending) return <Loading />;
  if (detail.isError) return <ErrorView error={detail.error} onRetry={() => void detail.refetch()} />;
  const g = detail.data.voucher;
  const history = detail.data.transactions;
  const statusText = g.status === 'Used' ? t('orders.wallet.usedUp') : g.status === 'Revoked' ? t('orders.wallet.revoked') : g.usable ? t('orders.gift.usable') : t('orders.gift.notUsable');

  return (
    <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
      <Stack.Screen options={{ title: t('orders.gift.title') }} />
      <View style={[ui.card, s.hero]}>
        <Text style={s.heroText}>{g.batchName}</Text>
        <Text style={s.heroSmall}>{t('orders.gift.balance')}</Text>
        <Text style={s.balance} testID="gift-detail-balance">{formatPrice(g.balance)}</Text>
        <Text style={s.heroSmall}>{t('orders.wallet.faceValue', { value: formatPrice(g.faceValue) })} · {statusText}</Text>
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>{t('orders.gift.code')}</Text>
        <Pressable onPressIn={() => setReveal(true)} onPressOut={() => setReveal(false)} style={s.code}
          accessibilityRole="button" accessibilityLabel={t('orders.gift.holdA11y')} testID="gift-code">
          <Text style={s.codeText} selectable={false}>{reveal ? g.code : mask(g.code)}</Text>
          <Text style={ui.muted}>{reveal ? t('orders.gift.releaseToHide') : t('orders.gift.holdToReveal')}</Text>
        </Pressable>
        <Text style={[ui.muted, { textAlign: 'left', marginTop: space.sm }]}>{t('orders.gift.warning')}</Text>
      </View>

      <View style={ui.card}>
        <Row label={t('orders.gift.validFrom')} value={formatDate(g.validFrom)} />
        <Row label={t('orders.gift.expires')} value={formatDate(g.expiresAt)} />
        {g.usable && <Countdown endAt={g.expiresAt} style={{ marginTop: space.sm }} />}
        <Row label={t('orders.gift.usage')} value={g.multiUse ? t('orders.gift.multiUse') : t('orders.gift.singleUse')} />
        <Text style={[ui.label, { marginTop: space.md }]}>{t('orders.gift.scope')}</Text>
        <Text>{g.shopCount === 0 ? t('orders.gift.allShops') : g.shopNames.length > 0 ? g.shopNames.join(', ') : t('orders.gift.shopCount', { count: g.shopCount })}</Text>
        {!!g.description && <Text style={{ marginTop: space.sm }}>{g.description}</Text>}
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>{t('orders.gift.howTo')}</Text>
        <Text style={s.step}>{t('orders.gift.step1')}</Text>
        <Text style={s.step}>{t('orders.gift.step2')}</Text>
        <Text style={s.step}>{t('orders.gift.step3')}</Text>
        <Text style={s.step}>{t('orders.gift.step4')}</Text>
        {g.usable && <Button title={t('orders.voucher.useNow')} onPress={() => router.push('/')} style={{ marginTop: space.md }} testID="gift-use-now" />}
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>{t('orders.gift.history')}</Text>
        {history.length === 0 ? <Text style={[ui.muted, { textAlign: 'left', marginTop: space.sm }]}>{t('orders.gift.neverUsed')}</Text> :
          history.map((tx) => (
            <Pressable key={tx.id} style={s.tx} disabled={!tx.orderCode} onPress={() => tx.orderCode && router.push(`/don-hang/${tx.orderCode}`)}
              accessibilityRole={tx.orderCode ? 'link' : undefined}>
              <View style={{ flex: 1 }}>
                <Text style={{ fontWeight: '600' }}>{tx.kind === 'Spend' ? t('orders.gift.spend') : t('orders.gift.refund')}{tx.orderCode ? ` ${tx.orderCode}` : ''}</Text>
                <Text style={s.small}>{[tx.shopName, formatDateTime(tx.createdAt)].filter(Boolean).join(' · ')}</Text>
                {tx.placedByOfficer && <Text style={s.small}>{t('orders.gift.placedByOfficer')}</Text>}
                {!!tx.note && <Text style={s.small}>{tx.note}</Text>}
              </View>
              <Text style={{ fontWeight: '700', color: tx.kind === 'Spend' ? colors.primary : colors.success }}>
                {tx.kind === 'Spend' ? '-' : '+'}{formatPrice(tx.amount)}
              </Text>
            </Pressable>
          ))}
      </View>
    </ScrollView>
  );
}

const Row = ({ label, value }: { label: string; value: string }) => (
  <View style={s.row}><Text style={{ color: colors.muted }}>{label}</Text><Text style={{ flexShrink: 1, textAlign: 'right' }}>{value}</Text></View>
);

const s = StyleSheet.create({
  hero: { backgroundColor: colors.primary, gap: 2 },
  heroText: { color: '#fff', fontWeight: '700', fontSize: 16 },
  heroSmall: { color: '#fff' },
  balance: { color: '#fff', fontSize: 28, fontWeight: '700' },
  code: { marginTop: space.sm, padding: space.md, minHeight: 64, borderWidth: 1, borderStyle: 'dashed', borderColor: colors.primary, borderRadius: 4, alignItems: 'center' },
  codeText: { fontSize: 20, fontWeight: '700', letterSpacing: 2, color: colors.text },
  row: { flexDirection: 'row', justifyContent: 'space-between', gap: space.md, marginTop: space.sm },
  step: { marginTop: space.sm, lineHeight: 22 },
  tx: { flexDirection: 'row', alignItems: 'center', gap: space.md, paddingVertical: space.sm, borderBottomWidth: 1, borderBottomColor: colors.border, minHeight: 48 },
  small: { color: colors.muted, fontSize: 13 },
});
