import { memo, type ReactElement } from 'react';
import { FlatList, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { router } from 'expo-router';
import { colors, space } from '@/lib/theme';
import { formatNumber, formatPrice } from '@/lib/format';
import type { ProductCard } from '@/lib/types';
import { useTranslation } from '@/i18n';

export const ProductTile = memo(function ProductTile({ p }: { p: ProductCard }) {
  const { t } = useTranslation();
  return (
    <Pressable style={s.tile} onPress={() => router.push(`/product/${p.id}`)} accessibilityLabel={p.name} testID={`product-${p.id}`}>
      {/* Small pictures and a disk cache: light on 3G (spec 9) */}
      <Image source={p.imageUrl} style={s.img} contentFit="cover" cachePolicy="disk" recyclingKey={p.id} transition={150} />
      <View style={s.body}>
        <Text numberOfLines={2} style={s.name}>{p.name}</Text>
        <View style={s.row}>
          <Text style={s.price}>{formatPrice(p.minPrice)}</Text>
          {p.discountPercent > 0 && <Text style={s.badge}>-{p.discountPercent}%</Text>}
        </View>
        <Text style={s.meta} numberOfLines={1}>{t('discovery.common.sold', { n: formatNumber(p.soldCount) })}{p.provinceName ? ` · ${p.provinceName}` : ''}</Text>
      </View>
    </Pressable>
  );
});

export function ProductGrid({ products, header, footer, onEndReached, refreshing, onRefresh, empty }: {
  products: ProductCard[]; header?: ReactElement | null; footer?: ReactElement | null; onEndReached?: () => void;
  refreshing?: boolean; onRefresh?: () => void; empty?: ReactElement | null;
}) {
  return (
    <FlatList
      data={products}
      keyExtractor={(p) => p.id}
      numColumns={2}
      columnWrapperStyle={{ gap: space.sm, paddingHorizontal: space.sm }}
      contentContainerStyle={{ gap: space.sm, paddingBottom: space.xl }}
      renderItem={({ item }) => <ProductTile p={item} />}
      ListHeaderComponent={header ?? undefined}
      ListFooterComponent={footer ?? undefined}
      ListEmptyComponent={empty ?? undefined}
      onEndReached={onEndReached}
      onEndReachedThreshold={0.5}
      refreshing={refreshing}
      onRefresh={onRefresh}
      initialNumToRender={8}
      windowSize={7}
    />
  );
}

const s = StyleSheet.create({
  tile: { flex: 1, backgroundColor: colors.surface, borderRadius: 4, overflow: 'hidden', maxWidth: '50%' },
  img: { width: '100%', aspectRatio: 1, backgroundColor: colors.bg },
  body: { padding: space.sm, gap: 4 },
  name: { fontSize: 13, color: colors.text, minHeight: 34 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  price: { color: colors.primary, fontWeight: '700', fontSize: 15 },
  badge: { color: colors.primary, backgroundColor: colors.primarySoft, fontSize: 11, paddingHorizontal: 4, borderRadius: 2 },
  meta: { color: colors.muted, fontSize: 11 },
});
