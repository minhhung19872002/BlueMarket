import { useState } from 'react';
import { Alert, Pressable, ScrollView, StyleSheet, Switch, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, useLocalSearchParams } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { formatDate, formatDateTime } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { MediaPicker } from '@/features/orders/MediaPicker';
import { REVIEW_CHIPS, reviewsApi, uploadMedia, type PickedMedia, type ReviewableItem } from '@/features/orders/api';
import { useTranslation } from '@/i18n';

const MAX_MEDIA = 6;

// M54 – Đánh giá sản phẩm (UC47): each item of the order — stars, text with quick chips, photos / videos, hide my name
export default function ReviewScreen() {
  const { t } = useTranslation();
  const { code } = useLocalSearchParams<{ code: string }>();
  const items = useQuery({ queryKey: ['reviewable', code], queryFn: () => reviewsApi.reviewable(code) });

  if (items.isPending) return <Loading />;
  if (items.isError) return <ErrorView error={items.error} onRetry={() => void items.refetch()} />;
  return (
    <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ paddingBottom: space.xl }}>
      <Stack.Screen options={{ title: t('orders.review.title') }} />
      {items.data.length === 0 && <Empty text={t('orders.review.none')} />}
      {items.data.map((i) => <ItemReview key={i.orderItemId} code={code} item={i} />)}
    </ScrollView>
  );
}

function ItemReview({ code, item }: { code: string; item: ReviewableItem }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [rating, setRating] = useState(5);
  const [content, setContent] = useState('');
  const [tags, setTags] = useState<string[]>([]);
  const [anonymous, setAnonymous] = useState(false);
  const [media, setMedia] = useState<PickedMedia[]>([]);
  const send = useMutation({
    mutationFn: async () => {
      const ids: string[] = [];
      for (const m of media) ids.push((await uploadMedia('review', m)).id);
      return reviewsApi.write(code, item.orderItemId, { rating, content: content.trim(), tags, anonymous, mediaAssetIds: ids });
    },
    onSuccess: (r) => {
      Alert.alert(t('orders.actions.review'), r.message || t('orders.review.thanks'));
      void queryClient.invalidateQueries({ queryKey: ['reviewable', code] });
      void queryClient.invalidateQueries({ queryKey: ['order', code] });
    },
    onError: (e) => Alert.alert(t('orders.review.failed'), errorMessage(e)),
  });

  const head = (
    <View style={s.head}>
      <Image source={item.imageUrl} style={s.img} cachePolicy="disk" />
      <View style={{ flex: 1 }}>
        <Text numberOfLines={2} style={{ fontWeight: '600' }}>{item.name}</Text>
        {!!item.variant && <Text style={s.small}>{item.variant}</Text>}
      </View>
    </View>
  );

  if (item.review) {
    const r = item.review;
    return (
      <View style={ui.card} testID={`review-done-${item.orderItemId}`}>
        {head}
        <Stars value={r.rating} />
        {r.tags.length > 0 && <Text style={s.small}>{r.tags.join(' · ')}</Text>}
        {!!r.content && <Text style={{ marginTop: space.sm }}>{r.content}</Text>}
        {r.media.length > 0 && (
          <View style={s.media}>
            {r.media.map((m, i) => m.type === 'Image'
              ? <Image key={`${m.url}-${i}`} source={m.url} style={s.thumb} cachePolicy="disk" />
              : <View key={`${m.url}-${i}`} style={[s.thumb, s.video]}><Ionicons name="videocam" size={24} color="#fff" /></View>)}
          </View>
        )}
        <Text style={[s.small, { marginTop: space.sm }]}>{t('orders.review.reviewedAt', { date: formatDateTime(r.createdAt) })}</Text>
      </View>
    );
  }
  if (!item.canReview) {
    return <View style={ui.card}>{head}<Text style={s.small}>{t('orders.review.expired')}</Text></View>;
  }

  return (
    <View style={ui.card} testID={`review-form-${item.orderItemId}`}>
      {head}
      {!!item.deadline && <Text style={s.small}>{t('orders.review.deadline', { date: formatDate(item.deadline) })}</Text>}
      <Stars value={rating} onChange={setRating} />
      <Text style={{ color: colors.primary, marginTop: 2 }}>{t(`orders.review.stars.${rating}`)}</Text>
      <View style={s.chips}>
        {REVIEW_CHIPS.map((c) => {
          const on = tags.includes(c.tag);
          return (
            <Pressable key={c.tag} onPress={() => setTags((prev) => (on ? prev.filter((x) => x !== c.tag) : [...prev, c.tag]))} style={[s.chip, on && s.chipOn]}
              accessibilityRole="checkbox" accessibilityState={{ checked: on }}>
              <Text style={{ color: on ? colors.primary : colors.text }}>{t(c.label)}</Text>
            </Pressable>
          );
        })}
      </View>
      <TextInput style={[ui.input, { minHeight: 88, textAlignVertical: 'top', paddingTop: space.sm, marginTop: space.sm }]} multiline maxLength={1000}
        value={content} onChangeText={setContent} placeholder={t('orders.review.placeholder')} testID={`review-content-${item.orderItemId}`} />
      <MediaPicker value={media} onChange={setMedia} max={MAX_MEDIA} testID={`review-media-${item.orderItemId}`} />
      <View style={s.switch}>
        <Text style={{ flex: 1 }}>{t('orders.review.hideName')}</Text>
        <Switch value={anonymous} onValueChange={setAnonymous} accessibilityLabel={t('orders.review.hideNameA11y')} trackColor={{ true: colors.primary }} />
      </View>
      <Button title={t('orders.review.submit')} onPress={() => send.mutate()} loading={send.isPending} style={{ marginTop: space.md }} testID={`review-submit-${item.orderItemId}`} />
    </View>
  );
}

function Stars({ value, onChange }: { value: number; onChange?: (n: number) => void }) {
  const { t } = useTranslation();
  return (
    <View style={s.stars} accessibilityRole={onChange ? 'adjustable' : undefined} accessibilityLabel={t('orders.review.starsOf5', { count: value })}>
      {[1, 2, 3, 4, 5].map((n) => (
        <Pressable key={n} disabled={!onChange} onPress={() => onChange?.(n)} style={s.star} accessibilityRole="button" accessibilityLabel={t('orders.review.star', { count: n })}>
          <Ionicons name={n <= value ? 'star' : 'star-outline'} size={onChange ? 32 : 18} color="#F5A623" />
        </Pressable>
      ))}
    </View>
  );
}

const s = StyleSheet.create({
  head: { flexDirection: 'row', gap: space.md, marginBottom: space.sm },
  img: { width: 56, height: 56, borderRadius: 4, backgroundColor: colors.bg },
  small: { color: colors.muted, fontSize: 13 },
  stars: { flexDirection: 'row', marginTop: space.sm },
  star: { minWidth: 48, minHeight: 48, alignItems: 'center', justifyContent: 'center' },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm, marginTop: space.sm },
  chip: { minHeight: 40, paddingHorizontal: space.md, justifyContent: 'center', borderRadius: 20, borderWidth: 1, borderColor: colors.border },
  chipOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  media: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm, marginTop: space.sm },
  thumb: { width: 64, height: 64, borderRadius: 4, backgroundColor: colors.bg },
  video: { alignItems: 'center', justifyContent: 'center', backgroundColor: '#555' },
  switch: { flexDirection: 'row', alignItems: 'center', marginTop: space.md, minHeight: 48 },
});
