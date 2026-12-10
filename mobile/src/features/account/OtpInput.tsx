import { useEffect, useRef, useState, type ComponentRef } from 'react';
import { useSecureScreen } from '@/lib/secureScreen';
import { Pressable, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { colors, space } from '@/lib/theme';
import { useTranslation } from '@/i18n';

/** Digits only, "+84…" / "84…" written as "0…" */
export function normalisePhone(raw: string): string {
  const digits = raw.replace(/\D/g, '');
  return digits.startsWith('84') && digits.length === 11 ? `0${digits.slice(2)}` : digits;
}

/** "0912 345 678" for a 10-digit number; anything else as typed */
export function formatPhone(raw: string | null | undefined): string {
  if (!raw) return '';
  const p = normalisePhone(raw);
  return p.length === 10 ? `${p.slice(0, 4)} ${p.slice(4, 7)} ${p.slice(7)}` : raw;
}

/** "0912 *** 678": only the first 4 and the last 3 digits stay visible */
export function maskPhone(raw: string | null | undefined): string {
  if (!raw) return '';
  const p = normalisePhone(raw);
  if (p.length < 8) return raw.includes('*') ? raw : '***';
  return `${p.slice(0, 4)} *** ${p.slice(-3)}`;
}

export const isPhone = (raw: string) => /^0\d{9}$/.test(normalisePhone(raw));

interface Props {
  value: string;
  onChange: (code: string) => void;
  /** Shown as "Mã đã gửi tới 0912 *** 678"; an already masked value from the server is shown as is */
  phone?: string | null;
  /** Called by "Gửi lại mã"; resolve true when a new code went out (restarts the countdown) */
  onResend?: () => Promise<boolean>;
  /** Seconds before "Gửi lại mã" is allowed (the server's resendAfterSeconds, default 60) */
  resendAfter?: number;
  error?: string | null;
  /** Bumped by the parent when a code was (re)sent from outside, to restart the countdown */
  sentAt?: number;
  autoFocus?: boolean;
  testID?: string;
}

const LENGTH = 6;

/**
 * M07: six digit boxes over one hidden input, so the SMS code fills in by itself
 * (Android autoComplete="sms-otp", iOS textContentType="oneTimeCode"), with a resend countdown.
 */
export function OtpInput({ value, onChange, phone, onResend, resendAfter = 60, error, sentAt, autoFocus = true, testID = 'otp-input' }: Props) {
  // D11: no screenshots while a one-time code is on screen
  useSecureScreen();
  const { t } = useTranslation();
  const input = useRef<ComponentRef<typeof TextInput>>(null);
  const [left, setLeft] = useState(resendAfter);
  const [sending, setSending] = useState(false);

  useEffect(() => { setLeft(resendAfter); }, [resendAfter, sentAt]);
  useEffect(() => {
    if (left <= 0) return;
    const t = setTimeout(() => setLeft((s) => s - 1), 1000);
    return () => clearTimeout(t);
  }, [left]);

  const resend = async () => {
    if (!onResend || left > 0 || sending) return;
    setSending(true);
    try {
      if (await onResend()) { onChange(''); setLeft(resendAfter); }
    } finally { setSending(false); }
  };

  const shownPhone = phone ? (phone.includes('*') ? phone : maskPhone(phone)) : null;

  return (
    <View>
      {shownPhone && <Text style={s.hint}>{t('common.otp.sentTo')}<Text style={{ fontWeight: '700' }}>{shownPhone}</Text></Text>}
      {/* accessible={false}: the real input (and its label) stays reachable by VoiceOver / XCTest instead of being merged into the boxes */}
      <Pressable onPress={() => input.current?.focus()} accessible={false} accessibilityLabel={t('common.otp.boxesLabel')} style={s.row}>
        {Array.from({ length: LENGTH }, (_, i) => {
          const active = i === Math.min(value.length, LENGTH - 1);
          return (
            <View key={i} style={[s.box, active && s.boxActive, !!error && s.boxError]}>
              <Text style={s.digit}>{value[i] ?? ''}</Text>
            </View>
          );
        })}
        <TextInput
          ref={input}
          value={value}
          onChangeText={(t) => onChange(t.replace(/\D/g, '').slice(0, LENGTH))}
          keyboardType="number-pad"
          maxLength={LENGTH}
          autoComplete="sms-otp"
          textContentType="oneTimeCode"
          autoFocus={autoFocus}
          caretHidden
          style={s.hidden}
          testID={testID}
          accessibilityLabel={t('common.otp.inputLabel')}
        />
      </Pressable>
      {!!error && <Text style={s.error} accessibilityLiveRegion="polite">{error}</Text>}
      {onResend && (
        <Pressable onPress={() => void resend()} disabled={left > 0 || sending} style={s.resend} accessibilityRole="button" testID={`${testID}-resend`}>
          <Text style={{ fontSize: 16, color: left > 0 || sending ? colors.muted : colors.primary }}>
            {left > 0 ? t('common.otp.resendIn', { count: left }) : sending ? t('common.actions.sending') : t('common.otp.resend')}
          </Text>
        </Pressable>
      )}
    </View>
  );
}

const s = StyleSheet.create({
  hint: { fontSize: 16, color: colors.text, marginBottom: space.md },
  row: { flexDirection: 'row', justifyContent: 'space-between', gap: space.sm },
  box: { flex: 1, height: 56, borderWidth: 1, borderColor: colors.border, borderRadius: 6, alignItems: 'center', justifyContent: 'center', backgroundColor: colors.surface },
  boxActive: { borderColor: colors.primary, borderWidth: 2 },
  boxError: { borderColor: colors.primary },
  digit: { fontSize: 24, fontWeight: '700', color: colors.text },
  // Kept on screen (not display:none) so the keyboard and the SMS autofill still target it
  hidden: { position: 'absolute', width: '100%', height: '100%', opacity: 0.02, color: 'transparent' },
  error: { color: colors.primary, marginTop: space.sm, fontSize: 15 },
  resend: { minHeight: 48, justifyContent: 'center', alignSelf: 'flex-start' },
});
