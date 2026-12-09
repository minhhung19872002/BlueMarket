import { memo, type ReactNode } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { colors, space } from '@/lib/theme';
import { formatDate, formatNumber, formatPrice } from '@/lib/format';
import { styles as ui } from '@/components/ui';
import { useTranslation } from '@/i18n';
import type { ProductCard, ProductSort } from '@web/types';
import { voucherValue, type PublicVoucher } from './api';

/** Thin strip over a screen showing cached data while offline (spec 5) */
export function OfflineStrip() {
  const { t } = useTranslation();
  return (
    <View style={s.offline} accessibilityLiveRegion="polite" testID="offline-strip">
      <Ionicons name="cloud-offline-outline" size={14} color="#fff" />
      <Text style={s.offlineText}>{t('discovery.common.offline')}</Text>
    </View>
  );
}

export function Stars({ value, size = 14 }: { value: number; size?: number }) {
  const { t } = useTranslation();
  return (
    <View style={{ flexDirection: 'row' }} accessibilityLabel={t('discovery.common.stars', { count: value })}>
      {[1, 2, 3, 4, 5].map((n) => (
        <Ionicons key={n} name={value >= n ? 'star' : value >= n - 0.5 ? 'star-half' : 'star-outline'} size={size} color="#F5A623" />
      ))}
    </View>
  );
}

/** Sort options; labels are i18n keys, translated at render time */
export const SORTS: { key: ProductSort; label: string }[] = [
  { key: 'Relevance', label: 'discovery.sort.relevance' },
  { key: 'Newest', label: 'discovery.sort.newest' },
  { key: 'BestSelling', label: 'discovery.sort.bestSelling' },
  { key: 'PriceAsc', label: 'discovery.sort.priceAsc' },
  { key: 'PriceDesc', label: 'discovery.sort.priceDesc' },
];

export function SortBar({ value, onChange, keys }: { value: ProductSort; onChange: (v: ProductSort) => void; keys?: ProductSort[] }) {
  const { t } = useTranslation();
  return (
    <ScrollView horizontal showsHorizontalScrollIndicator={false} style={{ flexGrow: 0 }} contentContainerStyle={s.sorts}>
      {SORTS.filter((o) => !keys || keys.includes(o.key)).map((o) => {
        const on = value === o.key;
        return (
          <Pressable key={o.key} onPress={() => onChange(o.key)} style={[s.sort, on && s.sortOn]} accessibilityRole="button"
            accessibilityState={{ selected: on }} testID={`sort-${o.key.toLowerCase()}`}>
            <Text style={{ color: on ? colors.primary : colors.text, fontWeight: on ? '600' : '400' }}>{t(o.label)}</Text>
          </Pressable>
        );
      })}
    </ScrollView>
  );
}

/** One product as a wide row (list layout of M23) */
export const ProductRow = memo(function ProductRow({ p }: { p: ProductCard }) {
  const { t } = useTranslation();
  return (
    <Pressable style={s.row} onPress={() => router.push(`/product/${p.id}`)} accessibilityLabel={p.name} testID={`product-row-${p.id}`}>
      <Image source={p.imageUrl} style={s.rowImg} contentFit="cover" cachePolicy="disk" recyclingKey={p.id} />
      <View style={{ flex: 1, gap: 4 }}>
        <Text numberOfLines={2} style={{ color: colors.text, fontSize: 15 }}>{p.name}</Text>
        <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
          <Text style={[ui.price, { fontSize: 16 }]}>{formatPrice(p.minPrice)}</Text>
          {p.originalPrice > p.minPrice && <Text style={s.strike}>{formatPrice(p.originalPrice)}</Text>}
          {p.discountPercent > 0 && <Text style={s.badge}>-{p.discountPercent}%</Text>}
        </View>
        <Text style={s.meta} numberOfLines={1}>
          {p.ratingCount > 0 ? `★ ${p.ratingAvg.toFixed(1)} · ` : ''}{t('discovery.common.sold', { n: formatNumber(p.soldCount) })}{p.provinceName ? ` · ${p.provinceName}` : ''}
        </Text>
        <Text style={s.meta} numberOfLines={1}>{p.shopName}</Text>
      </View>
    </Pressable>
  );
});

/** Grid tile filling its cell (ProductTile caps itself at 50% width, which halves it again inside FlashList cells / fixed-width wrappers) */
export const Tile = memo(function Tile({ p, width, onLongPress }: { p: ProductCard; width?: number; onLongPress?: () => void }) {
  const { t } = useTranslation();
  return (
    <Pressable style={[s.tile, width ? { width } : { flex: 1 }]} onPress={() => router.push(`/product/${p.id}`)} onLongPress={onLongPress}
      accessibilityLabel={p.name} testID={`product-${p.id}`}>
      <Image source={p.imageUrl} style={s.tileImg} contentFit="cover" cachePolicy="disk" recyclingKey={p.id} transition={150} />
      <View style={{ padding: space.sm, gap: 4 }}>
        <Text numberOfLines={2} style={s.tileName}>{p.name}</Text>
        <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
          <Text style={[ui.price, { fontSize: 15 }]}>{formatPrice(p.minPrice)}</Text>
          {p.discountPercent > 0 && <Text style={s.badge}>-{p.discountPercent}%</Text>}
        </View>
        <Text style={s.meta} numberOfLines={1}>{t('discovery.common.sold', { n: formatNumber(p.soldCount) })}{p.provinceName ? ` · ${p.provinceName}` : ''}</Text>
      </View>
    </Pressable>
  );
});

