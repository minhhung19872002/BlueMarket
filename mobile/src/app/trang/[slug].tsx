import { ScrollView, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, useLocalSearchParams } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { ApiError } from '@/lib/api';
import { formatDate } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { HtmlView } from '@/components/HtmlView';
import { contentApi } from '@/features/comms/api';
import { useTranslation } from '@/i18n';

// A static page or help article edited by the platform (GET /api/cms/{slug}): policies, guides — e.g. /trang/chinh-sach-bao-mat
export default function CmsPageScreen() {
  const { t } = useTranslation();
  const { slug } = useLocalSearchParams<{ slug: string }>();
  const page = useQuery({ queryKey: ['cms', slug], queryFn: () => contentApi.page(slug), retry: false, staleTime: 10 * 60_000 });
  const header = <Stack.Screen options={{ title: page.data?.title ?? t('comms.page.defaultTitle') }} />;
  if (page.isPending) return <>{header}<Loading /></>;
  if (page.isError) {
    return (
      <>{header}
        {page.error instanceof ApiError && page.error.status === 404
          ? <Empty text={t('comms.page.notFound')} />
          : <ErrorView error={page.error} onRetry={() => void page.refetch()} />}
      </>
    );
  }
  return (
    <>
      {header}
      <ScrollView testID="cms-page" style={{ backgroundColor: colors.surface }} contentContainerStyle={{ padding: space.md, paddingBottom: space.xl }}>
        <Text style={{ fontSize: 20, fontWeight: '700', color: colors.text }}>{page.data.title}</Text>
        <Text style={[ui.muted, { textAlign: 'left', marginTop: 4 }]}>{t('comms.page.updated', { date: formatDate(page.data.updatedAt) })}</Text>
        <View style={{ marginTop: space.md }}><HtmlView html={page.data.content} fontSize={16} /></View>
      </ScrollView>
    </>
  );
}
