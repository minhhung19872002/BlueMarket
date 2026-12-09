import { useEffect, useMemo, useRef, useState } from 'react';
import { Alert, Dimensions, FlatList, Modal, Pressable, ScrollView, Share, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { cart, catalog } from '@/lib/endpoints';
import { API_ORIGIN } from '@/lib/config';
import { useFeature } from '@/lib/appConfig';
import { formatDate, formatNumber, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { HtmlView } from '@/components/HtmlView';
import { Button, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { discovery } from '@/features/discovery/api';
import { ProductStrip, SectionHeader, Stars, VoucherTicket } from '@/features/discovery/components';
import { PhotoViewer } from '@/features/discovery/PhotoViewer';
import { countdown, useClaimVoucher, useNow, useRequireSignIn, useWishlist } from '@/features/discovery/hooks';
import type { ProductPage, PublicSku } from '@/lib/types';
import { useTranslation } from '@/i18n';

const WIDTH = Dimensions.get('window').width;
const DESCRIPTION_COLLAPSED = 260;

type Intent = 'cart' | 'buy';

/** M31: the variant sheet — variant photo, price and stock of the chosen SKU, chips (sold-out ones dimmed), quantity within stock and the per-buyer limit */
function VariantSheet({ p, intent, choice, setChoice, sku, qty, setQty, limit, busy, onConfirm, onClose }: {
  p: ProductPage; intent: Intent | null; choice: (string | null)[]; setChoice: (c: (string | null)[]) => void; sku: PublicSku | undefined;
  qty: number; setQty: (n: number) => void; limit: number; busy: boolean; onConfirm: () => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  // An option stays tappable if some SKU with it (and the other chosen option) still has stock
  const optionAvailable = (tier: number, value: string) => p.skus.some((k) => {
    const mine = tier === 0 ? k.option1 : k.option2;
    const otherChoice = choice[tier === 0 ? 1 : 0];
    const other = tier === 0 ? k.option2 : k.option1;
    return mine === value && k.available > 0 && (p.tiers.length < 2 || otherChoice === null || other === otherChoice);
  });
  const optionImage = p.tiers[0]?.options.find((o) => o.value === choice[0])?.imageUrl
    ?? p.media.find((m) => m.type === 'Image' && m.optionValue === choice[0])?.url ?? p.media.find((m) => m.type === 'Image')?.url ?? null;
  const missing = p.tiers.filter((_, i) => !choice[i]).map((tier) => tier.name.toLowerCase());
  return (
    <Modal visible={intent !== null} transparent animationType="slide" onRequestClose={onClose}>
      <Pressable style={s.backdrop} onPress={onClose} accessibilityLabel={t('discovery.product.close')} />
      <SafeAreaView edges={['bottom']} style={s.sheet}>
        <View style={s.sheetHead}>
          <Image source={optionImage} style={s.sheetImg} contentFit="cover" />
          <View style={{ flex: 1 }}>
            <Text style={[ui.price, { fontSize: 20 }]}>{formatPrice(sku?.price ?? p.minPrice)}</Text>
            {sku && sku.originalPrice > sku.price && <Text style={s.strike}>{formatPrice(sku.originalPrice)}</Text>}
            <Text style={ui.muted}>{t('discovery.product.stock', { count: formatNumber(sku?.available ?? p.totalAvailable) })}</Text>
          </View>
          <Pressable onPress={onClose} style={s.iconBtn} accessibilityLabel={t('discovery.product.closeVariants')} testID="variant-close">
            <Ionicons name="close" size={24} color={colors.text} />
          </Pressable>
        </View>
        <ScrollView style={{ maxHeight: 360 }} contentContainerStyle={{ padding: space.md }}>
          {p.tiers.map((tier, ti) => (
            <View key={tier.name} style={{ marginBottom: space.md }}>
              <Text style={ui.label}>{tier.name}</Text>
              <View style={s.options}>
                {tier.options.map((o) => {
                  const on = choice[ti] === o.value;
                  const ok = o.available && optionAvailable(ti, o.value);
                  return (
                    <Pressable key={o.value} disabled={!ok} onPress={() => setChoice(choice.map((v, i) => (i === ti ? (on ? null : o.value) : v)))}
                      style={[s.option, on && s.optionOn, !ok && { opacity: 0.35 }]} accessibilityRole="radio"
                      accessibilityState={{ selected: on, disabled: !ok }} testID={`variant-${ti}-${o.value}`}>
                      <Text style={{ color: on ? colors.primary : colors.text }}>{o.value}</Text>
                    </Pressable>
                  );
                })}
              </View>
            </View>
          ))}
          <View style={s.qtyRow}>
            <Text style={[ui.label, { marginTop: 0, flex: 1 }]}>{t('discovery.product.quantity')}</Text>
            <View style={s.qty}>
              <Pressable onPress={() => setQty(Math.max(1, qty - 1))} style={s.qtyBtn} accessibilityLabel={t('discovery.product.decrease')} testID="qty-minus"><Text style={s.qtyText}>−</Text></Pressable>
              <Text style={{ minWidth: 40, textAlign: 'center', fontSize: 16 }} testID="qty-value">{qty}</Text>
              <Pressable onPress={() => setQty(Math.min(Math.max(1, limit), qty + 1))} disabled={qty >= limit} style={[s.qtyBtn, qty >= limit && { opacity: 0.35 }]}
                accessibilityLabel={t('discovery.product.increase')} testID="qty-plus"><Text style={s.qtyText}>+</Text></Pressable>
            </View>
          </View>
          {p.maxPerBuyer ? <Text style={[ui.muted, { textAlign: 'left', marginTop: 4 }]}>{t('discovery.product.maxPerBuyer', { count: p.maxPerBuyer })}</Text> : null}
        </ScrollView>
        <View style={{ padding: space.md }}>
          <Button
            title={missing.length ? t('discovery.product.choose', { options: missing.join(', ') }) : intent === 'buy' ? t('discovery.product.buyNow') : t('discovery.product.addToCart')}
            onPress={onConfirm} disabled={missing.length > 0 || !sku || sku.available <= 0 || limit <= 0} loading={busy}
            style={{ minHeight: 48 }} testID="variant-confirm"
          />
        </View>
      </SafeAreaView>
    </Modal>
  );
}

// M30 / UC31–UC33: gallery, price (+ Flash Sale), ♥, vouchers, variants (M31), shipping, shop, description, reviews, same-shop and related products
export default function ProductScreen() {
  const { t } = useTranslation();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const requireSignIn = useRequireSignIn();
  const chatOn = useFeature('chat');
  const queryClient = useQueryClient();
  const wish = useWishlist();

  const product = useQuery({ queryKey: ['product', id], queryFn: () => catalog.product(id) });
  const related = useQuery({ queryKey: ['related', id], queryFn: () => catalog.related(id) });
  const sameShop = useQuery({ queryKey: ['shop-products-of', id], queryFn: () => discovery.shopProducts(id) });
  const deals = useQuery({ queryKey: ['deals', id], queryFn: () => discovery.deals(id) });
  const shipping = useQuery({ queryKey: ['shipping', id, signedIn], queryFn: () => discovery.shipping(id), retry: false });
  const reviews = useQuery({ queryKey: ['reviews', id, 'top3'], queryFn: () => discovery.reviews(id, {}, 1, 3) });
  const vouchers = useQuery({ queryKey: ['product-vouchers', id], queryFn: () => discovery.productVouchers(id), enabled: !!id });
  const claim = useClaimVoucher(['product-vouchers', id]);

  // UC31: one view per opening of the screen (best effort)
  const viewed = useRef(false);
  useEffect(() => {
    if (viewed.current || !id) return;
    viewed.current = true;
    void discovery.recordView(id).catch(() => undefined);
  }, [id]);

  const [choice, setChoice] = useState<(string | null)[]>([null, null]);
  const [qty, setQty] = useState(1);
  const [intent, setIntent] = useState<Intent | null>(null);
  const [page, setPage] = useState(0);
  const [viewer, setViewer] = useState<number | null>(null);
  const [expanded, setExpanded] = useState(false);
  const offset = useMemo(() => (deals.data ? new Date(deals.data.serverTime).getTime() - Date.now() : 0), [deals.data]);
  const now = useNow(1000, offset);

  const sku: PublicSku | undefined = useMemo(() => {
    const p = product.data;
    if (!p) return undefined;
    if (p.tiers.length === 0) return p.skus[0];
    return p.skus.find((k) => k.option1 === choice[0] && (p.tiers.length < 2 || k.option2 === choice[1]));
  }, [product.data, choice]);

  const flash = deals.data?.flash ?? null;
  const flashLive = !!flash && new Date(flash.startAt).getTime() <= now && now < new Date(flash.endAt).getTime();
  // Quantity cap: stock of the SKU, the product's per-buyer limit, the Flash Sale per-buyer limit while it runs
  const limit = Math.min(
    sku?.available ?? product.data?.totalAvailable ?? 0,
    product.data?.maxPerBuyer || Infinity,
    flashLive && flash.perUserLimit > 0 ? flash.perUserLimit : Infinity,
  );
  useEffect(() => { setQty((q) => Math.max(1, Math.min(q, limit))); }, [limit]);

  const add = useMutation({
    mutationFn: (buyNow: boolean) => cart.add(sku!.id, qty).then((r) => ({ r, buyNow })),
    onSuccess: ({ r, buyNow }) => {
      queryClient.setQueryData(['cart'], r.data);
      setIntent(null);
      if (buyNow) router.push('/gio-hang');
      else Alert.alert(t('discovery.product.cartTitle'), r.message || t('discovery.product.addedToCart'));
    },
    onError: (e) => Alert.alert(t('discovery.product.addFailed'), errorMessage(e)),
  });

  if (!product.data) return product.isError ? <ErrorView error={product.error} onRetry={() => void product.refetch()} /> : <Loading />;
  const p = product.data;
  const images = p.media.filter((m) => m.type === 'Image');
  const price = sku?.price ?? p.minPrice;
  const original = sku?.originalPrice ?? p.originalMinPrice;
  const liked = wish.has(p.id);
  const webUrl = `${API_ORIGIN}/san-pham/${p.id}`;
  const applicable = vouchers.data ?? [];
  const ship = shipping.data?.options.slice().sort((a, b) => a.fee - b.fee)[0];

  const open = (what: Intent) => {
    if (!requireSignIn()) return;
    if (p.tiers.length > 0 || !sku) return setIntent(what);
    add.mutate(what === 'buy');
  };
  const share = () => void Share.share({ title: p.name, message: `${p.name}\n${webUrl}`, url: webUrl }).catch(() => undefined);
  const toggleLike = () => { if (requireSignIn()) wish.toggle.mutate({ productId: p.id, on: !liked }); };
  const chat = () => { if (requireSignIn()) router.push(`/chat/shop/${p.shop.id}?productId=${p.id}` as never); };

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{
        title: t('discovery.product.title'),
        headerRight: () => (
          <View style={{ flexDirection: 'row' }}>
            <Pressable onPress={share} style={s.iconBtn} accessibilityLabel={t('discovery.product.share')} testID="product-share">
              <Ionicons name="share-social-outline" size={24} color={colors.primary} />
            </Pressable>
            <Pressable onPress={toggleLike} style={s.iconBtn} accessibilityLabel={liked ? t('discovery.product.unlike') : t('discovery.product.like')}
              accessibilityState={{ selected: liked }} testID="product-like">
              <Ionicons name={liked ? 'heart' : 'heart-outline'} size={24} color={colors.primary} />
            </Pressable>
          </View>
        ),
      }} />
      <ScrollView>
        <View>
          <FlatList
            horizontal pagingEnabled showsHorizontalScrollIndicator={false}
            data={images} keyExtractor={(m, i) => `${i}-${m.url}`}
            onMomentumScrollEnd={(e) => setPage(Math.round(e.nativeEvent.contentOffset.x / WIDTH))}
            renderItem={({ item, index }) => (
              <Pressable onPress={() => setViewer(index)} accessibilityRole="imagebutton" accessibilityLabel={t('discovery.product.photoA11y', { n: index + 1 })}>
                <Image full source={item.url} style={{ width: WIDTH, height: WIDTH }} contentFit="contain" cachePolicy="disk" />
              </Pressable>
            )}
          />
          {images.length > 1 && <Text style={s.pager}>{page + 1}/{images.length}</Text>}
        </View>

        {flash && (flashLive || new Date(flash.startAt).getTime() > now) && (
          <View style={s.flash}>
            <Ionicons name="flash" size={18} color="#fff" />
            <Text style={s.flashText}>FLASH SALE</Text>
            <View style={{ flex: 1 }} />
            <Text style={s.flashText}>{t(flashLive ? 'discovery.product.endsIn' : 'discovery.product.startsIn', { time: countdown(flashLive ? flash.endAt : flash.startAt, now) })}</Text>
          </View>
        )}
        <View style={ui.card}>
          <Text style={s.name}>{p.name}</Text>
          <View style={s.priceRow}>
            <Text style={[ui.price, { fontSize: 22 }]}>{formatPrice(price)}</Text>
            {original > price && <Text style={s.strike}>{formatPrice(original)}</Text>}
            {p.discountPercent > 0 && <Text style={s.badge}>-{p.discountPercent}%</Text>}
          </View>
          <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.sm }}>
            {p.ratingCount > 0 && <Stars value={p.ratingAvg} />}
            <Text style={ui.muted}>{p.ratingCount > 0 ? `${p.ratingAvg.toFixed(1)} (${formatNumber(p.ratingCount)})` : t('discovery.common.noRating')} · {t('discovery.common.sold', { n: formatNumber(p.soldCount) })}</Text>
          </View>
          {p.trade?.isVietnamese && <Text style={s.vn}>{t('discovery.product.vietnamese')}</Text>}
        </View>

        {(applicable.length > 0 || !!deals.data?.offers.length) && (
          <View style={ui.card}>
            <SectionHeader title={t('discovery.product.offers')} />
            {applicable.length > 0 && (
              <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm }}>
                {applicable.map((v) => (
                  <VoucherTicket key={v.voucher.id} v={v} width={270} claiming={claim.isPending && claim.variables === v.voucher.id}
                    onClaim={() => { if (requireSignIn()) claim.mutate(v.voucher.id); }} />
                ))}
              </ScrollView>
            )}
            {deals.data?.offers.map((o) => (
              <View key={o.promotionId} style={s.offer}>
                <Ionicons name="gift-outline" size={18} color={colors.primary} />
                <Text style={{ flex: 1, color: colors.text }}>{o.name}: {o.text}</Text>
              </View>
            ))}
          </View>
        )}

        <Pressable style={[ui.card, s.line]} onPress={() => open('cart')} accessibilityRole="button" testID="open-variants">
          <Text style={{ color: colors.text, flex: 1 }}>
            {p.tiers.length === 0 ? t('discovery.product.quantityLine', { qty }) : sku ? t('discovery.product.chosen', { options: [sku.option1, sku.option2].filter(Boolean).join(', '), qty })
              : t('discovery.product.choose', { options: p.tiers.map((tier) => tier.name.toLowerCase()).join(', ') })}
          </Text>
          <Ionicons name="chevron-forward" size={18} color={colors.muted} />
        </Pressable>

        <View style={[ui.card, { gap: 4 }]}>
          <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.sm }}>
            <Ionicons name="car-outline" size={20} color={colors.success} />
            <Text style={ui.title}>{t('discovery.product.shipping')}</Text>
          </View>
          {ship ? (
            <>
              <Text style={{ color: colors.text }}>{t('discovery.product.shipTo', { place: shipping.data?.destination.label, fee: ship.fee > 0 ? formatPrice(ship.fee) : t('discovery.product.free') })}</Text>
              <Text style={ui.muted}>{t('discovery.product.expected', { date: formatDate(ship.expectedDate), carrier: ship.name })}{shipping.data?.fromProvinceName ? ` · ${t('discovery.product.shipFrom', { province: shipping.data.fromProvinceName })}` : ''}</Text>
            </>
          ) : <Text style={ui.muted}>{shipping.isPending ? t('discovery.product.shippingCalculating') : t('discovery.product.shippingLater')}</Text>}
        </View>

        <View style={[ui.card, { gap: space.md }]}>
          <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.md }}>
            <Image source={p.shop.logoUrl} style={s.logo} cachePolicy="disk" />
            <View style={{ flex: 1 }}>
              <Text style={ui.title} numberOfLines={1}>{p.shop.name}</Text>
              <Text style={ui.muted}>{[p.shop.provinceName, t('discovery.common.productCount', { count: p.shop.productCount, n: formatNumber(p.shop.productCount) }), p.shop.ratingCount > 0 ? `${p.shop.ratingAvg.toFixed(1)} ★` : null].filter(Boolean).join(' · ')}</Text>
            </View>
          </View>
          <View style={{ flexDirection: 'row', gap: space.md }}>
            <Button title={t('discovery.product.viewShop')} variant="outline" style={{ flex: 1, minHeight: 48 }} onPress={() => router.push(`/shop/${p.shop.slug}`)} testID="view-shop" />
            {chatOn && <Button title={t('discovery.product.chatShop')} variant="outline" style={{ flex: 1, minHeight: 48 }} onPress={chat} testID="chat-shop" />}
          </View>
        </View>

        {(p.attributes.length > 0 || p.trade) && (
          <View style={ui.card}>
            <Text style={ui.title}>{t('discovery.product.specs')}</Text>
            {!!p.trade?.code && <Text style={s.attr}><Text style={ui.muted}>{t('discovery.product.code')}</Text>{p.trade.code}</Text>}
            {!!p.brandName && <Text style={s.attr}><Text style={ui.muted}>{t('discovery.product.brand')}</Text>{p.brandName}</Text>}
            {!!p.trade?.unitName && <Text style={s.attr}><Text style={ui.muted}>{t('discovery.product.unit')}</Text>{p.trade.unitName}</Text>}
            {p.attributes.map((a) => <Text key={a.name} style={s.attr}><Text style={ui.muted}>{a.name}: </Text>{a.value}</Text>)}
            {(p.trade?.warrantyMonths || p.trade?.warrantyNote) && (
              <Text style={s.attr}><Text style={ui.muted}>{t('discovery.product.warranty')}</Text>{[p.trade.warrantyMonths ? t('discovery.product.months', { count: p.trade.warrantyMonths }) : null, p.trade.warrantyNote].filter(Boolean).join(' · ')}</Text>
            )}
          </View>
        )}

        <View style={ui.card}>
          <Text style={ui.title}>{t('discovery.product.description')}</Text>
          <View style={[{ marginTop: space.sm, overflow: 'hidden' }, !expanded && { maxHeight: DESCRIPTION_COLLAPSED }]}>
            <HtmlView html={p.description || `<p>${t('discovery.product.noDescription')}</p>`} testID="product-description" />
          </View>
          <Pressable onPress={() => setExpanded((e) => !e)} style={s.more} accessibilityRole="button" testID="toggle-description">
            <Text style={{ color: colors.primary }}>{expanded ? t('discovery.product.collapse') : t('discovery.product.more')}</Text>
            <Ionicons name={expanded ? 'chevron-up' : 'chevron-down'} size={16} color={colors.primary} />
          </Pressable>
        </View>

        <View style={ui.card}>
          <SectionHeader title={t('discovery.reviews.title')} onMore={() => router.push(`/danh-gia/${p.id}`)} moreTestID="all-reviews" />
          {reviews.data && reviews.data.summary.total > 0 ? (
            <>
              <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.sm, marginBottom: space.sm }}>
                <Text style={[ui.price, { fontSize: 20 }]}>{reviews.data.summary.average.toFixed(1)}/5</Text>
                <Stars value={reviews.data.summary.average} />
                <Text style={ui.muted}>({t('discovery.common.reviewCount', { count: reviews.data.summary.total, n: formatNumber(reviews.data.summary.total) })})</Text>
              </View>
              {reviews.data.reviews.items.map((r) => (
                <View key={r.id} style={s.review}>
                  <Text style={{ fontWeight: '600', color: colors.text }}>{r.reviewerName}</Text>
                  <Stars value={r.rating} size={12} />
                  {!!r.variant && <Text style={[ui.muted, { textAlign: 'left', fontSize: 12 }]}>{t('discovery.review.variant', { variant: r.variant })}</Text>}
                  {!!r.content && <Text style={{ color: colors.text, marginTop: 2 }} numberOfLines={4}>{r.content}</Text>}
                  {r.media.some((m) => m.type === 'Image') && (
                    <View style={{ flexDirection: 'row', gap: space.xs, marginTop: 4 }}>
                      {r.media.filter((m) => m.type === 'Image').slice(0, 4).map((m, i) => <Image key={`${i}-${m.url}`} source={m.url} style={s.reviewImg} cachePolicy="disk" />)}
                    </View>
                  )}
                  {!!r.sellerReply && <Text style={s.reply}>{t('discovery.product.shopReply', { reply: r.sellerReply })}</Text>}
                </View>
              ))}
            </>
          ) : <Text style={[ui.muted, { textAlign: 'left' }]}>{reviews.isPending ? t('discovery.product.loadingReviews') : t('discovery.product.noReviews')}</Text>}
        </View>

        {!!sameShop.data?.length && (
          <View style={s.strip}>
            <View style={{ paddingHorizontal: space.md }}><SectionHeader title={t('discovery.product.sameShop')} onMore={() => router.push(`/shop/${p.shop.slug}`)} /></View>
            <ProductStrip products={sameShop.data} testID="same-shop-products" />
          </View>
        )}
        {!!related.data?.length && (
          <View style={[s.strip, { paddingBottom: space.xl }]}>
            <Text style={[ui.title, { marginHorizontal: space.md, marginBottom: space.sm }]}>{t('discovery.product.related')}</Text>
            <ProductStrip products={related.data} testID="related-products" />
          </View>
        )}
      </ScrollView>
      <SafeAreaView edges={['bottom']} style={s.bottom}>
        {chatOn && (
          <Pressable onPress={chat} style={s.chatBtn} accessibilityRole="button" accessibilityLabel={t('discovery.product.chatShop')} testID="bottom-chat">
            <Ionicons name="chatbubble-ellipses-outline" size={22} color={colors.primary} />
            <Text style={{ fontSize: 11, color: colors.primary }}>{t('discovery.product.chat')}</Text>
          </Pressable>
        )}
        <Button title={t('discovery.product.addToCartShort')} variant="outline" onPress={() => open('cart')} loading={add.isPending && intent === null && !add.variables}
          disabled={!p.purchasable} style={s.bottomBtn} testID="add-to-cart" />
        <Button title={p.purchasable ? t('discovery.product.buyNow') : t('discovery.product.outOfStock')} onPress={() => open('buy')} loading={add.isPending && intent === null && add.variables}
          disabled={!p.purchasable} style={s.bottomBtn} testID="buy-now" />
      </SafeAreaView>
      <VariantSheet
        p={p} intent={intent} choice={choice} setChoice={setChoice} sku={sku} qty={qty} setQty={setQty} limit={limit} busy={add.isPending}
        onConfirm={() => add.mutate(intent === 'buy')} onClose={() => setIntent(null)}
      />
      {viewer !== null && <PhotoViewer urls={images.map((m) => m.url)} start={viewer} onClose={() => setViewer(null)} />}
    </View>
  );
}