/** Horizontal strip of product tiles (related, same shop, featured) */
export function ProductStrip({ products, testID }: { products: ProductCard[]; testID?: string }) {
  return (
    <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm, paddingHorizontal: space.sm }} testID={testID}>
      {products.map((p) => <Tile key={p.id} p={p} width={140} />)}
    </ScrollView>
  );
}

/** A voucher ticket with "Lấy mã" (UC35) */
export function VoucherTicket({ v, onClaim, claiming, width }: { v: PublicVoucher; onClaim: () => void; claiming?: boolean; width?: number }) {
  const { t } = useTranslation();
  const info = v.voucher;
  return (
    <View style={[s.ticket, width ? { width } : null]} testID={`voucher-${info.id}`}>
      <View style={s.ticketLeft}>
        <Ionicons name={info.type === 'FreeShipping' ? 'car-outline' : 'pricetag-outline'} size={22} color={colors.primary} />
      </View>
      <View style={{ flex: 1, padding: space.sm, gap: 2 }}>
        <Text style={{ fontWeight: '700', color: colors.text }} numberOfLines={1}>{voucherValue(info, formatPrice)}</Text>
        <Text style={s.meta} numberOfLines={1}>{info.minOrder > 0 ? t('discovery.voucher.minOrder', { amount: formatPrice(info.minOrder) }) : t('discovery.voucher.anyOrder')}</Text>
        <Text style={s.meta} numberOfLines={1}>{t('discovery.voucher.expiry', { date: formatDate(info.endAt) })}{info.shopName ? ` · ${info.shopName}` : ''}</Text>
      </View>
      <Pressable
        onPress={onClaim} disabled={v.claimed || claiming} style={[s.claim, v.claimed && { backgroundColor: colors.border }]}
        accessibilityRole="button" accessibilityLabel={v.claimed ? t('discovery.voucher.claimedA11y') : t('discovery.voucher.claimA11y', { code: info.code })} testID={`claim-${info.id}`}
      >
        <Text style={{ color: v.claimed ? colors.muted : '#fff', fontWeight: '600' }}>{v.claimed ? t('discovery.voucher.claimed') : t('discovery.voucher.claim')}</Text>
      </Pressable>
    </View>
  );
}

export function SectionHeader({ title, onMore, moreTestID, right }: { title: string; onMore?: () => void; moreTestID?: string; right?: ReactNode }) {
  const { t } = useTranslation();
  return (
    <View style={s.sectionHead}>
      <Text style={ui.title}>{title}</Text>
      {right}
      <View style={{ flex: 1 }} />
      {onMore && (
        <Pressable onPress={onMore} style={s.more} accessibilityRole="button" testID={moreTestID}>
          <Text style={{ color: colors.primary }}>{t('discovery.common.seeAll')}</Text>
          <Ionicons name="chevron-forward" size={16} color={colors.primary} />
        </Pressable>
      )}
    </View>
  );
}

export const s = StyleSheet.create({
  offline: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 6, backgroundColor: colors.warning, paddingVertical: 4 },
  offlineText: { color: '#fff', fontSize: 12 },
  sorts: { gap: space.sm, paddingHorizontal: space.sm, paddingVertical: space.sm, backgroundColor: colors.surface },
  sort: { paddingHorizontal: space.md, minHeight: 40, justifyContent: 'center', borderRadius: 20, borderWidth: 1, borderColor: colors.border },
  sortOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  row: { flexDirection: 'row', gap: space.md, backgroundColor: colors.surface, padding: space.sm, marginHorizontal: space.sm, borderRadius: 4 },
  rowImg: { width: 104, height: 104, borderRadius: 4, backgroundColor: colors.bg },
  tile: { backgroundColor: colors.surface, borderRadius: 4, overflow: 'hidden' },
  tileImg: { width: '100%', aspectRatio: 1, backgroundColor: colors.bg },
  tileName: { fontSize: 13, color: colors.text, minHeight: 34 },
  strike: { color: colors.muted, textDecorationLine: 'line-through', fontSize: 12 },
  badge: { color: colors.primary, backgroundColor: colors.primarySoft, fontSize: 11, paddingHorizontal: 4, borderRadius: 2 },
  meta: { color: colors.muted, fontSize: 12 },
  ticket: { flexDirection: 'row', alignItems: 'center', backgroundColor: colors.surface, borderWidth: 1, borderColor: colors.primarySoft, borderRadius: 6, overflow: 'hidden' },
  ticketLeft: { width: 52, alignSelf: 'stretch', alignItems: 'center', justifyContent: 'center', backgroundColor: colors.primarySoft },
  claim: { backgroundColor: colors.primary, borderRadius: 4, minHeight: 48, minWidth: 72, alignItems: 'center', justifyContent: 'center', marginRight: space.sm, paddingHorizontal: space.sm },
  sectionHead: { flexDirection: 'row', alignItems: 'center', gap: space.sm, marginBottom: space.sm },
  more: { flexDirection: 'row', alignItems: 'center', minHeight: 48, paddingLeft: space.sm },
});
