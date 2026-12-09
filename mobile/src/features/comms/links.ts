import { Linking } from 'react-native';
import { router } from 'expo-router';
import { API_ORIGIN } from '@/lib/config';
import { routeFor } from '@/lib/format';

/** Opens a link: an app screen when there is one (routeFor), otherwise the browser (relative web paths on the site's origin). */
export function openLink(link: string | null | undefined) {
  if (!link) return;
  const to = routeFor(link);
  if (to) {
    router.push(to as never);
    return;
  }
  const url = /^(https?:|tel:|mailto:)/.test(link) ? link : `${API_ORIGIN}${link.startsWith('/') ? '' : '/'}${link}`;
  void Linking.openURL(url).catch(() => undefined);
}
