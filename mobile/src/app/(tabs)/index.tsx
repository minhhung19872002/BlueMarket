import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, Text, TextInput, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Image } from 'expo-image';
import { router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { formatPrice } from '@/lib/format';
import { ProductGrid } from '@/components/ProductGrid';
import { ErrorView, Loading, styles as ui } from '@/components/ui';

// UC28–UC30: search bar (text, photo, QR), categories, featured products, suggestions
export default function Home() {
  const [q, setQ] = useState('');
  const featured = useQuery({ queryKey: ['home', 'featured'], queryFn: catalog.featured });
  const top = useQuery({ queryKey: ['home', 'top-categories'], queryFn: catalog.topCategories });
  const hot = useQuery({ queryKey: ['hot-keywords'], queryFn: catalog.hotKeywords });
  const feed = useInfiniteQuery({
    queryKey: ['home', 'recommendations'],
    queryFn: ({ pageParam }) => catalog.recommendations(pageParam),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  const search = (keyword: string) => keyword.trim() && router.push({ pathname: '/tim-kiem', params: { q: keyword.trim() } });

  const header = (
    <View>
      <View style={s.bar}>
        <View style={s.searchBox}>
          <Ionicons name="search" size={18} color={colors.muted} />
          <TextInput
            style={s.input} placeholder="Tìm sản phẩm Tết" value={q} onChangeText={setQ} returnKeyType="search"
            onSubmitEditing={() => search(q)} accessibilityLabel="Tìm kiếm sản phẩm" testID="home-search"
          />
          <Pressable onPress={() => router.push('/tim-kiem-anh')} accessibilityLabel="Tìm bằng hình ảnh" hitSlop={8}>
            <Ionicons name="camera-outline" size={22} color={colors.muted} />
          </Pressable>
        </View>
        <Pressable onPress={() => router.push('/quet-qr')} accessibilityLabel="Quét mã QR sản phẩm" hitSlop={8}>
          <Ionicons name="qr-code-outline" size={24} color="#fff" />
        </Pressable>
      </View>
      {!!hot.data?.length && (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.chips}>
          {hot.data.slice(0, 10).map((k) => (
            <Pressable key={k} style={s.chip} onPress={() => search(k)}><Text style={s.chipText}>{k}</Text></Pressable>
          ))}
        </ScrollView>
      )}
      {!!top.data?.length && (
        <View style={s.section}>
          <Text style={ui.title}>Danh mục nổi bật</Text>
          <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.md, paddingTop: space.sm }}>
            {top.data.map((t) => (
              <Pressable key={t.category.id} style={s.cat} onPress={() => router.push(`/danh-muc/${t.category.slug}`)}>
                <Image source={t.product.imageUrl} style={s.catImg} cachePolicy="disk" />
                <Text numberOfLines={2} style={s.catName}>{t.category.name}</Text>
              </Pressable>
            ))}
          </ScrollView>
        </View>
      )}
      {!!featured.data?.length && (
        <View style={s.section}>
          <Text style={ui.title}>Sản phẩm nổi bật</Text>
          <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm, paddingTop: space.sm }}>
            {featured.data.map((p) => (
              <Pressable key={p.id} style={s.feat} onPress={() => router.push(`/product/${p.id}`)}>
                <Image source={p.imageUrl} style={s.featImg} cachePolicy="disk" />
                <Text numberOfLines={1} style={s.catName}>{p.name}</Text>
                <Text style={ui.price}>{formatPrice(p.minPrice)}</Text>
              </Pressable>
            ))}
          </ScrollView>
        </View>
      )}
      <Text style={[ui.title, { margin: space.md }]}>Gợi ý hôm nay</Text>
    </View>
  );

  return (
    <SafeAreaView style={{ flex: 1, backgroundColor: colors.bg }} edges={['top']}>
      {feed.isPending ? <Loading /> : feed.isError ? <ErrorView error={feed.error} onRetry={() => void feed.refetch()} /> : (
        <ProductGrid
          products={feed.data.pages.flatMap((p) => p.items)}
          header={header}
          onEndReached={() => feed.hasNextPage && !feed.isFetchingNextPage && void feed.fetchNextPage()}
          refreshing={feed.isRefetching}
          onRefresh={() => { void feed.refetch(); void featured.refetch(); void top.refetch(); }}
        />
      )}
    </SafeAreaView>
  );
}

const s = StyleSheet.create({
  bar: { flexDirection: 'row', alignItems: 'center', gap: space.md, backgroundColor: colors.primary, padding: space.md },
  searchBox: { flex: 1, flexDirection: 'row', alignItems: 'center', gap: space.sm, backgroundColor: '#fff', borderRadius: 4, paddingHorizontal: space.sm, minHeight: 40 },
  input: { flex: 1, fontSize: 15, color: colors.text },
  chips: { gap: space.sm, padding: space.sm, backgroundColor: colors.primary },
  chip: { backgroundColor: 'rgba(255,255,255,0.2)', borderRadius: 12, paddingHorizontal: 10, paddingVertical: 4 },
  chipText: { color: '#fff', fontSize: 12 },
  section: { backgroundColor: colors.surface, padding: space.md, marginTop: space.sm },
  cat: { width: 76, alignItems: 'center' },
  catImg: { width: 60, height: 60, borderRadius: 30, backgroundColor: colors.bg },
  catName: { fontSize: 12, color: colors.text, textAlign: 'center', marginTop: 4 },
  feat: { width: 120 },
  featImg: { width: 120, height: 120, borderRadius: 4, backgroundColor: colors.bg },
});
