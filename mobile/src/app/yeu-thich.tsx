import { ActivityIndicator, Alert, Pressable, StyleSheet, View } from 'react-native';
import { Stack, router } from 'expo-router';
import { FlashList } from '@shopify/flash-list';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useInfiniteQuery } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading } from '@/components/ui';
import { discovery, nextPage } from '@/features/discovery/api';
import { Tile } from '@/features/discovery/components';
import { useWishlist } from '@/features/discovery/hooks';
import type { ProductCard } from '@web/types';
import { useTranslation } from '@/i18n';

// M91 / UC50: liked products — open the detail, remove with the heart
export default function WishlistScreen() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const wish = useWishlist();
  const list = useInfiniteQuery({
    queryKey: ['wishlist'],
    queryFn: ({ pageParam }) => discovery.wishlist(pageParam),
    initialPageParam: 1,
    getNextPageParam: nextPage,
    enabled: signedIn,
  });

  if (!signedIn) {
    return (
      <>
        <Stack.Screen options={{ title: t('discovery.wishlist.title') }} />
        <Empty text={t('discovery.wishlist.signInHint')}>
          <Button title={t('discovery.wishlist.signIn')} onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.md, minHeight: 48 }} testID="wishlist-sign-in" />
        </Empty>
      </>
    );
  }

  const products = (list.data?.pages.flatMap((p) => p.items) ?? []).filter((p) => !wish.ready || wish.has(p.id));
  const remove = (p: ProductCard) =>
    Alert.alert(t('discovery.wishlist.unlike'), t('discovery.wishlist.unlikeConfirm', { name: p.name }), [
      { text: t('discovery.wishlist.no'), style: 'cancel' },
      { text: t('discovery.wishlist.unlike'), style: 'destructive', onPress: () => wish.toggle.mutate({ productId: p.id, on: false }) },
    ]);

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('discovery.wishlist.title') }} />
      {list.isPending ? <Loading /> : list.isError && products.length === 0 ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <FlashList
          data={products}
          numColumns={2}
          keyExtractor={(p) => p.id}
          renderItem={({ item }) => (
            <View style={s.cell}>
              <Tile p={item} onLongPress={() => remove(item)} />
              <Pressable onPress={() => remove(item)} style={s.heart} accessibilityRole="button" accessibilityLabel={t('discovery.wishlist.unlikeA11y', { name: item.name })}
                testID={`unlike-${item.id}`}>
                <Ionicons name="heart" size={22} color={colors.primary} />
              </Pressable>
            </View>
          )}
          ListEmptyComponent={
            <Empty text={t('discovery.wishlist.empty')}>
              <Button title={t('discovery.wishlist.explore')} variant="outline" onPress={() => router.push('/')} style={{ marginTop: space.md, minHeight: 48 }} />
            </Empty>
          }
          ListFooterComponent={list.isFetchingNextPage ? <ActivityIndicator color={colors.primary} style={{ margin: space.lg }} /> : null}
          onEndReached={() => { if (list.hasNextPage && !list.isFetchingNextPage) void list.fetchNextPage(); }}
          onEndReachedThreshold={0.6}
          refreshing={list.isRefetching && !list.isFetchingNextPage}
          onRefresh={() => void list.refetch()}
          contentContainerStyle={{ padding: space.xs, paddingBottom: space.xl }}
        />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  cell: { flex: 1, padding: space.xs },
  heart: {
    position: 'absolute', top: space.xs + 4, right: space.xs + 4, width: 48, height: 48, borderRadius: 24,
    backgroundColor: 'rgba(255,255,255,0.9)', alignItems: 'center', justifyContent: 'center',
  },
});
