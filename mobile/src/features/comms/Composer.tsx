import { useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, TextInput, View } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { colors, space } from '@/lib/theme';
import { useTranslation } from '@/i18n';

// Message box of the shop chat (M81) and the customer service chat (UC55): photo button (optional), text, send
export function Composer({ onSend, onPhoto, onType, disabled, placeholder }: {
  onSend: (text: string) => Promise<boolean> | boolean;
  onPhoto?: () => void;
  onType?: () => void;
  disabled?: boolean;
  placeholder?: string;
}) {
  const { t } = useTranslation();
  const [text, setText] = useState('');
  const [busy, setBusy] = useState(false);
  const submit = async () => {
    const value = text.trim();
    if (!value || busy) return;
    setBusy(true);
    try {
      // The text is cleared at once: a failed message stays in the list with "Gửi lại"
      setText('');
      const ok = await onSend(value);
      if (!ok) setText((cur) => cur || value);
    } finally {
      setBusy(false);
    }
  };
  return (
    <View style={s.bar}>
      {onPhoto && (
        <Pressable onPress={onPhoto} disabled={disabled} style={s.icon} accessibilityRole="button" accessibilityLabel={t('comms.composer.sendPhoto')} testID="chat-photo">
          <Ionicons name="image-outline" size={26} color={disabled ? colors.muted : colors.primary} />
        </Pressable>
      )}
      <TextInput
        value={text}
        onChangeText={(v) => {
          setText(v);
          onType?.();
        }}
        editable={!disabled}
        placeholder={placeholder ?? t('comms.composer.placeholder')}
        placeholderTextColor={colors.muted}
        maxLength={2000}
        multiline
        style={s.input}
        accessibilityLabel={t('comms.composer.inputLabel')}
        testID="chat-input"
      />
      <Pressable
        onPress={() => void submit()}
        disabled={disabled || busy || !text.trim()}
        style={[s.icon, s.send, (disabled || !text.trim()) && { opacity: 0.5 }]}
        accessibilityRole="button"
        accessibilityLabel={t('comms.composer.send')}
        testID="chat-send"
      >
        {busy ? <ActivityIndicator color="#fff" /> : <Ionicons name="send" size={22} color="#fff" />}
      </Pressable>
    </View>
  );
}

const s = StyleSheet.create({
  bar: { flexDirection: 'row', alignItems: 'flex-end', gap: space.sm, padding: space.sm, backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border },
  icon: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center', borderRadius: 24 },
  send: { backgroundColor: colors.primary },
  input: {
    flex: 1, minHeight: 48, maxHeight: 120, borderWidth: 1, borderColor: colors.border, borderRadius: 24, paddingHorizontal: space.lg,
    paddingTop: 12, paddingBottom: 12, fontSize: 16, color: colors.text, backgroundColor: colors.bg,
  },
});
