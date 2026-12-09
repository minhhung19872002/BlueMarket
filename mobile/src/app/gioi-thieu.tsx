import { ScrollView } from 'react-native';
import { Stack, router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { ErrorView, Loading } from '@/components/ui';
import { contentApi, postsApi } from '@/features/comms/api';
import { MenuRow, SectionTitle } from '@/features/comms/MenuRow';
import { useTranslation } from '@/i18n';

// M93 (UC54): giới thiệu chương trình, tuyển dụng, chính sách bảo mật — the footer posts (UC19) and the platform's policy pages
export default function AboutScreen() {
  const { t } = useTranslation();
  const footer = useQuery({ queryKey: ['posts', 'footer'], queryFn: postsApi.footer, staleTime: 10 * 60_000 });
  const pages = useQuery({ queryKey: ['help', ''], queryFn: () => contentApi.help(''), staleTime: 10 * 60_000 });
  const header = <Stack.Screen options={{ title: t('comms.about.title') }} />;
  if (footer.isPending && pages.isPending) return <>{header}<Loading /></>;
  if (footer.isError && pages.isError) return <>{header}<ErrorView error={footer.error} onRetry={() => { void footer.refetch(); void pages.refetch(); }} /></>;
  const policies = (pages.data ?? []).filter((p) => p.kind === 'Page');
  return (
    <ScrollView testID="about-screen">
      {header}
      <SectionTitle text={t('comms.about.sectionAbout')} />
      {(footer.data ?? []).map((p) => (
        <MenuRow key={p.slug} icon="document-text-outline" label={p.title} onPress={() => router.push(`/tin-tuc/${p.slug}` as never)} testID={`about-${p.slug}`} />
      ))}
      <SectionTitle text={t('comms.about.sectionPolicies')} />
      {policies.map((p) => (
        <MenuRow key={p.slug} icon="shield-checkmark-outline" label={p.title} onPress={() => router.push(`/trang/${p.slug}` as never)} testID={`about-${p.slug}`} />
      ))}
      <SectionTitle text={t('comms.about.sectionSupport')} />
      <MenuRow icon="help-circle-outline" label={t('comms.about.help')} onPress={() => router.push('/tro-giup' as never)} testID="about-help" />
      <MenuRow icon="call-outline" label={t('comms.about.contact')} onPress={() => router.push('/lien-he' as never)} testID="about-contact" />
      <MenuRow icon="newspaper-outline" label={t('comms.about.news')} onPress={() => router.push('/tin-tuc' as never)} testID="about-news" />
    </ScrollView>
  );
}
