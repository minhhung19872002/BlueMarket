import { useEffect, useState } from 'react';
import { Keyboard, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { useFeature } from '@/lib/appConfig';
import { ProductResults } from '@/components/ProductResults';
import { styles as ui } from '@/components/ui';
import { discovery } from '@/features/discovery/api';
import { useDebounced, useSearchHistory } from '@/features/discovery/hooks';
import { useTranslation } from '@/i18n';

// M24 / UC29: suggestions while typing (debounced 300 ms), history (server when signed in, phone otherwise), hot keywords;
// M23: results with sort, filters, grid / list, infinite scroll. Accents and typos are handled by the API.
export default function SearchScreen() {
  const { t } = useTranslation();
  const params = useLocalSearchParams<{ q?: string }>();
  const [text, setText] = useState(params.q ?? '');
  const [q, setQ] = useState(params.q ?? '');
  const [editing, setEditing] = useState(!params.q);
  const imageSearch = useFeature('image-search');
  const history = useSearchHistory();
  const typed = useDebounced(text.trim(), 300);
  const suggest = useQuery({ queryKey: ['suggest', typed], queryFn: () => discovery.suggest(typed), enabled: editing && typed.length > 0, staleTime: 60_000 });
  const hot = useQuery({ queryKey: ['hot-keywords'], queryFn: catalog.hotKeywords, staleTime: 10 * 60_000 });

  // A keyword handed over by the home screen counts as a search too
  const { record } = history;
  useEffect(() => {
    if (params.q) void record(params.q);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [params.q]);

  const run = (keyword: string) => {
    const k = keyword.trim();
    if (!k) return;
    setText(k);
    setQ(k);
    setEditing(false);
    Keyboard.dismiss();
    void history.record(k);
  };

  const panel = (
    <ScrollView style={{ flex: 1 }} keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
      {typed.length > 0 && suggest.data ? (
        <View style={s.box}>
          {suggest.data.keywords.map((k) => (
            <Pressable key={k} style={s.line} onPress={() => run(k)} accessibilityRole="button" testID={`suggest-${k}`}>
              <Ionicons name="search" size={18} color={colors.muted} />
              <Text style={s.lineText} numberOfLines={1}>{k}</Text>
            </Pressable>
          ))}
          {suggest.data.shops.map((sh) => (
            <Pressable key={sh.id} style={s.line} onPress={() => router.push(`/shop/${sh.slug}`)} accessibilityRole="button">
              <Image source={sh.logoUrl} style={s.thumb} cachePolicy="disk" />
              <Text style={s.lineText} numberOfLines={1}>{t('discovery.search.shop', { name: sh.name })}</Text>
            </Pressable>
          ))}
          {suggest.data.products.map((p) => (
            <Pressable key={p.id} style={s.line} onPress={() => router.push(`/product/${p.id}`)} accessibilityRole="button">
              <Image source={p.imageUrl} style={s.thumb} cachePolicy="disk" />
              <Text style={s.lineText} numberOfLines={1}>{p.name}</Text>
            </Pressable>
          ))}
          {suggest.data.keywords.length + suggest.data.shops.length + suggest.data.products.length === 0 && (
            <Pressable style={s.line} onPress={() => run(text)}>
              <Ionicons name="search" size={18} color={colors.muted} />
              <Text style={s.lineText}>{t('discovery.search.searchFor', { text: text.trim() })}</Text>
            </Pressable>
          )}
        </View>
      ) : (
        <>
          {history.items.length > 0 && (
            <View style={s.box}>
              <View style={s.head}>
                <Text style={ui.title}>{t('discovery.search.history')}</Text>
                <Pressable onPress={() => void history.remove()} style={s.headBtn} accessibilityRole="button" testID="clear-history">
                  <Text style={{ color: colors.primary }}>{t('discovery.search.clearAll')}</Text>
                </Pressable>
              </View>
              {history.items.map((k) => (
                <View key={k} style={s.line}>
                  <Ionicons name="time-outline" size={18} color={colors.muted} />
                  <Pressable style={{ flex: 1, minHeight: 48, justifyContent: 'center' }} onPress={() => run(k)} accessibilityRole="button" testID={`history-${k}`}>
                    <Text style={s.lineText} numberOfLines={1}>{k}</Text>
                  </Pressable>
                  <Pressable onPress={() => void history.remove(k)} style={s.iconBtn} accessibilityLabel={t('discovery.search.removeHistory', { keyword: k })}>
                    <Ionicons name="close" size={18} color={colors.muted} />
                  </Pressable>
                </View>
              ))}
            </View>
          )}
          {!!hot.data?.length && (
            <View style={s.box}>
              <Text style={[ui.title, { marginBottom: space.sm }]}>{t('discovery.search.hot')}</Text>
              <View style={s.chips}>
                {hot.data.slice(0, 12).map((k) => (
                  <Pressable key={k} style={s.chip} onPress={() => run(k)} accessibilityRole="button" testID={`hot-${k}`}>
                    <Text style={{ color: colors.text }}>{k}</Text>
                  </Pressable>
                ))}
              </View>
            </View>
          )}
        </>
      )}
    </ScrollView>
  );

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: q && !editing ? `"${q}"` : t('discovery.search.title') }} />
      <View style={s.top}>
        <View style={s.inputBox}>
          <Ionicons name="search" size={18} color={colors.muted} />
          <TextInput
            style={s.input} value={text} onChangeText={setText} placeholder={t('discovery.search.placeholder')} returnKeyType="search"
            onFocus={() => setEditing(true)} onSubmitEditing={() => run(text)} autoFocus={!params.q} testID="search-input"
            accessibilityLabel={t('discovery.search.inputA11y')}
          />
          {text.length > 0 && (
            <Pressable onPress={() => { setText(''); setEditing(true); }} style={s.iconBtn} accessibilityLabel={t('discovery.search.clearText')} testID="search-clear">
              <Ionicons name="close-circle" size={20} color={colors.muted} />
            </Pressable>
          )}
          {imageSearch && (
            <Pressable onPress={() => router.push('/tim-kiem-anh')} style={s.iconBtn} accessibilityLabel={t('discovery.search.byImage')} testID="search-by-image">
              <Ionicons name="camera-outline" size={22} color={colors.muted} />
            </Pressable>
          )}
        </View>
        {editing && q.length > 0 && (
          <Pressable onPress={() => { setText(q); setEditing(false); Keyboard.dismiss(); }} style={s.cancel} accessibilityRole="button">
            <Text style={{ color: colors.primary }}>{t('discovery.search.cancel')}</Text>
          </Pressable>
        )}
      </View>
      {editing || !q ? panel : <ProductResults q={q} testID="search-results" />}
    </View>
  );
}

