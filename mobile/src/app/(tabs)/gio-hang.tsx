import { useState } from 'react';
import { Alert, Modal, Pressable, ScrollView, SectionList, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { router } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { cart, catalog } from '@/lib/endpoints';
import { formatPrice } from '@/lib/format';
import { useProxyMember } from '@/lib/proxyMember';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { cartApi } from '@/features/orders/api';
import type { Cart, CartLine } from '@/lib/types';
import { useTranslation } from '@/i18n';

// M40 – Giỏ hàng (UC51): lines grouped by shop, tick per line / per shop / all, change variant, remove (icon or long press),
// warnings from the server (hết hàng, đổi giá, giới hạn mua…), the same cart as the web (server side)
export default function CartScreen() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const proxy = useProxyMember();
  const queryClient = useQueryClient();
  const [variantOf, setVariantOf] = useState<CartLine | null>(null);
  const query = useQuery({ queryKey: ['cart'], queryFn: cart.get, enabled: status === 'signedIn' });
  const set = (c: Cart) => queryClient.setQueryData(['cart'], c);
  const onError = (e: unknown) => Alert.alert(t('orders.cart.title'), errorMessage(e));
  const update = useMutation({
    mutationFn: (a: { line: CartLine; change: { quantity?: number; selected?: boolean } }) => cart.update(a.line.skuId, a.change),
    onSuccess: set,
    onError,
  });
  const select = useMutation({ mutationFn: (a: { selected: boolean; shopId: string | null }) => cartApi.select(a.selected, a.shopId), onSuccess: set, onError });
  const remove = useMutation({ mutationFn: (skuIds: string[]) => cartApi.remove(skuIds), onSuccess: (r) => set(r.data), onError });
  const changeSku = useMutation({
    mutationFn: (a: { from: string; to: string }) => cartApi.changeSku(a.from, a.to),
    onSuccess: (c) => { set(c); setVariantOf(null); },
    onError,
  });

  if (status !== 'signedIn') {
    return <Empty text={t('orders.cart.signInPrompt')}><Button title={t('orders.cart.signIn')} onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md }} /></Empty>;
  }
  if (query.isPending) return <Loading />;
  if (query.isError) return <ErrorView error={query.error} onRetry={() => void query.refetch()} />;
  const c = query.data;
  if (c.lineCount === 0) return <Empty text={t('orders.cart.empty')}><Button title={t('orders.cart.shopNow')} onPress={() => router.push('/')} style={{ marginTop: space.md }} /></Empty>;

  const buyable = c.shops.flatMap((s) => s.lines.filter((l) => l.canBuy));
  const allOn = buyable.length > 0 && buyable.every((l) => l.isSelected);
  const busy = update.isPending || select.isPending || remove.isPending;
  const confirmRemove = (line: CartLine) => Alert.alert(t('orders.cart.removeTitle'), t('orders.cart.removeMessage', { name: line.name }), [
    { text: t('orders.cart.no'), style: 'cancel' },
    { text: t('orders.cart.remove'), style: 'destructive', onPress: () => remove.mutate([line.skuId]) },
  ]);

  return (
    <View style={{ flex: 1 }}>
      {proxy && (
        <Pressable style={s.proxy} onPress={() => router.push('/mua-ho')} accessibilityRole="button">
          <Text>{t('orders.cart.proxyBuyingFor')}<Text style={{ fontWeight: '700' }}>{proxy.fullName}</Text> ›</Text>
        </Pressable>
      )}
      <SectionList
        sections={c.shops.map((shop) => ({ key: shop.shopId, shop, data: shop.lines }))}
        keyExtractor={(l) => l.skuId}
        refreshing={query.isRefetching}
        onRefresh={() => void query.refetch()}
        stickySectionHeadersEnabled={false}
        renderSectionHeader={({ section: { shop } }) => {
          const lines = shop.lines.filter((l) => l.canBuy);
          const on = lines.length > 0 && lines.every((l) => l.isSelected);
          return (
            <View style={s.shop}>
              <Pressable onPress={() => select.mutate({ selected: !on, shopId: shop.shopId })} disabled={lines.length === 0 || busy} style={s.check}
                accessibilityRole="checkbox" accessibilityState={{ checked: on }} accessibilityLabel={t('orders.cart.selectShopA11y', { shop: shop.shopName })}
                testID={`cart-shop-${shop.shopId}`}>
                <Ionicons name={on ? 'checkbox' : 'square-outline'} size={24} color={lines.length ? colors.primary : colors.border} />
              </Pressable>
              <Ionicons name="storefront-outline" size={18} color={colors.text} />
              <Text style={{ flex: 1, fontWeight: '700' }} numberOfLines={1}>{shop.shopName}</Text>
              <Pressable onPress={() => router.push(`/shop/${shop.shopId}` as never)} style={s.link} accessibilityRole="link"
                accessibilityLabel={t('orders.cart.viewShopA11y', { shop: shop.shopName })}>
                <Text style={{ color: colors.primary }}>{t('orders.cart.viewShop')}</Text>
              </Pressable>
            </View>
          );
        }}
        renderItem={({ item: line }) => (
          <Pressable style={s.line} onLongPress={() => confirmRemove(line)} delayLongPress={400} testID={`cart-line-${line.skuId}`}>
            <Pressable onPress={() => update.mutate({ line, change: { selected: !line.isSelected } })} disabled={!line.canBuy} style={s.check}
              accessibilityRole="checkbox" accessibilityState={{ checked: line.isSelected, disabled: !line.canBuy }} accessibilityLabel={t('orders.cart.selectLineA11y', { name: line.name })}>
              <Ionicons name={line.isSelected ? 'checkbox' : 'square-outline'} size={24} color={line.canBuy ? colors.primary : colors.border} />
            </Pressable>
            <Pressable onPress={() => router.push(`/product/${line.productId}`)} accessibilityRole="link" accessibilityLabel={t('orders.cart.viewLineA11y', { name: line.name })}>
              <Image source={line.imageUrl} style={[s.img, !line.canBuy && { opacity: 0.5 }]} cachePolicy="disk" />
            </Pressable>
            <View style={{ flex: 1, gap: 4 }}>
              <Text numberOfLines={2}>{line.name}</Text>
              {!!line.variant && (
                <Pressable onPress={() => setVariantOf(line)} style={s.variant} accessibilityRole="button" accessibilityLabel={t('orders.cart.changeVariantA11y', { variant: line.variant })}
                  testID={`cart-variant-${line.skuId}`}>
                  <Text style={{ color: colors.muted, fontSize: 13 }} numberOfLines={1}>{t('orders.cart.variant', { variant: line.variant })}</Text>
                  <Ionicons name="chevron-down" size={14} color={colors.muted} />
                </Pressable>
              )}
              {!!line.problem && <Text style={{ color: colors.warning, fontSize: 13 }}>{line.problem}</Text>}
              <View style={s.row}>
                <View>
                  <Text style={ui.price}>{formatPrice(line.price)}</Text>
                  {line.originalPrice > line.price && <Text style={s.strike}>{formatPrice(line.originalPrice)}</Text>}
                </View>
                <View style={s.qty}>
                  <Pressable style={s.qtyBtn} hitSlop={4} accessibilityRole="button" accessibilityLabel={t('orders.cart.decrease')} disabled={busy}
                    onPress={() => (line.quantity > 1 ? update.mutate({ line, change: { quantity: line.quantity - 1 } }) : confirmRemove(line))}>
                    <Text style={s.qtyText}>−</Text>
                  </Pressable>
                  <Text style={{ minWidth: 28, textAlign: 'center' }}>{line.quantity}</Text>
                  <Pressable style={s.qtyBtn} hitSlop={4} accessibilityRole="button" accessibilityLabel={t('orders.cart.increase')} disabled={busy || line.quantity >= line.available}
                    onPress={() => update.mutate({ line, change: { quantity: line.quantity + 1 } })}>
                    <Text style={[s.qtyText, line.quantity >= line.available && { color: colors.border }]}>+</Text>
                  </Pressable>
                </View>
              </View>
            </View>
            <Pressable onPress={() => confirmRemove(line)} style={s.check} accessibilityRole="button" accessibilityLabel={t('orders.cart.removeLineA11y', { name: line.name })}
              testID={`cart-remove-${line.skuId}`}>
              <Ionicons name="trash-outline" size={22} color={colors.muted} />
            </Pressable>
          </Pressable>
        )}
        ListFooterComponent={<Text style={[ui.muted, { padding: space.md }]}>{t('orders.cart.longPressHint')}</Text>}
      />
      <View style={s.bottom}>
        <Pressable onPress={() => select.mutate({ selected: !allOn, shopId: null })} disabled={buyable.length === 0 || busy} style={s.all}
          accessibilityRole="checkbox" accessibilityState={{ checked: allOn }} testID="cart-select-all">
          <Ionicons name={allOn ? 'checkbox' : 'square-outline'} size={24} color={colors.primary} />
          <Text>{t('orders.cart.all')}</Text>
        </Pressable>
        <View style={{ flex: 1, alignItems: 'flex-end' }}>
          <Text style={ui.muted}>{t('orders.cart.total', { count: c.selectedQuantity })}</Text>
          <Text style={[ui.price, { fontSize: 18 }]}>{formatPrice(c.selectedSubtotal)}</Text>
        </View>
        <Button title={t('orders.cart.checkout', { count: c.selectedQuantity })} onPress={() => router.push('/thanh-toan')} disabled={c.selectedQuantity === 0} testID="cart-checkout"
          style={{ minHeight: 48 }} />
      </View>
      <VariantSheet line={variantOf} onClose={() => setVariantOf(null)} busy={changeSku.isPending}
        onPick={(to) => variantOf && changeSku.mutate({ from: variantOf.skuId, to })} />
    </View>
  );
}

