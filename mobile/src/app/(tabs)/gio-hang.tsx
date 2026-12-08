import { Alert, Pressable, SectionList, StyleSheet, Text, View } from 'react-native';
import { Image } from 'expo-image';
import { router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { cart } from '@/lib/endpoints';
import { formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import type { Cart, CartLine } from '@/lib/types';

// UC51: lines grouped by shop, quantity, tick to buy, remove; the same cart as the web (server side)
export default function CartScreen() {
  const { status } = useAuth();
  const queryClient = useQueryClient();
  const query = useQuery({ queryKey: ['cart'], queryFn: cart.get, enabled: status === 'signedIn' });
  const set = (c: Cart) => queryClient.setQueryData(['cart'], c);
  const update = useMutation({
    mutationFn: (a: { line: CartLine; change: { quantity?: number; selected?: boolean } }) => cart.update(a.line.skuId, a.change),
    onSuccess: set,
    onError: (e) => Alert.alert('Giỏ hàng', errorMessage(e)),
  });
  const remove = useMutation({ mutationFn: (skuId: string) => cart.remove([skuId]), onSuccess: (r) => set(r.data) });

  if (status !== 'signedIn') {
    return <Empty text="Đăng nhập để xem giỏ hàng của bạn."><Button title="Đăng nhập" onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} /></Empty>;
  }
  if (query.isPending) return <Loading />;
  if (query.isError) return <ErrorView error={query.error} onRetry={() => void query.refetch()} />;
  const c = query.data;
  if (c.lineCount === 0) return <Empty text="Giỏ hàng trống."><Button title="Mua sắm ngay" onPress={() => router.push('/')} style={{ marginTop: space.md }} /></Empty>;

  return (
    <View style={{ flex: 1 }}>
      <SectionList
        sections={c.shops.map((shop) => ({ key: shop.shopId, title: shop.shopName, data: shop.lines }))}
        keyExtractor={(l) => l.skuId}
        refreshing={query.isRefetching}
        onRefresh={() => void query.refetch()}
        renderSectionHeader={({ section }) => <Text style={s.shop}>{section.title}</Text>}
        renderItem={({ item: line }) => (
          <View style={s.line}>
            <Pressable onPress={() => update.mutate({ line, change: { selected: !line.isSelected } })} disabled={!line.canBuy} hitSlop={8}
              accessibilityRole="checkbox" accessibilityState={{ checked: line.isSelected }}>
              <Ionicons name={line.isSelected ? 'checkbox' : 'square-outline'} size={22} color={line.canBuy ? colors.primary : colors.border} />
            </Pressable>
            <Pressable onPress={() => router.push(`/product/${line.productId}`)}>
              <Image source={line.imageUrl} style={s.img} cachePolicy="disk" />
            </Pressable>
            <View style={{ flex: 1, gap: 4 }}>
              <Text numberOfLines={2}>{line.name}</Text>
              {!!line.variant && <Text style={ui.muted}>{line.variant}</Text>}
              {!!line.problem && <Text style={{ color: colors.warning, fontSize: 12 }}>{line.problem}</Text>}
              <View style={s.row}>
                <Text style={ui.price}>{formatPrice(line.price)}</Text>
                <View style={s.qty}>
                  <Pressable style={s.qtyBtn} onPress={() => (line.quantity > 1 ? update.mutate({ line, change: { quantity: line.quantity - 1 } }) : remove.mutate(line.skuId))}><Text>−</Text></Pressable>
                  <Text style={{ minWidth: 28, textAlign: 'center' }}>{line.quantity}</Text>
                  <Pressable style={s.qtyBtn} onPress={() => update.mutate({ line, change: { quantity: line.quantity + 1 } })} disabled={line.quantity >= line.available}><Text>+</Text></Pressable>
                </View>
              </View>
            </View>
          </View>
        )}
      />
      <View style={s.bottom}>
        <View style={{ flex: 1 }}>
          <Text style={ui.muted}>Tổng ({c.selectedQuantity} sản phẩm)</Text>
          <Text style={[ui.price, { fontSize: 18 }]}>{formatPrice(c.selectedSubtotal)}</Text>
        </View>
        <Button title="Mua hàng" onPress={() => router.push('/thanh-toan')} disabled={c.selectedQuantity === 0} testID="cart-checkout" />
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  shop: { backgroundColor: colors.surface, padding: space.md, fontWeight: '700', marginTop: space.sm, borderBottomWidth: 1, borderBottomColor: colors.border },
  line: { flexDirection: 'row', gap: space.md, padding: space.md, backgroundColor: colors.surface, alignItems: 'center' },
  img: { width: 72, height: 72, borderRadius: 4, backgroundColor: colors.bg },
  row: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between' },
  qty: { flexDirection: 'row', alignItems: 'center', borderWidth: 1, borderColor: colors.border, borderRadius: 4 },
  qtyBtn: { width: 30, height: 30, alignItems: 'center', justifyContent: 'center' },
  bottom: { flexDirection: 'row', alignItems: 'center', padding: space.md, gap: space.md, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
});
