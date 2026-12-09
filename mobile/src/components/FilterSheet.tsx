import { useEffect, useState } from 'react';
import { Modal, Pressable, ScrollView, StyleSheet, Switch, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { Button, styles as ui } from '@/components/ui';
import { discovery } from '@/features/discovery/api';
import type { FacetValue, SearchFacets } from '@web/types';
import { useTranslation } from '@/i18n';

// M23 bộ lọc: only what GET /api/search/products supports (SearchProductsQuery): minPrice / maxPrice, brands, vietnam,
// minRating, provinces (shop's province), voucher, hasFlashSale (on a running flash sale).

export interface SearchFilters {
  minPrice?: number;
  maxPrice?: number;
  brands?: string[];
  vietnam?: boolean;
  minRating?: number;
  provinces?: string[];
  voucher?: boolean;
  hasFlashSale?: boolean;
}

export const countFilters = (f: SearchFilters) =>
  [f.minPrice !== undefined || f.maxPrice !== undefined, !!f.brands?.length, !!f.vietnam, !!f.minRating, !!f.provinces?.length, !!f.voucher, !!f.hasFlashSale]
    .filter(Boolean).length;

const toNumber = (text: string) => {
  const n = Number.parseInt(text.replace(/\D/g, ''), 10);
  return Number.isFinite(n) ? n : undefined;
};

const toggle = (list: string[] | undefined, v: string) => {
  const l = list ?? [];
  return l.includes(v) ? l.filter((x) => x !== v) : [...l, v];
};

function Chips({ items, selected, onToggle, testID }: { items: FacetValue[]; selected: string[] | undefined; onToggle: (v: string) => void; testID: string }) {
  return (
    <View style={s.chips}>
      {items.map((f) => {
        const on = !!selected?.includes(f.value);
        return (
          <Pressable key={f.value} onPress={() => onToggle(f.value)} style={[s.chip, on && s.chipOn]} accessibilityRole="checkbox"
            accessibilityState={{ checked: on }} testID={`${testID}-${f.value}`}>
            <Text style={{ color: on ? colors.primary : colors.text }}>{f.label}{f.count > 0 ? ` (${f.count})` : ''}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}

/** Bottom-sheet-like filter panel. `facets` (from the current results) give the shop provinces and brands with counts. */
export function FilterSheet({ visible, value, facets, onApply, onClose }: {
  visible: boolean; value: SearchFilters; facets?: SearchFacets | null; onApply: (f: SearchFilters) => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const [draft, setDraft] = useState<SearchFilters>(value);
  const [minText, setMinText] = useState('');
  const [maxText, setMaxText] = useState('');
  useEffect(() => {
    if (!visible) return;
    setDraft(value);
    setMinText(value.minPrice !== undefined ? String(value.minPrice) : '');
    setMaxText(value.maxPrice !== undefined ? String(value.maxPrice) : '');
  }, [visible, value]);

  // Brands of the results first; the platform list when the results carry none
  const facetBrands = facets?.brands ?? [];
  const allBrands = useQuery({ queryKey: ['brands'], queryFn: discovery.brands, enabled: visible && facetBrands.length === 0, staleTime: 30 * 60_000 });
  const brands: FacetValue[] = facetBrands.length > 0 ? facetBrands.slice(0, 20)
    : (allBrands.data ?? []).slice(0, 20).map((b) => ({ value: b.id, label: b.name, count: 0 }));
  const provinces = (facets?.provinces ?? []).slice(0, 20);

  const minPrice = toNumber(minText);
  const maxPrice = toNumber(maxText);
  const priceError = minPrice !== undefined && maxPrice !== undefined && minPrice > maxPrice;

  const apply = () => {
    onApply({ ...draft, minPrice, maxPrice });
    onClose();
  };

  return (
    <Modal visible={visible} animationType="slide" transparent onRequestClose={onClose}>
      <Pressable style={s.backdrop} onPress={onClose} accessibilityLabel={t('discovery.filter.close')} />
      <SafeAreaView edges={['bottom']} style={s.sheet}>
        <View style={s.head}>
          <Text style={ui.title}>{t('discovery.filter.title')}</Text>
          <Pressable onPress={onClose} style={s.close} accessibilityLabel={t('discovery.filter.close')} testID="filter-close">
            <Ionicons name="close" size={24} color={colors.text} />
          </Pressable>
        </View>
        <ScrollView contentContainerStyle={{ padding: space.lg, paddingTop: 0 }} keyboardShouldPersistTaps="handled">
          <Text style={ui.label}>{t('discovery.filter.priceRange')}</Text>
          <View style={s.priceRow}>
            <TextInput style={[ui.input, { flex: 1 }]} keyboardType="number-pad" placeholder={t('discovery.filter.from')} value={minText} onChangeText={setMinText}
              accessibilityLabel={t('discovery.filter.priceFromA11y')} testID="filter-min-price" />
            <Text>—</Text>
            <TextInput style={[ui.input, { flex: 1 }]} keyboardType="number-pad" placeholder={t('discovery.filter.to')} value={maxText} onChangeText={setMaxText}
              accessibilityLabel={t('discovery.filter.priceToA11y')} testID="filter-max-price" />
          </View>
          {priceError && <Text style={{ color: colors.primary, marginTop: 4 }}>{t('discovery.filter.priceError')}</Text>}

          <View style={s.switchRow}>
            <Text style={s.switchLabel}>{t('discovery.filter.vietnam')}</Text>
            <Switch value={!!draft.vietnam} onValueChange={(v) => setDraft((d) => ({ ...d, vietnam: v }))} testID="filter-vietnam"
              trackColor={{ true: colors.primary }} accessibilityLabel={t('discovery.filter.vietnamA11y')} />
          </View>
          <View style={s.switchRow}>
            <Text style={s.switchLabel}>{t('discovery.filter.voucher')}</Text>
            <Switch value={!!draft.voucher} onValueChange={(v) => setDraft((d) => ({ ...d, voucher: v }))} testID="filter-voucher"
              trackColor={{ true: colors.primary }} accessibilityLabel={t('discovery.filter.voucher')} />
          </View>
          <View style={s.switchRow}>
            <Text style={s.switchLabel}>{t('discovery.filter.flashSale')}</Text>
            <Switch value={!!draft.hasFlashSale} onValueChange={(v) => setDraft((d) => ({ ...d, hasFlashSale: v }))} testID="filter-flash-sale"
              trackColor={{ true: colors.primary }} accessibilityLabel={t('discovery.filter.flashSale')} />
          </View>

          <Text style={ui.label}>{t('discovery.filter.rating')}</Text>
          <View style={s.chips}>
            {[5, 4, 3].map((n) => {
              const on = draft.minRating === n;
              return (
                <Pressable key={n} onPress={() => setDraft((d) => ({ ...d, minRating: on ? undefined : n }))} style={[s.chip, on && s.chipOn]}
                  accessibilityRole="radio" accessibilityState={{ selected: on }} testID={`filter-rating-${n}`}>
                  <Text style={{ color: on ? colors.primary : colors.text }}>{n === 5 ? t('discovery.filter.fiveStars') : t('discovery.filter.fromStars', { n })}</Text>
                </Pressable>
              );
            })}
          </View>

          {provinces.length > 0 && (
            <>
              <Text style={ui.label}>{t('discovery.filter.provinces')}</Text>
              <Chips items={provinces} selected={draft.provinces} onToggle={(v) => setDraft((d) => ({ ...d, provinces: toggle(d.provinces, v) }))} testID="filter-province" />
            </>
          )}
          {brands.length > 0 && (
            <>
              <Text style={ui.label}>{t('discovery.filter.brands')}</Text>
              <Chips items={brands} selected={draft.brands} onToggle={(v) => setDraft((d) => ({ ...d, brands: toggle(d.brands, v) }))} testID="filter-brand" />
            </>
          )}
        </ScrollView>
        <View style={s.actions}>
          <Button title={t('discovery.filter.reset')} variant="outline" style={{ flex: 1, minHeight: 48 }} testID="filter-reset"
            onPress={() => { setDraft({}); setMinText(''); setMaxText(''); }} />
          <Button title={t('discovery.filter.apply')} style={{ flex: 1, minHeight: 48 }} onPress={apply} disabled={priceError} testID="filter-apply" />
        </View>
      </SafeAreaView>
    </Modal>
  );
}

const s = StyleSheet.create({
  backdrop: { flex: 1, backgroundColor: 'rgba(0,0,0,0.4)' },
  sheet: { maxHeight: '85%', backgroundColor: colors.surface, borderTopLeftRadius: 12, borderTopRightRadius: 12 },
  head: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', paddingLeft: space.lg, borderBottomWidth: 1, borderBottomColor: colors.border },
  close: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  priceRow: { flexDirection: 'row', alignItems: 'center', gap: space.sm },
  switchRow: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', minHeight: 48, marginTop: space.sm },
  switchLabel: { fontSize: 16, color: colors.text },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm },
  chip: { borderWidth: 1, borderColor: colors.border, borderRadius: 20, paddingHorizontal: space.md, minHeight: 44, justifyContent: 'center' },
  chipOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  actions: { flexDirection: 'row', gap: space.md, padding: space.md, borderTopWidth: 1, borderTopColor: colors.border },
});