/** The product's SKUs, to switch the cart line to another colour / size */
function VariantSheet({ line, onClose, onPick, busy }: { line: CartLine | null; onClose: () => void; onPick: (skuId: string) => void; busy: boolean }) {
  const { t } = useTranslation();
  const product = useQuery({ queryKey: ['product', line?.productId], queryFn: () => catalog.product(line!.productId), enabled: !!line });
  return (
    <Modal visible={!!line} transparent animationType="slide" onRequestClose={onClose}>
      <Pressable style={s.backdrop} onPress={onClose} accessibilityLabel={t('orders.cart.close')} />
      <SafeAreaView edges={['bottom']} style={s.sheet}>
        <View style={s.sheetHead}>
          <Text style={[ui.title, { flex: 1 }]} numberOfLines={1}>{t('orders.cart.changeVariant')}</Text>
          <Pressable onPress={onClose} style={s.check} accessibilityRole="button" accessibilityLabel={t('orders.cart.close')}>
            <Ionicons name="close" size={24} color={colors.text} />
          </Pressable>
        </View>
        {product.isPending ? <Loading /> : product.isError ? <ErrorView error={product.error} onRetry={() => void product.refetch()} /> : (
          <ScrollView style={{ maxHeight: 420 }}>
            {product.data.skus.map((sku) => {
              const label = [sku.option1, sku.option2].filter(Boolean).join(', ') || t('orders.cart.defaultVariant');
              const on = sku.id === line?.skuId;
              const off = sku.available <= 0;
              return (
                <Pressable key={sku.id} disabled={off || on || busy} onPress={() => onPick(sku.id)} style={[s.sku, on && s.skuOn, off && { opacity: 0.45 }]}
                  accessibilityRole="radio" accessibilityState={{ selected: on, disabled: off }} testID={`cart-sku-${sku.id}`}>
                  <Text style={{ flex: 1 }}>{label}</Text>
                  <Text style={ui.price}>{formatPrice(sku.price)}</Text>
                  <Text style={{ color: colors.muted, fontSize: 13, minWidth: 64, textAlign: 'right' }}>{off ? t('orders.cart.outOfStock') : t('orders.cart.inStock', { count: sku.available })}</Text>
                </Pressable>
              );
            })}
          </ScrollView>
        )}
      </SafeAreaView>
    </Modal>
  );
}

