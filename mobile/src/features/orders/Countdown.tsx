import { useEffect, useState } from 'react';
import { type TextStyle } from 'react-native';
import { Text } from '@/components/AppText';
import { formatDate, timeLeft } from '@/lib/format';
import { colors } from '@/lib/theme';

const pad = (n: number) => String(n).padStart(2, '0');

/** "HSD dd/MM/yyyy · còn 3 ngày", counting down hh:mm:ss in the last 24 hours (M61, M63) */
export function Countdown({ endAt, style }: { endAt: string; style?: TextStyle }) {
  const end = new Date(endAt).getTime();
  const [now, setNow] = useState(Date.now);
  const soon = end - now < 86_400_000;
  const running = soon && end > now;
  useEffect(() => {
    if (!running) return;
    const t = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(t);
  }, [running]);

  const ms = end - now;
  if (ms <= 0) return <Text style={[{ color: colors.muted }, style]}>Đã hết hạn</Text>;
  if (soon) {
    const sec = Math.floor(ms / 1000);
    return (
      <Text style={[{ color: colors.primary, fontWeight: '600' }, style]}>
        Sắp hết hạn: còn {pad(Math.floor(sec / 3600))}:{pad(Math.floor((sec % 3600) / 60))}:{pad(sec % 60)}
      </Text>
    );
  }
  return <Text style={[{ color: colors.muted }, style]}>HSD {formatDate(endAt)} · {timeLeft(endAt, now)}</Text>;
}
