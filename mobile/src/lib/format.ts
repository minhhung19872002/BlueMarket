// vi-VN money and dates (spec: VND, dd/MM/yyyy, Asia/Ho_Chi_Minh)
import { t } from '@/i18n';

const money = new Intl.NumberFormat('vi-VN');

export const formatPrice = (v: number) => `${money.format(Math.round(v))}₫`;
export const formatNumber = (v: number) => money.format(v);

const pad = (n: number) => String(n).padStart(2, '0');

/** dd/MM/yyyy HH:mm in Vietnam time, whatever the phone's time zone */
export function formatDateTime(iso: string): string {
  const d = new Date(new Date(iso).getTime() + 7 * 3600_000);
  return `${pad(d.getUTCDate())}/${pad(d.getUTCMonth() + 1)}/${d.getUTCFullYear()} ${pad(d.getUTCHours())}:${pad(d.getUTCMinutes())}`;
}

export const formatDate = (iso: string) => formatDateTime(iso).slice(0, 10);

/** "còn 2 ngày 3 giờ" until the given time; null once passed */
export function timeLeft(iso: string, now = Date.now()): string | null {
  const ms = new Date(iso).getTime() - now;
  if (ms <= 0) return null;
  const days = Math.floor(ms / 86_400_000);
  const hours = Math.floor((ms % 86_400_000) / 3_600_000);
  const minutes = Math.floor((ms % 3_600_000) / 60_000);
  return days > 0 ? t('common.time.daysHours', { days, hours }) : hours > 0 ? t('common.time.hoursMinutes', { hours, minutes }) : t('common.time.minutes', { minutes });
}

/** The product id in a scanned QR: chotetcongdoan://product/{id} or https://…/san-pham/{id} */
export function productIdFromQr(data: string): string | null {
  const m = /(?:product|san-pham)\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/i.exec(data.trim());
  return m ? m[1].toLowerCase() : null;
}

/** The path and query string of a link: a web URL (https://host/…), an app link (chotetcongdoan://product/…) or a path */
export function splitLink(link: string): { path: string; query: string } {
  const s = link.trim();
  const scheme = /^([a-z][a-z0-9+.-]*):\/\/(.*)$/i.exec(s);
  // https://host/path → /path; chotetcongdoan://product/1 → /product/1 (the "host" of an app link is its first segment)
  const rest = scheme ? (/^https?$/i.test(scheme[1]) ? scheme[2].replace(/^[^/?#]*/, '') : `/${scheme[2]}`) : s;
  const noHash = rest.split('#')[0];
  const q = noHash.indexOf('?');
  const raw = q < 0 ? noHash : noHash.slice(0, q);
  return { path: `/${raw.replace(/^\/+/, '')}`.replace(/(.)\/+$/, '$1'), query: q < 0 ? '' : noHash.slice(q + 1) };
}

/**
 * A link of the web site, a notification, a banner, a landing page block, a CMS page or an app deep link → the app
 * screen showing the same thing (SPEC_MOBILE 7). The one mapping for every entry point: tapped push notifications,
 * the notification list, banners, landing pages, CMS links and incoming deep links / app links (app/+native-intent.tsx).
 */
export function routeFor(link: string | null | undefined): string | null {
  if (!link) return null;
  const { path, query } = splitLink(link);
  const one = (re: RegExp) => re.exec(path)?.[1] ?? null;
  // Products: /product/{id} (app link), /san-pham/{id} (web)
  const product = productIdFromQr(path);
  if (product) return `/product/${product}`;
  // Orders: /order/{code} (app link), /don-hang/{code}, the web's /tai-khoan/don-mua/{code}
  const order = one(/^\/(?:order|don-hang|tai-khoan\/don-mua)\/([^/]+)$/);
  if (order) return `/don-hang/${order}`;
  if (/^\/(?:order|don-hang|tai-khoan\/don-mua)(?:\/|$)/.test(path)) return '/don-hang';
  // Vouchers: /voucher/{id} is a gift voucher (phiếu quà tặng) of the wallet; otherwise the wallet itself
  const gift = one(/^\/(?:voucher|phieu-qua-tang)\/([^/]+)$/);
  if (gift) return `/phieu-qua-tang/${gift}`;
  if (/^\/(?:voucher|kho-voucher|tai-khoan\/voucher)(?:\/|$)/.test(path)) return '/kho-voucher';
  // News: /news/{slug} (app link), /tin-tuc/{slug} (web)
  const post = one(/^\/(?:news|tin-tuc)\/([^/]+)$/);
  if (post) return `/tin-tuc/${post}`;
  // Landing pages: /lp/{slug}, the web's older /su-kien/{slug}
  const lp = one(/^\/(?:lp|su-kien)\/([^/]+)$/);
  if (lp) return `/lp/${lp}`;
  // Chat: /chat/{conversationId}; chat notifications link to the web's /chat?c={conversationId}
  const chat = one(/^\/chat\/([^/]+)$/) ?? (path === '/chat' ? /(?:^|&)c=([^&]+)/.exec(query)?.[1] ?? null : null);
  if (chat) return `/chat/${decodeURIComponent(chat)}`;
  // CMS pages: /trang/{slug}; help articles /tro-giup/{slug} are CMS pages too
  const page = one(/^\/(?:trang|tro-giup)\/([^/]+)$/);
  if (page) return `/trang/${page}`;
  const shop = one(/^\/shop\/([^/]+)$/);
  if (shop) return `/shop/${shop}`;
  const exact: Record<string, string> = {
    '/flash-sale': '/flash-sale', '/ma-giam-gia': '/trung-tam-voucher', '/tin-tuc': '/tin-tuc', '/news': '/tin-tuc',
    '/chat': '/chat', '/tro-giup': '/tro-giup', '/yeu-thich': '/yeu-thich', '/tai-khoan/mua-ho': '/mua-ho',
  };
  return exact[path] ?? null;
}

// L256: where the login screen goes once signed in. Back to the screen that asked for it, unless that is another
// account entry form (register / activate / forgot password) or there is none (opened by an app link): then home.
const ENTRY_FORMS = new Set(['dang-nhap', 'tai-khoan/dang-ky', 'tai-khoan/kich-hoat', 'tai-khoan/quen-mat-khau']);
export function afterSignIn(previousRoute: string | undefined): 'back' | 'home' {
  return !previousRoute || ENTRY_FORMS.has(previousRoute) ? 'home' : 'back';
}
