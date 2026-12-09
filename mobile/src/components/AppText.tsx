// Drop-in for react-native's Text: scales font size / line height by 1.2 when "Cỡ chữ lớn" is on (M92), on top of the
// phone's own font scale.
import type { ComponentProps } from 'react';
import { StyleSheet, Text as RNText } from 'react-native';
import { useAppSettings } from '@/features/account/settings';

const SCALE = 1.2;
const BASE = 14;

export function Text({ style, ...rest }: ComponentProps<typeof RNText>) {
  const { largeText } = useAppSettings();
  if (!largeText) return <RNText style={style} {...rest} />;
  const flat = StyleSheet.flatten(style) ?? {};
  const scaled = { fontSize: (flat.fontSize ?? BASE) * SCALE, ...(flat.lineHeight ? { lineHeight: flat.lineHeight * SCALE } : null) };
  return <RNText style={[style, scaled]} {...rest} />;
}
