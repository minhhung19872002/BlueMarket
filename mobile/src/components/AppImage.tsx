// Drop-in for expo-image's Image: picks the stored photo width (spec 9, mạng yếu) — 600 px normally, 200 px when the
// user turned on "Tiết kiệm dữ liệu" (M92). Uploaded photos exist as {key}_200/_600/_1200.webp; other URLs are kept.
import type { ComponentProps } from 'react';
import { Image } from 'expo-image';
import { useAppSettings } from '@/features/account/settings';

const SIZED = /_(200|600|1200)\.webp$/;

export const sizedImage = (url: string, width: 200 | 600 | 1200) => (SIZED.test(url) ? url.replace(SIZED, `_${width}.webp`) : url);

export function AppImage({ source, full, ...rest }: ComponentProps<typeof Image> & { full?: boolean }) {
  const { dataSaver } = useAppSettings();
  const width = dataSaver ? 200 : full ? 1200 : 600;
  const src = typeof source === 'string' ? sizedImage(source, width)
    : source && typeof source === 'object' && !Array.isArray(source) && 'uri' in source && typeof source.uri === 'string'
      ? { ...source, uri: sizedImage(source.uri, width) } : source;
  return <Image source={src} {...rest} />;
}

export { AppImage as Image };
