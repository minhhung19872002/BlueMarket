import { ScrollView } from 'react-native';
import { Stack, router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { ErrorView, Loading } from '@/components/ui';
import { contentApi, postsApi } from '@/features/comms/api';
import { MenuRow, SectionTitle } from '@/features/comms/MenuRow';

// M93 (UC54): giới thiệu chương trình, tuyển dụng, chính sách bảo mật — the footer posts (UC19) and the platform's policy pages
export default function AboutScreen() {
  const footer = useQuery({ queryKey: ['posts', 'footer'], queryFn: postsApi.footer, staleTime: 10 * 60_000 });
  const pages = useQuery({ queryKey: ['help', ''], queryFn: () => contentApi.help(''), staleTime: 10 * 60_000 });
  const header = <Stack.Screen options={{ title: 'Giới thiệu' }} />;
  if (footer.isPending && pages.isPending) return <>{header}<Loading /></>;
  if (footer.isError && pages.isError) return <>{header}<ErrorView error={footer.error} onRetry={() => { void footer.refetch(); void pages.refetch(); }} /></>;
  const policies = (pages.data ?? []).filter((p) => p.kind === 'Page');
  return (
    <ScrollView testID="about-screen">
      {header}
      <SectionTitle text="Về Chợ Tết Công đoàn" />
      {(footer.data ?? []).map((p) => (
        <MenuRow key={p.slug} icon="document-text-outline" label={p.title} onPress={() => router.push(`/tin-tuc/${p.slug}` as never)} testID={`about-${p.slug}`} />
      ))}
      <SectionTitle text="Chính sách & quy định" />
      {policies.map((p) => (
        <MenuRow key={p.slug} icon="shield-checkmark-outline" label={p.title} onPress={() => router.push(`/trang/${p.slug}` as never)} testID={`about-${p.slug}`} />
      ))}
      <SectionTitle text="Hỗ trợ" />
      <MenuRow icon="help-circle-outline" label="Trung tâm trợ giúp" onPress={() => router.push('/tro-giup' as never)} testID="about-help" />
      <MenuRow icon="call-outline" label="Liên hệ" onPress={() => router.push('/lien-he' as never)} testID="about-contact" />
      <MenuRow icon="newspaper-outline" label="Tin tức" onPress={() => router.push('/tin-tuc' as never)} testID="about-news" />
    </ScrollView>
  );
}
