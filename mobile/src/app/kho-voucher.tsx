import { ScrollView, StyleSheet, Text, View } from 'react-native';
import { router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { account } from '@/lib/endpoints';
import { formatDate, formatPrice, timeLeft } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, styles as ui } from '@/components/ui';

// UC43: e-gift vouchers Công đoàn (số dư, hạn dùng, thời gian còn lại) and saved discount codes
export default function VoucherWallet() {
  const gifts = useQuery({ queryKey: ['gift-vouchers'], queryFn: account.giftVouchers });
  const codes = useQuery({ queryKey: ['my-vouchers'], queryFn: account.vouchers });
  if (gifts.isPending) return <Loading />;
  if (gifts.isError) return <ErrorView error={gifts.error} onRetry={() => void gifts.refetch()} />;
  return (
    <ScrollView>
      <View style={[ui.card, { backgroundColor: colors.primary }]}>
        <Text style={{ color: '#fff' }}>Số dư voucher Công đoàn dùng được</Text>
        <Text style={{ color: '#fff', fontSize: 24, fontWeight: '700' }}>{formatPrice(gifts.data.usableBalance)}</Text>
        <Text style={{ color: '#fff' }}>{gifts.data.usableCount} phiếu quà tặng</Text>
      </View>
      {gifts.data.items.map((v) => (
        <View key={v.id} style={[ui.card, s.ticket, !v.usable && { opacity: 0.55 }]}>
          <Text style={ui.title}>{v.batchName}</Text>
          <Text>Mã {v.code} · Mệnh giá {formatPrice(v.faceValue)}</Text>
          <Text style={ui.price}>Còn {formatPrice(v.balance)}</Text>
          <Text style={[ui.muted, { textAlign: 'left' }]}>HSD {formatDate(v.expiresAt)}{v.usable && timeLeft(v.expiresAt) ? ` · ${timeLeft(v.expiresAt)}` : ''}</Text>
        </View>
      ))}
      <Text style={[ui.title, { margin: space.md }]}>Mã giảm giá đã lưu</Text>
      {(codes.data ?? []).map((w) => (
        <View key={w.voucher.id} style={[ui.card, s.ticket]}>
          <Text style={ui.title}>{w.voucher.name}</Text>
          <Text>{w.voucher.shopName ?? 'Voucher toàn sàn'} · Đơn tối thiểu {formatPrice(w.voucher.minOrder)}</Text>
          <Text style={[ui.muted, { textAlign: 'left' }]}>{timeLeft(w.voucher.endAt) ?? 'Đã hết hạn'}</Text>
        </View>
      ))}
      <View style={{ padding: space.md }}><Button title="Mua ngay với voucher" onPress={() => router.push('/')} /></View>
    </ScrollView>
  );
}

const s = StyleSheet.create({ ticket: { borderLeftWidth: 4, borderLeftColor: colors.primary, marginHorizontal: space.sm, borderRadius: 4, gap: 2 } });
