import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { ProductResults } from '@/components/ProductResults';
import { Empty, ErrorView, Loading } from '@/components/ui';
import { useTranslation } from '@/i18n';

// UC28 / M23: the products of one category — sub-categories, sort bar, filters, grid / list, infinite scroll
export default function CategoryProducts() {
  const { t } = useTranslation();
  const { slug } = useLocalSearchParams<{ slug: string }>();
  const page = useQuery({ queryKey: ['categories', slug], queryFn: () => catalog.category(slug) });
  // Cached (offline) category data still shows; only no data at all is an error
  if (!page.data) return page.isError ? <ErrorView error={page.error} onRetry={() => void page.refetch()} /> : <Loading />;
  const c = page.data;

  const children = c.children.length > 0 ? (
    <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.subs}>
      {c.children.map((k) => (
        <Pressable key={k.id} style={s.sub} onPress={() => router.push(`/danh-muc/${k.slug}`)} accessibilityRole="button" testID={`sub-category-${k.slug}`}>
          <Image source={k.imageUrl} style={s.subImg} cachePolicy="disk" />
          <Text numberOfLines={2} style={s.subName}>{k.name}</Text>
        </Pressable>
      ))}
    </ScrollView>
  ) : null;

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: c.category.name }} />
      {!c.isVisible ? <Empty text={t('discovery.category.updating')} /> : (
        <ProductResults categoryId={c.category.id} header={children} emptyText={t('discovery.category.empty')} testID="category-results" />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  subs: { gap: space.md, padding: space.md, backgroundColor: colors.surface, marginBottom: space.sm },
  sub: { width: 76, alignItems: 'center', minHeight: 48 },
  subImg: { width: 56, height: 56, borderRadius: 28, backgroundColor: colors.bg },
  subName: { fontSize: 12, color: colors.text, textAlign: 'center', marginTop: 4 },
});
