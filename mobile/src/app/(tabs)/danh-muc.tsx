import { useState } from 'react';
import { FlatList, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { ErrorView, Loading } from '@/components/ui';
import type { CategoryNode } from '@/lib/types';
import { useTranslation } from '@/i18n';

// UC28: industries on the left, their categories as a grid on the right (cached for offline use)
export default function Categories() {
  const { t } = useTranslation();
  const tree = useQuery({ queryKey: ['categories'], queryFn: catalog.categories, staleTime: 3600_000 });
  const [active, setActive] = useState<string | null>(null);
  if (tree.isPending) return <Loading />;
  if (tree.isError) return <ErrorView error={tree.error} onRetry={() => void tree.refetch()} />;
  const roots = tree.data.filter((c) => c.isActive && c.isVisible);
  const current = roots.find((r) => r.id === active) ?? roots[0];
  const children: CategoryNode[] = current?.children.filter((c) => c.isActive && c.isVisible) ?? [];
  return (
    <View style={s.wrap}>
      <FlatList
        style={s.side}
        data={roots}
        keyExtractor={(c) => c.id}
        renderItem={({ item }) => (
          <Pressable style={[s.root, item.id === current?.id && s.rootOn]} onPress={() => setActive(item.id)}>
            <Text style={[s.rootText, item.id === current?.id && { color: colors.primary, fontWeight: '700' }]}>{item.name}</Text>
          </Pressable>
        )}
      />
      <FlatList
        style={s.main}
        data={children}
        numColumns={3}
        keyExtractor={(c) => c.id}
        ListHeaderComponent={current ? (
          <Pressable onPress={() => router.push(`/danh-muc/${current.slug}`)} style={s.all}><Text style={{ color: colors.primary }}>{t('discovery.categories.seeAllOf', { name: current.name })}</Text></Pressable>
        ) : undefined}
        renderItem={({ item }) => (
          <Pressable style={s.child} onPress={() => router.push(`/danh-muc/${item.slug}`)}>
            <Image source={item.iconUrl} style={s.icon} cachePolicy="disk" />
            <Text style={s.childText} numberOfLines={2}>{item.name}</Text>
          </Pressable>
        )}
      />
    </View>
  );
}

const s = StyleSheet.create({
  wrap: { flex: 1, flexDirection: 'row', backgroundColor: colors.bg },
  side: { width: 104, flexGrow: 0, backgroundColor: colors.bg },
  root: { paddingVertical: space.md, paddingHorizontal: space.sm },
  rootOn: { backgroundColor: colors.surface, borderLeftWidth: 3, borderLeftColor: colors.primary },
  rootText: { fontSize: 13, color: colors.text },
  main: { flex: 1, backgroundColor: colors.surface },
  all: { padding: space.md },
  child: { width: '33.33%', alignItems: 'center', padding: space.sm },
  icon: { width: 56, height: 56, borderRadius: 28, backgroundColor: colors.bg },
  childText: { fontSize: 12, textAlign: 'center', marginTop: 4, color: colors.text },
});
