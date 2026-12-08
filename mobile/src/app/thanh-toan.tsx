import { useMemo, useState } from 'react';
import { Alert, Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { router } from 'expo-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { account, checkout, union } from '@/lib/endpoints';
import { proxyMember, useProxyMember } from '@/lib/proxyMember';
import { formatDate, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import type { CheckoutRequest, PaymentMethod } from '@/lib/types';

const newKey = () => `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`;

// UC52: the ticked cart lines → address, payment (COD / e-gift voucher Công đoàn), expected delivery, place the order.
// Paying with e-gift vouchers needs the SMS code sent to the vouchers' owner (spec 7.1, 7.2).
export default function CheckoutScreen() {
  const queryClient = useQueryClient();
  const [addressId, setAddressId] = useState<string | null>(null);
  const [method, setMethod] = useState<PaymentMethod | null>(null);
  const [otp, setOtp] = useState('');
  const [otpPhone, setOtpPhone] = useState<string | null>(null);
  // One key per screen: a double tap or a retry after a timeout never places twice
  const [key] = useState(newKey);

  // UC53: buying for a member — their addresses are offered too, their vouchers and their phone receive the OTP
  const proxy = useProxyMember();
  const forMemberId = proxy?.userId ?? null;
  const addresses = useQuery({ queryKey: ['addresses'], queryFn: account.addresses });
  const memberAddresses = useQuery({ queryKey: ['union-member-addresses', forMemberId], queryFn: () => union.addresses(forMemberId!), enabled: !!forMemberId });
  const request: CheckoutRequest = useMemo(() => ({
    addressId, shops: [], platformVoucherCode: null, freeshipVoucherCode: null, useCoins: false, paymentMethod: method ?? 'Cod', giftVoucherIds: null,
    proxyForUserId: forMemberId,
  }), [addressId, method, forMemberId]);
  const quote = useQuery({ queryKey: ['quote', request], queryFn: () => checkout.quote(request), placeholderData: (prev) => prev });

  const sendOtp = useMutation({
    mutationFn: () => checkout.giftOtp(forMemberId),
    onSuccess: (r) => setOtpPhone(r.data.maskedPhone),
    onError: (e) => Alert.alert('Mã OTP', errorMessage(e)),
  });
  const place = useMutation({
    mutationFn: async () => {
      const q = quote.data!;
      const ticket = q.paymentMethod === 'GiftVoucher' ? (await checkout.giftVerify(otp, forMemberId)).ticket : null;
      return checkout.place(key, { ...request, paymentMethod: q.paymentMethod }, q.grandTotal, ticket);
    },
    onSuccess: (r) => {
      void queryClient.invalidateQueries({ queryKey: ['cart'] });
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
      const codes = r.orders.map((o) => o.code).join(', ');
      if (forMemberId) proxyMember.set(null);
      Alert.alert('Đặt hàng thành công', `Mã đơn: ${codes}`, [{ text: 'Xem đơn mua', onPress: () => router.replace('/don-hang') }]);
    },
    onError: (e) => { Alert.alert('Chưa đặt được hàng', errorMessage(e)); void quote.refetch(); },
  });

  if (quote.isPending) return <Loading />;
  if (quote.isError) return <ErrorView error={quote.error} onRetry={() => void quote.refetch()} />;
  const q = quote.data;
  const gift = q.paymentMethod === 'GiftVoucher';

  return (
    <View style={{ flex: 1 }}>
      <ScrollView>
        {q.proxyFor && (
          <View style={[ui.card, { backgroundColor: colors.primarySoft }]} testID="checkout-proxy">
            <Text style={ui.title}>Mua hộ, nhận hộ cho đoàn viên</Text>
            <Text>{[q.proxyFor.fullName, q.proxyFor.maskedPhone, q.proxyFor.memberCode && `Mã ĐV ${q.proxyFor.memberCode}`, q.proxyFor.unionName].filter(Boolean).join(' · ')}</Text>
            {(memberAddresses.data ?? []).map((a) => {
              const on = (addressId ?? q.address?.id) === a.id;
              return (
                <Pressable key={a.id} onPress={() => setAddressId(a.id)} style={[s.choice, on && s.choiceOn]} accessibilityRole="radio" accessibilityState={{ selected: on }}>
                  <Text style={{ fontWeight: '600' }}>Giao tới đoàn viên: {a.receiverName}{a.maskedPhone ? ` · ${a.maskedPhone}` : ''}</Text>
                  <Text style={ui.muted}>{[a.street, a.wardName, a.provinceName].filter(Boolean).join(', ')}</Text>
                </Pressable>
              );
            })}
            <Button title="Mua cho chính tôi" variant="outline" onPress={() => { proxyMember.set(null); setAddressId(null); setOtp(''); setOtpPhone(null); }}
              style={{ marginTop: space.md }} testID="proxy-clear" />
          </View>
        )}

        <View style={ui.card}>
          <Text style={ui.title}>{q.proxyFor ? 'Hoặc nhận hộ tại địa chỉ của tôi' : 'Địa chỉ nhận hàng'}</Text>
          {(addresses.data ?? []).map((a) => {
            const on = (addressId ?? q.address?.id) === a.id;
            return (
              <Pressable key={a.id} onPress={() => setAddressId(a.id)} style={[s.choice, on && s.choiceOn]} accessibilityRole="radio" accessibilityState={{ selected: on }}>
                <Text style={{ fontWeight: '600' }}>{a.receiverName} · {a.phone}{a.isDefault ? '  (mặc định)' : ''}</Text>
                <Text style={ui.muted}>{[a.street, a.wardName, a.provinceName].filter(Boolean).join(', ')}</Text>
              </Pressable>
            );
          })}
          {addresses.data?.length === 0 && <Text style={ui.muted}>Chưa có địa chỉ: vui lòng thêm địa chỉ trên website (Tài khoản › Địa chỉ).</Text>}
        </View>

        {q.shops.map((shop) => {
          const carrier = shop.shippingOptions.find((o) => o.code === shop.carrierCode) ?? shop.shippingOptions[0];
          return (
            <View key={shop.shopId} style={ui.card}>
              <Text style={ui.title}>{shop.shopName}</Text>
              {shop.lines.map((l) => (
                <View key={l.skuId} style={s.line}>
                  <Text style={{ flex: 1 }} numberOfLines={2}>{l.name}{l.variant ? ` (${l.variant})` : ''} × {l.quantity}</Text>
                  <Text>{formatPrice(l.unitPrice * l.quantity)}</Text>
                </View>
              ))}
              {carrier && <Text style={s.ship}>{carrier.name}: {formatPrice(shop.shippingFee)} · dự kiến giao trước {formatDate(carrier.expectedDate)}</Text>}
            </View>
          );
        })}

        <View style={ui.card}>
          <Text style={ui.title}>Phương thức thanh toán</Text>
          {q.paymentMethods.filter((m) => m.code === 'Cod' || m.code === 'GiftVoucher' || m.available).map((m) => {
            const on = q.paymentMethod === m.code;
            return (
              <Pressable key={m.code} disabled={!m.available} onPress={() => { setMethod(m.code); setOtp(''); setOtpPhone(null); }}
                style={[s.choice, on && s.choiceOn, !m.available && { opacity: 0.5 }]} accessibilityRole="radio" accessibilityState={{ selected: on }}>
                <Text style={{ fontWeight: '600' }}>{m.name}</Text>
                {!!m.reason && <Text style={ui.muted}>{m.reason}</Text>}
              </Pressable>
            );
          })}
          {gift && q.gift && (
            <View style={{ marginTop: space.md }}>
              <Text>Voucher Công đoàn của {q.gift.ownerName}: dùng {formatPrice(q.gift.covered)}{q.gift.missing > 0 ? `, còn thiếu ${formatPrice(q.gift.missing)}` : ''}</Text>
              {otpPhone ? (
                <>
                  <Text style={ui.label}>Nhập mã OTP đã gửi tới {otpPhone}</Text>
                  <TextInput style={ui.input} value={otp} onChangeText={setOtp} keyboardType="number-pad" maxLength={6} autoComplete="sms-otp" textContentType="oneTimeCode" testID="gift-otp" />
                </>
              ) : (
                <Button title={`Gửi mã OTP tới ${q.gift.maskedPhone ?? 'chủ voucher'}`} variant="outline" loading={sendOtp.isPending} onPress={() => sendOtp.mutate()} style={{ marginTop: space.md }} />
              )}
            </View>
          )}
        </View>

        <View style={ui.card}>
          <Row label="Tiền hàng" value={formatPrice(q.subtotal)} />
          <Row label="Phí vận chuyển" value={formatPrice(q.shippingFee)} />
          {q.shopDiscount + q.platformDiscount + q.shippingDiscount > 0 && <Row label="Giảm giá" value={`-${formatPrice(q.shopDiscount + q.platformDiscount + q.shippingDiscount)}`} />}
          <Row label="Tổng thanh toán" value={formatPrice(q.grandTotal)} strong />
          {q.problems.map((p) => <Text key={p} style={{ color: colors.warning, marginTop: 4 }}>{p}</Text>)}
        </View>
      </ScrollView>
      <View style={s.bottom}>
        <Button
          title={`Đặt hàng · ${formatPrice(q.grandTotal)}`}
          onPress={() => place.mutate()}
          loading={place.isPending}
          disabled={!q.canPlace || quote.isFetching || (gift && otp.length !== 6)}
          style={{ flex: 1 }}
          testID="place-order"
        />
      </View>
    </View>
  );
}

const Row = ({ label, value, strong }: { label: string; value: string; strong?: boolean }) => (
  <View style={s.line}>
    <Text style={strong ? ui.title : undefined}>{label}</Text>
    <Text style={strong ? [ui.price, { fontSize: 18 }] : undefined}>{value}</Text>
  </View>
);

const s = StyleSheet.create({
  choice: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, padding: space.md, marginTop: space.sm },
  choiceOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  line: { flexDirection: 'row', justifyContent: 'space-between', gap: space.md, marginTop: space.sm },
  ship: { marginTop: space.sm, color: colors.success },
  bottom: { padding: space.sm, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
});
