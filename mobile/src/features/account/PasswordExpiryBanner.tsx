import { Pressable, StyleSheet } from 'react-native';
import { router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { Text } from '@/components/AppText';
import { api } from '@/lib/api';
import { useAuth } from '@/lib/auth';
import { colors, space } from '@/lib/theme';
import { useTranslation } from '@/i18n';
import { passwordExpiryNotice, type PasswordExpiryInfo } from './passwordExpiry';

/** ATTT 1.3c: a strip asking for a new password while it is about to expire; tapping it opens the change form. */
export default function PasswordExpiryBanner() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const signedIn = status === 'signedIn';
  const me = useQuery({
    queryKey: ['me'],
    queryFn: () => api<{ passwordExpiry?: PasswordExpiryInfo | null }>('/account/me'),
    enabled: signedIn,
  });
  const notice = signedIn ? passwordExpiryNotice(me.data?.passwordExpiry, (key, opts) => t(key, opts ?? {})) : null;
  if (!notice) return null;
  return (
    <Pressable style={s.strip} onPress={() => router.push('/tai-khoan/thong-tin')} accessibilityRole="button"
      accessibilityHint={t('common.passwordExpiry.action')} testID="password-expiry-warning">
      <Ionicons name="key-outline" size={18} color={colors.warning} />
      <Text style={s.text}>{notice}</Text>
      <Text style={s.action}>{t('common.passwordExpiry.action')}</Text>
    </Pressable>
  );
}

const s = StyleSheet.create({
  strip: {
    flexDirection: 'row', alignItems: 'center', gap: space.sm, paddingHorizontal: space.lg, paddingVertical: space.md,
    backgroundColor: '#FFF7E6', borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.warning,
  },
  text: { flex: 1, color: colors.warning },
  action: { color: colors.warning, fontWeight: '600', textDecorationLine: 'underline' },
});
