import { Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { colors, space } from '@/lib/theme';
import { formatDate } from '@/lib/format';
import { useTranslation } from '@/i18n';
import type { Review } from './api';
import { Stars } from './components';

/** One review: stars, variant, tags, text, photos (tap to zoom), the shop's reply. Product reviews (M32) and the shop's "Đánh giá" tab. */
export function ReviewItem({ r, onPhoto }: { r: Review; onPhoto: (urls: string[], index: number) => void }) {
  const { t } = useTranslation();
  const photos = r.media.filter((m) => m.type === 'Image').map((m) => m.url);
  return (
    <View style={s.review} testID={`review-${r.id}`}>
      <View style={s.who}>
        <View style={s.avatar}><Text style={{ color: '#fff', fontWeight: '700' }}>{r.reviewerName.charAt(0).toUpperCase() || '?'}</Text></View>
        <View style={{ flex: 1 }}>
          <Text style={{ color: colors.text, fontWeight: '600' }}>{r.reviewerName}</Text>
          <Stars value={r.rating} />
        </View>
      </View>
      <Text style={s.meta}>{formatDate(r.createdAt)}{r.variant ? ` · ${t('discovery.review.variant', { variant: r.variant })}` : ''}{r.edited ? ` · ${t('discovery.review.edited')}` : ''}</Text>
      {r.tags.length > 0 && <Text style={s.tags}>{r.tags.join(' · ')}</Text>}
      {!!r.content && <Text style={s.content}>{r.content}</Text>}
      {photos.length > 0 && (
        <View style={s.photos}>
          {photos.map((u, i) => (
            <Pressable key={`${i}-${u}`} onPress={() => onPhoto(photos, i)} accessibilityRole="imagebutton" accessibilityLabel={t('discovery.review.zoomPhoto', { n: i + 1 })}>
              <Image source={u} style={s.photo} contentFit="cover" cachePolicy="disk" />
            </Pressable>
          ))}
        </View>
      )}
      {!!r.sellerReply && (
        <View style={s.reply}>
          <Text style={{ fontWeight: '600', color: colors.text }}>{t('discovery.review.shopReply')}</Text>
          <Text style={{ color: colors.text, marginTop: 2 }}>{r.sellerReply}</Text>
        </View>
      )}
    </View>
  );
}

const s = StyleSheet.create({
  review: { backgroundColor: colors.surface, padding: space.md, marginBottom: 1 },
  who: { flexDirection: 'row', alignItems: 'center', gap: space.sm },
  avatar: { width: 36, height: 36, borderRadius: 18, backgroundColor: colors.muted, alignItems: 'center', justifyContent: 'center' },
  tags: { color: colors.success, fontSize: 13, marginTop: 4 },
  content: { color: colors.text, fontSize: 15, lineHeight: 21, marginTop: space.sm },
  photos: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm, marginTop: space.sm },
  photo: { width: 80, height: 80, borderRadius: 4, backgroundColor: colors.bg },
  reply: { backgroundColor: colors.bg, padding: space.sm, borderRadius: 4, marginTop: space.sm },
  meta: { color: colors.muted, fontSize: 12, marginTop: 4 },
});
