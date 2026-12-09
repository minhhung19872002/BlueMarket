import { Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Ionicons } from '@expo/vector-icons';
import { colors, space } from '@/lib/theme';

type IconName = keyof typeof Ionicons.glyphMap;

// One tappable line of the "Tiện ích" screens (giới thiệu, trợ giúp, liên hệ): icon + text + chevron, 56dp high
export function MenuRow({ icon, label, detail, onPress, testID }: { icon?: IconName; label: string; detail?: string; onPress?: () => void; testID?: string }) {
  return (
    <Pressable
      onPress={onPress}
      disabled={!onPress}
      style={({ pressed }) => [s.row, pressed && { backgroundColor: colors.bg }]}
      accessibilityRole={onPress ? 'button' : 'text'}
      accessibilityLabel={detail ? `${label}: ${detail}` : label}
      testID={testID}
    >
      {icon && <Ionicons name={icon} size={22} color={colors.primary} />}
      <View style={{ flex: 1 }}>
        <Text style={s.label}>{label}</Text>
        {detail ? <Text style={s.detail}>{detail}</Text> : null}
      </View>
      {onPress && <Ionicons name="chevron-forward" size={18} color={colors.muted} />}
    </Pressable>
  );
}

export const SectionTitle = ({ text }: { text: string }) => <Text style={s.section}>{text}</Text>;

const s = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', gap: space.md, minHeight: 56, paddingHorizontal: space.md, paddingVertical: space.sm, backgroundColor: colors.surface, borderBottomWidth: 1, borderBottomColor: colors.border },
  label: { fontSize: 16, color: colors.text },
  detail: { fontSize: 14, color: colors.muted, marginTop: 2 },
  section: { fontSize: 14, fontWeight: '700', color: colors.muted, paddingHorizontal: space.md, paddingTop: space.lg, paddingBottom: space.sm, textTransform: 'uppercase' },
});
