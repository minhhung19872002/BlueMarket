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

// M94 (UC55): help center (FAQ search without tones), the guides and policies, hotline, chat with customer service, Zalo OA
const GUIDES: { slug: string; label: string }[] = [
  { slug: 'huong-dan-mua-hang', label: 'Hướng dẫn mua hàng' },
  { slug: 'tro-giup-dang-ky-ban-hang', label: 'Hướng dẫn bán hàng' },
  { slug: 'chinh-sach-tra-hang', label: 'Chính sách đổi trả' },
  // TODO-CONFIRM: no seeded page for payment / warranty yet — the lines show once the platform publishes these slugs
  { slug: 'chinh-sach-thanh-toan', label: 'Thanh toán' },
  { slug: 'chinh-sach-bao-hanh', label: 'Bảo hành' },
  { slug: 'chinh-sach-bao-mat', label: 'Quyền riêng tư' },
  { slug: 'dieu-khoan-su-dung', label: 'Điều khoản dịch vụ' },
];

const open = (slug: string) => router.push(`/trang/${slug}` as never);

export default function HelpScreen() {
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
    (acc[i.topic ?? 'Khác'] ??= []).push(i);
    return acc;
  }, {});

  return (
    <ScrollView testID="help-screen" keyboardShouldPersistTaps="handled">
      <Stack.Screen options={{ title: 'Trung tâm trợ giúp' }} />
      <View style={s.searchBox}>
        <Text style={ui.title}>Xin chào, chúng tôi có thể giúp gì cho bạn?</Text>
        <View style={{ flexDirection: 'row', gap: space.sm, marginTop: space.sm }}>
          <TextInput
            value={draft}
            onChangeText={(v) => {
              setDraft(v);
              if (!v.trim()) setQ('');
            }}
            onSubmitEditing={() => setQ(draft.trim())}
            returnKeyType="search"
            placeholder="Nhập câu hỏi, ví dụ: huỷ đơn"
            placeholderTextColor={colors.muted}
            style={[ui.input, { flex: 1, minHeight: 48 }]}
            accessibilityLabel="Tìm câu hỏi"
            testID="help-search"
          />
          <Button title="Tìm" onPress={() => setQ(draft.trim())} style={{ minHeight: 48 }} testID="help-search-submit" />
        </View>
      </View>

      {q ? (
        <>
          <SectionTitle text={`Kết quả cho “${q}”`} />
          {found.isPending ? <Loading /> : found.isError ? <ErrorView error={found.error} onRetry={() => void found.refetch()} />
            : found.data.length === 0 ? <Text style={[ui.muted, { padding: space.md }]}>Không tìm thấy câu trả lời. Hãy gọi hotline hoặc chat với chúng tôi.</Text>
              : found.data.map((i) => <MenuRow key={i.slug} icon="help-circle-outline" label={i.title} onPress={() => open(i.slug)} testID="help-result" />)}
        </>
      ) : all.isPending ? <Loading /> : all.isError ? <ErrorView error={all.error} onRetry={() => void all.refetch()} /> : (
        <>
          <SectionTitle text="Hướng dẫn & chính sách" />
          {GUIDES.filter((g) => published.has(g.slug)).map((g) => (
            <MenuRow key={g.slug} icon="book-outline" label={g.label} onPress={() => open(g.slug)} testID={`help-guide-${g.slug}`} />
          ))}
          {Object.entries(topics).map(([topic, list]) => (
            <View key={topic}>
              <SectionTitle text={topic} />
              {list.map((i) => <MenuRow key={i.slug} icon="chatbox-ellipses-outline" label={i.title} onPress={() => open(i.slug)} testID="help-article" />)}
            </View>
          ))}
        </>
      )}

      <SectionTitle text="Liên hệ hỗ trợ" />
      <View style={s.actions}>
        {hotline ? (
          <Button title={`Gọi hotline ${hotline}`} onPress={() => void Linking.openURL(`tel:${hotline.replace(/[^\d+]/g, '')}`)} style={s.action} testID="help-hotline" />
        ) : null}
        {chatOn && <Button title="Chat với CSKH" variant="outline" onPress={() => router.push('/cskh' as never)} style={s.action} testID="help-cskh" />}
        {zalo ? (
          <Button title="Nhắn Zalo OA" variant="outline" onPress={() => void Linking.openURL(`https://zalo.me/${encodeURIComponent(zalo)}`)} style={s.action} testID="help-zalo" />
        ) : null}
        <Button title="Thông tin liên hệ" variant="outline" onPress={() => router.push('/lien-he' as never)} style={s.action} testID="help-contact" />
      </View>
    </ScrollView>
  );
}

const s = StyleSheet.create({
  searchBox: { backgroundColor: colors.primarySoft, padding: space.md },
  actions: { padding: space.md, gap: space.sm, paddingBottom: space.xl },
  action: { minHeight: 52 },
});
