import { useState } from 'react';
import { Linking, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { useAppConfig, useFeature } from '@/lib/appConfig';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, styles as ui } from '@/components/ui';
import { contentApi, type HelpItem } from '@/features/comms/api';
import { MenuRow, SectionTitle } from '@/features/comms/MenuRow';
import { useTranslation } from '@/i18n';

// M94 (UC55): help center (FAQ search without tones), the guides and policies, hotline, chat with customer service, Zalo OA
// label = i18n key, translated at render time
const GUIDES: { slug: string; label: string }[] = [
  { slug: 'huong-dan-mua-hang', label: 'comms.help.guides.buying' },
  { slug: 'huong-dan-ban-hang', label: 'comms.help.guides.selling' },
  { slug: 'chinh-sach-tra-hang', label: 'comms.help.guides.returns' },
  // Seeded by ContentSeeder (Phase 15 A2); a line hides itself only if the platform unpublishes its page
  { slug: 'chinh-sach-thanh-toan', label: 'comms.help.guides.payment' },
  { slug: 'chinh-sach-bao-hanh', label: 'comms.help.guides.warranty' },
  // UC55 "quyền riêng tư" has its own page (Phase 15); "chính sách bảo mật" stays in Cài đặt and the sign-up consent
  { slug: 'chinh-sach-quyen-rieng-tu', label: 'comms.help.guides.privacy' },
  { slug: 'dieu-khoan-su-dung', label: 'comms.help.guides.terms' },
];

const open = (slug: string) => router.push(`/trang/${slug}` as never);

export default function HelpScreen() {
  const { t } = useTranslation();
  const config = useAppConfig();
  const chatOn = useFeature('chat');
  const [draft, setDraft] = useState('');
  const [q, setQ] = useState('');
  const all = useQuery({ queryKey: ['help', ''], queryFn: () => contentApi.help(''), staleTime: 10 * 60_000 });
  const found = useQuery({ queryKey: ['help', q], queryFn: () => contentApi.help(q), enabled: q.length > 0 });

  const hotline = config.data?.hotline;
  const zalo = config.data?.zaloOaId;
  const items = all.data ?? [];
  const published = new Set(items.map((i) => i.slug));
  const topics = items.filter((i) => i.kind === 'Help').reduce<Record<string, HelpItem[]>>((acc, i) => {
    (acc[i.topic ?? t('comms.help.otherTopic')] ??= []).push(i);
    return acc;
  }, {});

  return (
    <ScrollView testID="help-screen" keyboardShouldPersistTaps="handled">
      <Stack.Screen options={{ title: t('comms.help.title') }} />
      <View style={s.searchBox}>
        <Text style={ui.title}>{t('comms.help.greeting')}</Text>
        <View style={{ flexDirection: 'row', gap: space.sm, marginTop: space.sm }}>
          <TextInput
            value={draft}
            onChangeText={(v) => {
              setDraft(v);
              if (!v.trim()) setQ('');
            }}
            onSubmitEditing={() => setQ(draft.trim())}
            returnKeyType="search"
            placeholder={t('comms.help.searchPlaceholder')}
            placeholderTextColor={colors.muted}
            style={[ui.input, { flex: 1, minHeight: 48 }]}
            accessibilityLabel={t('comms.help.searchLabel')}
            testID="help-search"
          />
          <Button title={t('comms.help.search')} onPress={() => setQ(draft.trim())} style={{ minHeight: 48 }} testID="help-search-submit" />
        </View>
      </View>

      {q ? (
        <>
          <SectionTitle text={t('comms.help.results', { q })} />
          {found.isPending ? <Loading /> : found.isError ? <ErrorView error={found.error} onRetry={() => void found.refetch()} />
            : found.data.length === 0 ? <Text style={[ui.muted, { padding: space.md }]}>{t('comms.help.noResults')}</Text>
              : found.data.map((i) => <MenuRow key={i.slug} icon="help-circle-outline" label={i.title} onPress={() => open(i.slug)} testID="help-result" />)}
        </>
      ) : all.isPending ? <Loading /> : all.isError ? <ErrorView error={all.error} onRetry={() => void all.refetch()} /> : (
        <>
          <SectionTitle text={t('comms.help.guidesSection')} />
          {GUIDES.filter((g) => published.has(g.slug)).map((g) => (
            <MenuRow key={g.slug} icon="book-outline" label={t(g.label)} onPress={() => open(g.slug)} testID={`help-guide-${g.slug}`} />
          ))}
          {Object.entries(topics).map(([topic, list]) => (
            <View key={topic}>
              <SectionTitle text={topic} />
              {list.map((i) => <MenuRow key={i.slug} icon="chatbox-ellipses-outline" label={i.title} onPress={() => open(i.slug)} testID="help-article" />)}
            </View>
          ))}
        </>
      )}

      <SectionTitle text={t('comms.help.contactSection')} />
      <View style={s.actions}>
        {hotline ? (
          <Button title={t('comms.help.hotline', { hotline })} onPress={() => void Linking.openURL(`tel:${hotline.replace(/[^\d+]/g, '')}`)} style={s.action} testID="help-hotline" />
        ) : null}
        {chatOn && <Button title={t('comms.help.chatSupport')} variant="outline" onPress={() => router.push('/cskh' as never)} style={s.action} testID="help-cskh" />}
        {zalo ? (
          <Button title={t('comms.help.zalo')} variant="outline" onPress={() => void Linking.openURL(`https://zalo.me/${encodeURIComponent(zalo)}`)} style={s.action} testID="help-zalo" />
        ) : null}
        <Button title={t('comms.help.contactInfo')} variant="outline" onPress={() => router.push('/lien-he' as never)} style={s.action} testID="help-contact" />
      </View>
    </ScrollView>
  );
}

const s = StyleSheet.create({
  searchBox: { backgroundColor: colors.primarySoft, padding: space.md },
  actions: { padding: space.md, gap: space.sm, paddingBottom: space.xl },
  action: { minHeight: 52 },
});
