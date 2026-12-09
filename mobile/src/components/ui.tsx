import type { ReactNode } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View, type PressableProps, type ViewStyle } from 'react-native';
import { Text } from '@/components/AppText';
import { colors, space } from '@/lib/theme';
import { ApiError } from '@/lib/api';
import { t, useTranslation } from '@/i18n';

export function Button({ title, onPress, variant = 'primary', loading, disabled, style, testID }: {
  title: string; onPress: PressableProps['onPress']; variant?: 'primary' | 'outline'; loading?: boolean; disabled?: boolean; style?: ViewStyle; testID?: string;
}) {
  const off = disabled || loading;
  return (
    <Pressable
      accessibilityRole="button"
      testID={testID}
      onPress={onPress}
      disabled={off}
      style={({ pressed }) => [styles.btn, variant === 'outline' ? styles.btnOutline : styles.btnPrimary, off && styles.btnOff, pressed && { opacity: 0.85 }, style]}
    >
      {loading ? <ActivityIndicator color={variant === 'outline' ? colors.primary : '#fff'} />
        : <Text style={[styles.btnText, variant === 'outline' && { color: colors.primary }]}>{title}</Text>}
    </Pressable>
  );
}

export const Loading = () => (
  <View style={styles.center}><ActivityIndicator size="large" color={colors.primary} /></View>
);

// Captcha cancelled or no widget configured (spec 7.2): point to the other ways in
const needsCaptcha = (e: ApiError) => (e.data as { captchaRequired?: boolean } | null)?.captchaRequired === true;

export const errorMessage = (e: unknown) =>
  e instanceof ApiError
    ? needsCaptcha(e)
      ? t('common.errors.captchaRequired')
      : e.message
    : t('common.errors.generic');

export function ErrorView({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  // Subscribes to language changes so the message and button follow the chosen language
  const { t: tr } = useTranslation();
  return (
    <View style={styles.center}>
      <Text style={styles.muted}>{errorMessage(error)}</Text>
      {onRetry && <Button title={tr('common.actions.retry')} variant="outline" onPress={onRetry} style={{ marginTop: space.md }} />}
    </View>
  );
}

export const Empty = ({ text, children }: { text: string; children?: ReactNode }) => (
  <View style={styles.center}>
    <Text style={styles.muted}>{text}</Text>
    {children}
  </View>
);

export const Card = ({ children, style }: { children: ReactNode; style?: ViewStyle }) => <View style={[styles.card, style]}>{children}</View>;

export const styles = StyleSheet.create({
  center: { flex: 1, alignItems: 'center', justifyContent: 'center', padding: space.xl, minHeight: 200 },
  muted: { color: colors.muted, textAlign: 'center' },
  btn: { minHeight: 44, borderRadius: 4, paddingHorizontal: space.lg, alignItems: 'center', justifyContent: 'center' },
  btnPrimary: { backgroundColor: colors.primary },
  btnOutline: { borderWidth: 1, borderColor: colors.primary, backgroundColor: colors.surface },
  btnOff: { opacity: 0.5 },
  btnText: { color: '#fff', fontWeight: '600', fontSize: 15 },
  card: { backgroundColor: colors.surface, padding: space.md, marginBottom: space.sm },
  input: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, paddingHorizontal: space.md, minHeight: 44, backgroundColor: colors.surface, fontSize: 15, color: colors.text },
  label: { color: colors.text, fontWeight: '600', marginBottom: space.xs, marginTop: space.md },
  title: { fontSize: 16, fontWeight: '700', color: colors.text },
  price: { color: colors.primary, fontWeight: '700' },
});
