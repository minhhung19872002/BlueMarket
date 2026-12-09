import { useState } from 'react';
import { FlatList, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router } from 'expo-router';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { formatDate, formatNumber } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { postsApi, type PostCard, type PostKind } from '@/features/comms/api';
import { useTranslation } from '@/i18n';

// M85 (UC36 Tin tức, UC37 Bài viết nổi bật): featured posts on top, then the list filtered by type and category, with paging
// label = i18n key, translated at render time
const KINDS: { key: PostKind | 'all'; label: string }[] = [
  { key: 'all', label: 'comms.news.kinds.all' },
  { key: 'News', label: 'comms.news.kinds.news' },
  { key: 'ProductArticle', label: 'comms.news.kinds.productArticle' },
];

const postMeta = (p: PostCard) =>
  [p.authorName, p.publishedAt ? formatDate(p.publishedAt) : null].filter(Boolean).join(' · ');

export default function NewsScreen() {
  const { t } = useTranslation();
  const [kind, setKind] = useState<PostKind | 'all'>('all');
  const [draft, setDraft] = useState('');
  const [q, setQ] = useState('');
  const [category, setCategory] = useState<string | null>(null);
  const categories = useQuery({
    queryKey: ['posts', 'categories', kind], queryFn: () => postsApi.categories(kind === 'all' ? undefined : kind), staleTime: 5 * 60_000,
  });
  const featured = useQuery({ queryKey: ['posts', 'featured'], queryFn: () => postsApi.list({ featured: true, pageSize: 6 }), staleTime: 5 * 60_000 });
  const list = useInfiniteQuery({
    queryKey: ['posts', 'list', kind, q, category],
    queryFn: ({ pageParam }) => postsApi.list({
      kind: kind === 'all' ? undefined : kind, q: q || undefined, category: category ?? undefined, page: pageParam, pageSize: 12,
    }),
    initialPageParam: 1,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });

  const highlights = featured.data?.items ?? [];
  const header = (
    <View>
      {highlights.length > 0 && !q && (
        <View style={{ backgroundColor: colors.surface, paddingVertical: space.md }}>
          <Text style={[ui.title, { marginHorizontal: space.md, marginBottom: space.sm }]}>{t('comms.news.featured')}</Text>
          <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm, paddingHorizontal: space.md }}>
            {highlights.map((p) => (
              <Pressable key={p.id} style={s.featured} onPress={() => router.push(`/tin-tuc/${p.slug}` as never)} testID="news-featured" accessibilityRole="link">
                <Image source={p.coverUrl} style={s.featuredImg} contentFit="cover" cachePolicy="disk" />
                <Text numberOfLines={2} style={s.featuredTitle}>{p.title}</Text>
              </Pressable>
            ))}
          </ScrollView>
        </View>
      )}
      <View style={s.search}>
        <TextInput
          value={draft}
          onChangeText={setDraft}
          onSubmitEditing={() => setQ(draft.trim())}
          returnKeyType="search"
          placeholder={t('comms.news.searchPlaceholder')}
          placeholderTextColor={colors.muted}
          style={[ui.input, { flex: 1, minHeight: 48 }]}
          accessibilityLabel={t('comms.news.searchLabel')}
          testID="news-search"
        />
      </View>
      <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={s.chips}>
        {KINDS.map((k) => (
          <Pressable key={k.key} onPress={() => { setKind(k.key); setCategory(null); }} style={[s.chip, kind === k.key && s.chipOn]}
            accessibilityRole="tab" accessibilityState={{ selected: kind === k.key }} testID={`news-kind-${k.key.toLowerCase()}`}>
            <Text style={[s.chipText, kind === k.key && { color: '#fff' }]}>{t(k.label)}</Text>
          </Pressable>
        ))}
      </ScrollView>
      {(categories.data?.length ?? 0) > 0 && (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={[s.chips, { paddingTop: 0 }]}>
          {(categories.data ?? []).map((c) => {
            const on = category === c.name;
            return (
              <Pressable key={c.name} onPress={() => setCategory(on ? null : c.name)} style={[s.chip, on && s.chipOn]}
                accessibilityRole="button" accessibilityState={{ selected: on }} testID="news-category">
                <Text style={[s.chipText, on && { color: '#fff' }]}>{c.name} ({formatNumber(c.count)})</Text>
              </Pressable>
            );
          })}
        </ScrollView>
      )}
    </View>
  );

  return (
    <>
      <Stack.Screen options={{ title: t('comms.news.title') }} />
      <FlatList
        testID="news-list"
        data={list.data?.pages.flatMap((p) => p.items) ?? []}
        keyExtractor={(p) => p.id}
        ListHeaderComponent={header}
        refreshing={list.isRefetching}
        onRefresh={() => {
          void list.refetch();
          void featured.refetch();
        }}
        onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
        onEndReachedThreshold={0.5}
        ListEmptyComponent={list.isPending ? <Loading /> : list.isError ? <ErrorView error={list.error} onRetry={() => void list.refetch()} />
          : <Empty text={q ? t('comms.news.notFound') : t('comms.news.empty')} />}
        ListFooterComponent={list.isFetchingNextPage ? <Loading /> : undefined}
        ItemSeparatorComponent={() => <View style={{ height: 1, backgroundColor: colors.border }} />}
        renderItem={({ item }) => <PostRow p={item} />}
      />
    </>
  );
}

function PostRow({ p }: { p: PostCard }) {
  const { t } = useTranslation();
  return (
    <Pressable style={({ pressed }) => [s.row, pressed && { opacity: 0.85 }]} onPress={() => router.push(`/tin-tuc/${p.slug}` as never)}
      testID="news-item" accessibilityRole="link" accessibilityLabel={p.title}>
      <Image source={p.coverUrl} style={s.thumb} contentFit="cover" cachePolicy="disk" recyclingKey={p.id} />
      <View style={{ flex: 1, gap: 4 }}>
        <Text numberOfLines={3} style={s.rowTitle}>{p.title}</Text>
        <Text style={s.meta} numberOfLines={1}>{postMeta(p)}</Text>
        <Text style={s.meta}>{t('comms.news.stats', { views: formatNumber(p.viewCount), comments: formatNumber(p.commentCount) })}</Text>
      </View>
    </Pressable>
  );
}

const s = StyleSheet.create({
  featured: { width: 220 },
  featuredImg: { width: 220, height: 124, borderRadius: 6, backgroundColor: colors.bg },
  featuredTitle: { marginTop: space.xs, fontSize: 15, fontWeight: '600', color: colors.text },
  search: { flexDirection: 'row', padding: space.md, paddingBottom: 0 },
  chips: { gap: space.sm, padding: space.md },
  chip: { minHeight: 48, paddingHorizontal: space.lg, borderRadius: 24, borderWidth: 1, borderColor: colors.border, backgroundColor: colors.surface, justifyContent: 'center' },
  chipOn: { backgroundColor: colors.primary, borderColor: colors.primary },
  chipText: { color: colors.text, fontSize: 15 },
  row: { flexDirection: 'row', gap: space.md, padding: space.md, backgroundColor: colors.surface },
  thumb: { width: 110, height: 80, borderRadius: 4, backgroundColor: colors.bg },
  rowTitle: { fontSize: 16, fontWeight: '600', color: colors.text },
  meta: { fontSize: 13, color: colors.muted },
});
