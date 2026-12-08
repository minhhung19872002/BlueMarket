import { Stack, useLocalSearchParams } from 'expo-router';
import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { ProductGrid } from '@/components/ProductGrid';
import { Empty, ErrorView, Loading } from '@/components/ui';

// UC28: the products of one category
export default function CategoryProducts() {
  const { slug } = useLocalSearchParams<{ slug: string }>();
  const page = useQuery({ queryKey: ['categories', slug], queryFn: () => catalog.category(slug) });
  const categoryId = page.data?.category.id;
  const list = useInfiniteQuery({
    queryKey: ['category-products', categoryId],
    queryFn: ({ pageParam }) => catalog.search({ categoryId, page: pageParam }),
    initialPageParam: 1,
    enabled: !!categoryId,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  if (page.isError) return <ErrorView error={page.error} onRetry={() => void page.refetch()} />;
  if (page.isPending || list.isPending) return <Loading />;
  if (list.isError) return <ErrorView error={list.error} onRetry={() => void list.refetch()} />;
  return (
    <>
      <Stack.Screen options={{ title: page.data.category.name }} />
      <ProductGrid
        products={list.data.pages.flatMap((p) => p.items)}
        onEndReached={() => list.hasNextPage && !list.isFetchingNextPage && void list.fetchNextPage()}
        empty={<Empty text="Danh mục chưa có sản phẩm." />}
      />
    </>
  );
}
