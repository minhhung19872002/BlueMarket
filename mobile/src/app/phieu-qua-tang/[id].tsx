import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { formatDate, formatDateTime, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { Countdown } from '@/features/orders/Countdown';
import { giftApi } from '@/features/orders/api';

/** Only the last 4 characters stay visible until the owner holds the code */
const mask = (code: string) => (code.length <= 4 ? code : `${'•'.repeat(Math.min(code.length - 4, 8))}${code.slice(-4)}`);

// M62 – Chi tiết phiếu quà tặng Công đoàn (UC43, spec 7.1): value, balance, expiry, scope, usage history, masked code
export default function GiftVoucherDetail() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const [reveal, setReveal] = useState(false);
  // No single-voucher endpoint: the wallet list carries every field of the voucher
  const list = useQuery({ queryKey: ['gift-vouchers-full'], queryFn: giftApi.mine });
  const history = useQuery({ queryKey: ['gift-history', id], queryFn: () => giftApi.history(id) });

  if (list.isPending) return <Loading />;
  if (list.isError) return <ErrorView error={list.error} onRetry={() => void list.refetch()} />;
  const g = list.data.items.find((v) => v.id === id);
  if (!g) return <Empty text="Không tìm thấy phiếu quà tặng." />;
  const statusText = g.status === 'Used' ? 'Đã dùng hết' : g.status === 'Revoked' ? 'Đã bị thu hồi' : g.usable ? 'Đang dùng được' : 'Chưa đến ngày dùng / đã hết hạn';

  return (
    <ScrollView contentContainerStyle={{ paddingBottom: space.xl }}>
      <Stack.Screen options={{ title: 'Phiếu quà tặng' }} />
      <View style={[ui.card, s.hero]}>
        <Text style={s.heroText}>{g.batchName}</Text>
        <Text style={s.heroSmall}>Số dư còn lại</Text>
        <Text style={s.balance} testID="gift-detail-balance">{formatPrice(g.balance)}</Text>
        <Text style={s.heroSmall}>Mệnh giá {formatPrice(g.faceValue)} · {statusText}</Text>
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>Mã phiếu</Text>
        <Pressable onPressIn={() => setReveal(true)} onPressOut={() => setReveal(false)} style={s.code}
          accessibilityRole="button" accessibilityLabel="Giữ để xem đầy đủ mã phiếu" testID="gift-code">
          <Text style={s.codeText} selectable={false}>{reveal ? g.code : mask(g.code)}</Text>
          <Text style={ui.muted}>{reveal ? 'Thả tay để ẩn mã' : 'Giữ ngón tay vào đây để xem đầy đủ mã'}</Text>
        </Pressable>
        <Text style={[ui.muted, { textAlign: 'left', marginTop: space.sm }]}>Không đọc mã phiếu hoặc mã OTP cho người lạ.</Text>
      </View>

      <View style={ui.card}>
        <Row label="Hiệu lực từ" value={formatDate(g.validFrom)} />
        <Row label="Hạn dùng" value={formatDate(g.expiresAt)} />
        {g.usable && <Countdown endAt={g.expiresAt} style={{ marginTop: space.sm }} />}
        <Row label="Cách dùng" value={g.multiUse ? 'Dùng nhiều lần đến hết số dư' : 'Dùng một lần'} />
        <Text style={[ui.label, { marginTop: space.md }]}>Phạm vi áp dụng</Text>
        <Text>{g.shopCount === 0 ? 'Mọi cửa hàng tham gia Chợ Tết Công đoàn' : g.shopNames.length > 0 ? g.shopNames.join(', ') : `${g.shopCount} cửa hàng`}</Text>
        {!!g.description && <Text style={{ marginTop: space.sm }}>{g.description}</Text>}
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>Hướng dẫn sử dụng</Text>
        <Text style={s.step}>1. Chọn sản phẩm của các cửa hàng áp dụng, thêm vào giỏ hàng.</Text>
        <Text style={s.step}>2. Ở bước thanh toán, chọn "Phiếu quà tặng Công đoàn".</Text>
        <Text style={s.step}>3. Nhập mã OTP gửi về số điện thoại của bạn để xác nhận trừ tiền.</Text>
        <Text style={s.step}>4. Nếu huỷ đơn hoặc trả hàng, số tiền đã trừ được hoàn lại vào phiếu.</Text>
        {g.usable && <Button title="Dùng ngay" onPress={() => router.push('/')} style={{ marginTop: space.md }} testID="gift-use-now" />}
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>Lịch sử sử dụng</Text>
        {history.isPending ? <Loading /> : history.isError ? <ErrorView error={history.error} onRetry={() => void history.refetch()} /> :
          history.data.length === 0 ? <Text style={[ui.muted, { textAlign: 'left', marginTop: space.sm }]}>Chưa dùng lần nào.</Text> :
          history.data.map((t) => (
            <Pressable key={t.id} style={s.tx} disabled={!t.orderCode} onPress={() => t.orderCode && router.push(`/don-hang/${t.orderCode}`)}
              accessibilityRole={t.orderCode ? 'link' : undefined}>
              <View style={{ flex: 1 }}>
                <Text style={{ fontWeight: '600' }}>{t.kind === 'Spend' ? 'Thanh toán đơn' : 'Hoàn lại'}{t.orderCode ? ` ${t.orderCode}` : ''}</Text>
                <Text style={s.small}>{[t.shopName, formatDateTime(t.createdAt)].filter(Boolean).join(' · ')}</Text>
                {t.placedByOfficer && <Text style={s.small}>Cán bộ công đoàn đặt hộ</Text>}
                {!!t.note && <Text style={s.small}>{t.note}</Text>}
              </View>
              <Text style={{ fontWeight: '700', color: t.kind === 'Spend' ? colors.primary : colors.success }}>
                {t.kind === 'Spend' ? '-' : '+'}{formatPrice(t.amount)}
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
