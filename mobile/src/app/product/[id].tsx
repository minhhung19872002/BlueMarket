import { useMemo, useState } from 'react';
import { Alert, Dimensions, FlatList, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { Image } from 'expo-image';
import { router, useLocalSearchParams } from 'expo-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { cart, catalog } from '@/lib/endpoints';
import { formatNumber, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { ProductTile } from '@/components/ProductGrid';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import type { PublicSku } from '@/lib/types';

const WIDTH = Dimensions.get('window').width;
const plain = (html: string) => html.replace(/<br\s*\/?>/gi, '\n').replace(/<\/p>/gi, '\n').replace(/<[^>]+>/g, '').replace(/&nbsp;/g, ' ').replace(/&amp;/g, '&').trim();

// UC31: gallery, price, variants (màu / size → giá, tồn), add to cart, buy now; UC32 related products
export default function ProductScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { status } = useAuth();
  const queryClient = useQueryClient();
  const product = useQuery({ queryKey: ['product', id], queryFn: () => catalog.product(id) });
  const related = useQuery({ queryKey: ['related', id], queryFn: () => catalog.related(id) });
  const [choice, setChoice] = useState<(string | null)[]>([null, null]);
  const [qty, setQty] = useState(1);

  const sku: PublicSku | undefined = useMemo(() => {
    const p = product.data;
    if (!p) return undefined;
    if (p.tiers.length === 0) return p.skus[0];
    return p.skus.find((k) => k.option1 === choice[0] && (p.tiers.length < 2 || k.option2 === choice[1]));
  }, [product.data, choice]);

  const add = useMutation({
    mutationFn: (buyNow: boolean) => cart.add(sku!.id, qty).then((r) => ({ r, buyNow })),
    onSuccess: ({ r, buyNow }) => {
      queryClient.setQueryData(['cart'], r.data);
      if (buyNow) router.push('/gio-hang');
      else Alert.alert('Giỏ hàng', r.message || 'Đã thêm vào giỏ hàng.');
    },
    onError: (e) => Alert.alert('Không thêm được', errorMessage(e)),
  });

  if (product.isPending) return <Loading />;
  if (product.isError) return <ErrorView error={product.error} onRetry={() => void product.refetch()} />;
  const p = product.data;
  const images = p.media.filter((m) => m.type === 'Image');
  const price = sku?.price ?? p.minPrice;
  const original = sku?.originalPrice ?? p.originalMinPrice;
  const buy = (buyNow: boolean) => {
    if (status !== 'signedIn') return router.push('/dang-nhap');
    if (!sku) return Alert.alert('Chọn phân loại', `Vui lòng chọn ${p.tiers.map((t) => t.name.toLowerCase()).join(', ')}.`);
    add.mutate(buyNow);
  };

  return (
    <View style={{ flex: 1 }}>
      <ScrollView>
        <FlatList
          horizontal pagingEnabled showsHorizontalScrollIndicator={false}
          data={images} keyExtractor={(m, i) => `${i}-${m.url}`}
          renderItem={({ item }) => <Image source={item.url} style={{ width: WIDTH, height: WIDTH }} contentFit="contain" cachePolicy="disk" />}
        />
        <View style={ui.card}>
          <Text style={s.name}>{p.name}</Text>
          <View style={s.priceRow}>
            <Text style={[ui.price, { fontSize: 22 }]}>{formatPrice(price)}</Text>
            {original > price && <Text style={s.strike}>{formatPrice(original)}</Text>}
            {p.discountPercent > 0 && <Text style={s.badge}>-{p.discountPercent}%</Text>}
          </View>
          <Text style={ui.muted}>★ {p.ratingAvg.toFixed(1)} ({formatNumber(p.ratingCount)} đánh giá) · Đã bán {formatNumber(p.soldCount)}</Text>
          {p.trade?.isVietnamese && <Text style={s.vn}>Hàng Việt Nam</Text>}
        </View>

        {p.tiers.map((tier, t) => (
          <View key={tier.name} style={ui.card}>
            <Text style={ui.label}>{tier.name}</Text>
            <View style={s.options}>
              {tier.options.map((o) => {
                const on = choice[t] === o.value;
                return (
                  <Pressable key={o.value} disabled={!o.available} onPress={() => setChoice((c) => c.map((v, i) => (i === t ? (on ? null : o.value) : v)))}
                    style={[s.option, on && s.optionOn, !o.available && { opacity: 0.4 }]}>
                    <Text style={{ color: on ? colors.primary : colors.text }}>{o.value}</Text>
                  </Pressable>
                );
              })}
            </View>
          </View>
        ))}

        <View style={[ui.card, s.qtyRow]}>
          <Text style={ui.label}>Số lượng</Text>
          <View style={s.qty}>
            <Pressable onPress={() => setQty((q) => Math.max(1, q - 1))} style={s.qtyBtn} accessibilityLabel="Giảm"><Text>−</Text></Pressable>
            <Text style={{ minWidth: 32, textAlign: 'center' }}>{qty}</Text>
            <Pressable onPress={() => setQty((q) => Math.min(sku?.available ?? p.totalAvailable, q + 1))} style={s.qtyBtn} accessibilityLabel="Tăng"><Text>+</Text></Pressable>
          </View>
          <Text style={ui.muted}>Còn {formatNumber(sku?.available ?? p.totalAvailable)}</Text>
        </View>

        <Pressable style={[ui.card, { flexDirection: 'row', alignItems: 'center', gap: space.md }]}>
          <Image source={p.shop.logoUrl} style={s.logo} />
          <View style={{ flex: 1 }}>
            <Text style={ui.title}>{p.shop.name}</Text>
            {!!p.shop.provinceName && <Text style={ui.muted}>{p.shop.provinceName}</Text>}
          </View>
        </Pressable>

        {p.attributes.length > 0 && (
          <View style={ui.card}>
            <Text style={ui.title}>Thông số</Text>
            {p.attributes.map((a) => <Text key={a.name} style={s.attr}><Text style={ui.muted}>{a.name}: </Text>{a.value}</Text>)}
          </View>
        )}
        <View style={ui.card}>
          <Text style={ui.title}>Mô tả sản phẩm</Text>
          <Text style={{ marginTop: space.sm, lineHeight: 20 }}>{plain(p.description)}</Text>
        </View>

        {!!related.data?.length && (
          <View style={{ paddingBottom: space.xl }}>
            <Text style={[ui.title, { margin: space.md }]}>Sản phẩm liên quan</Text>
            <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm, paddingHorizontal: space.sm }}>
              {related.data.map((r) => <View key={r.id} style={{ width: 150 }}><ProductTile p={r} /></View>)}
            </ScrollView>
          </View>
        )}
      </ScrollView>
      <View style={s.bottom}>
        <Button title="Thêm vào giỏ" variant="outline" onPress={() => buy(false)} loading={add.isPending && !add.variables} disabled={!p.purchasable} style={{ flex: 1 }} testID="add-to-cart" />
        <Button title="Mua ngay" onPress={() => buy(true)} loading={add.isPending && add.variables} disabled={!p.purchasable} style={{ flex: 1 }} testID="buy-now" />
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  name: { fontSize: 17, color: colors.text, marginBottom: space.sm },
  priceRow: { flexDirection: 'row', alignItems: 'center', gap: space.sm, marginBottom: space.xs },
  strike: { color: colors.muted, textDecorationLine: 'line-through' },
  badge: { color: colors.primary, backgroundColor: colors.primarySoft, paddingHorizontal: 4, borderRadius: 2, fontSize: 12 },
  vn: { marginTop: space.sm, color: colors.success, fontWeight: '600' },
  options: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm },
  option: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, paddingHorizontal: space.md, paddingVertical: space.sm },
  optionOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  qtyRow: { flexDirection: 'row', alignItems: 'center', gap: space.md },
  qty: { flexDirection: 'row', alignItems: 'center', borderWidth: 1, borderColor: colors.border, borderRadius: 4 },
  qtyBtn: { width: 36, height: 36, alignItems: 'center', justifyContent: 'center' },
  logo: { width: 48, height: 48, borderRadius: 24, backgroundColor: colors.bg },
  attr: { marginTop: 4 },
  bottom: { flexDirection: 'row', gap: space.sm, padding: space.sm, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
});