const s = StyleSheet.create({
  iconBtn: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  pager: { position: 'absolute', right: space.md, bottom: space.md, backgroundColor: 'rgba(0,0,0,0.5)', color: '#fff', paddingHorizontal: 8, borderRadius: 10, fontSize: 12 },
  flash: { flexDirection: 'row', alignItems: 'center', gap: 6, backgroundColor: colors.primary, paddingHorizontal: space.md, paddingVertical: space.sm },
  flashText: { color: '#fff', fontWeight: '700', fontVariant: ['tabular-nums'] },
  name: { fontSize: 17, color: colors.text, marginBottom: space.sm },
  priceRow: { flexDirection: 'row', alignItems: 'center', gap: space.sm, marginBottom: space.xs },
  strike: { color: colors.muted, textDecorationLine: 'line-through' },
  badge: { color: colors.primary, backgroundColor: colors.primarySoft, paddingHorizontal: 4, borderRadius: 2, fontSize: 12 },
  vn: { marginTop: space.sm, color: colors.success, fontWeight: '600' },
  offer: { flexDirection: 'row', alignItems: 'center', gap: space.sm, marginTop: space.sm },
  line: { flexDirection: 'row', alignItems: 'center', minHeight: 48 },
  logo: { width: 48, height: 48, borderRadius: 24, backgroundColor: colors.bg },
  attr: { marginTop: 4, color: colors.text },
  more: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 4, minHeight: 48 },
  review: { borderTopWidth: 1, borderTopColor: colors.border, paddingVertical: space.sm, gap: 2 },
  reviewImg: { width: 56, height: 56, borderRadius: 4, backgroundColor: colors.bg },
  reply: { backgroundColor: colors.bg, padding: space.sm, marginTop: 4, color: colors.text, fontSize: 13 },
  strip: { backgroundColor: colors.surface, paddingVertical: space.md, marginBottom: space.sm },
  bottom: { flexDirection: 'row', alignItems: 'center', gap: space.sm, padding: space.sm, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
  bottomBtn: { flex: 1, minHeight: 48 },
  chatBtn: { width: 56, minHeight: 48, alignItems: 'center', justifyContent: 'center' },
  backdrop: { flex: 1, backgroundColor: 'rgba(0,0,0,0.4)' },
  sheet: { backgroundColor: colors.surface, borderTopLeftRadius: 12, borderTopRightRadius: 12 },
  sheetHead: { flexDirection: 'row', gap: space.md, padding: space.md, borderBottomWidth: 1, borderBottomColor: colors.border, alignItems: 'flex-end' },
  sheetImg: { width: 96, height: 96, borderRadius: 4, backgroundColor: colors.bg },
  options: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm },
  option: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, paddingHorizontal: space.md, minHeight: 44, justifyContent: 'center' },
  optionOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  qtyRow: { flexDirection: 'row', alignItems: 'center', gap: space.md },
  qty: { flexDirection: 'row', alignItems: 'center', borderWidth: 1, borderColor: colors.border, borderRadius: 4 },
  qtyBtn: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  qtyText: { fontSize: 20, color: colors.text },
});