const s = StyleSheet.create({
  proxy: { padding: space.md, backgroundColor: colors.primarySoft, minHeight: 48, justifyContent: 'center' },
  shop: { flexDirection: 'row', alignItems: 'center', gap: space.sm, backgroundColor: colors.surface, paddingRight: space.sm, marginTop: space.sm,
    borderBottomWidth: 1, borderBottomColor: colors.border },
  check: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  link: { minHeight: 48, justifyContent: 'center', paddingHorizontal: space.sm },
  line: { flexDirection: 'row', gap: space.sm, paddingVertical: space.md, paddingRight: space.xs, backgroundColor: colors.surface, alignItems: 'center' },
  img: { width: 72, height: 72, borderRadius: 4, backgroundColor: colors.bg },
  variant: { flexDirection: 'row', alignItems: 'center', gap: 4, alignSelf: 'flex-start', backgroundColor: colors.bg, paddingHorizontal: space.sm, minHeight: 32, borderRadius: 4 },
  row: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between' },
  strike: { color: colors.muted, fontSize: 12, textDecorationLine: 'line-through' },
  qty: { flexDirection: 'row', alignItems: 'center', borderWidth: 1, borderColor: colors.border, borderRadius: 4 },
  qtyBtn: { width: 44, height: 44, alignItems: 'center', justifyContent: 'center' },
  qtyText: { fontSize: 18 },
  bottom: { flexDirection: 'row', alignItems: 'center', padding: space.sm, gap: space.sm, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
  all: { flexDirection: 'row', alignItems: 'center', gap: 4, minHeight: 48 },
  backdrop: { flex: 1, backgroundColor: 'rgba(0,0,0,0.4)' },
  sheet: { backgroundColor: colors.surface, borderTopLeftRadius: 12, borderTopRightRadius: 12, paddingBottom: space.md },
  sheetHead: { flexDirection: 'row', alignItems: 'center', paddingLeft: space.md, borderBottomWidth: 1, borderBottomColor: colors.border },
  sku: { flexDirection: 'row', alignItems: 'center', gap: space.md, minHeight: 52, paddingHorizontal: space.md, borderBottomWidth: 1, borderBottomColor: colors.border },
  skuOn: { backgroundColor: colors.primarySoft },
});