const s = StyleSheet.create({
  top: { flexDirection: 'row', alignItems: 'center', gap: space.sm, padding: space.sm, backgroundColor: colors.surface },
  inputBox: { flex: 1, flexDirection: 'row', alignItems: 'center', gap: space.xs, borderWidth: 1, borderColor: colors.border, borderRadius: 4, paddingLeft: space.sm, minHeight: 48 },
  input: { flex: 1, fontSize: 16, color: colors.text, minHeight: 44 },
  iconBtn: { width: 44, height: 44, alignItems: 'center', justifyContent: 'center' },
  cancel: { minHeight: 48, justifyContent: 'center', paddingHorizontal: space.sm },
  box: { backgroundColor: colors.surface, padding: space.md, marginTop: space.sm },
  head: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between' },
  headBtn: { minHeight: 48, justifyContent: 'center', paddingLeft: space.md },
  line: { flexDirection: 'row', alignItems: 'center', gap: space.sm, minHeight: 48 },
  lineText: { flex: 1, fontSize: 16, color: colors.text },
  thumb: { width: 32, height: 32, borderRadius: 4, backgroundColor: colors.bg },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm },
  chip: { backgroundColor: colors.bg, borderRadius: 20, paddingHorizontal: space.md, minHeight: 40, justifyContent: 'center' },
});
