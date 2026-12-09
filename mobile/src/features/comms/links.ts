import { Linking } from 'react-native';
import { router } from 'expo-router';
import { API_ORIGIN } from '@/lib/config';
import { routeFor } from '@/lib/format';

// Web links (notifications, banners, landing page blocks, CMS) → app screens. Extends routeFor (lib/format.ts) with the
// screens of this feature; TODO: move these mappings into routeFor so push notifications use them too.
export function appRoute(link: string | null | undefined): string | null {
  const base = routeFor(link);
  if (base || !link) return base;
  const path = link.replace(/^https?:\/\/[^/]+/, '').split(/[?#]/)[0].replace(/\/$/, '');
  const m = (re: RegExp) => re.exec(path)?.[1] ?? null;
  const post = m(/^\/(?:tin-tuc|news)\/([^/]+)$/);
  if (post) return `/tin-tuc/${post}`;
  if (path === '/tin-tuc' || path === '/news') return '/tin-tuc';
  const lp = m(/^\/(?:lp|su-kien)\/([^/]+)$/);
  if (lp) return `/lp/${lp}`;
  const chat = m(/^\/chat\/([^/]+)$/);
  if (chat) return `/chat/${chat}`;
  if (path === '/chat') return '/chat';
  const page = m(/^\/(?:trang|tro-giup)\/([^/]+)$/);
  if (page) return `/trang/${page}`;
  if (path === '/tro-giup') return '/tro-giup';
  if (path === '/flash-sale') return '/flash-sale';
  const shop = m(/^\/shop\/([^/]+)$/);
  if (shop) return `/shop/${shop}`;
  if (path.startsWith('/voucher') || path === '/ma-giam-gia') return '/kho-voucher';
  return null;
}

/** Opens a link: an app screen when there is one, otherwise the browser (relative web paths on the site's origin). */
export function openLink(link: string | null | undefined) {
  if (!link) return;
  const to = appRoute(link);
  if (to) {
    router.push(to as never);
    return;
  }
  const url = /^(https?:|tel:|mailto:)/.test(link) ? link : `${API_ORIGIN}${link.startsWith('/') ? '' : '/'}${link}`;
  void Linking.openURL(url).catch(() => undefined);
}
