// vi-VN money and dates (spec: VND, dd/MM/yyyy, Asia/Ho_Chi_Minh)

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
  return days > 0 ? `còn ${days} ngày ${hours} giờ` : hours > 0 ? `còn ${hours} giờ ${minutes} phút` : `còn ${minutes} phút`;
}

/** The product id in a scanned QR: chotetcongdoan://product/{id} or https://…/san-pham/{id} */
export function productIdFromQr(data: string): string | null {
  const m = /(?:product|san-pham)\/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/i.exec(data.trim());
  return m ? m[1].toLowerCase() : null;
}

/** A notification / banner link of the web site → the app screen showing the same thing */
export function routeFor(link: string | null | undefined): string | null {
  if (!link) return null;
  const path = link.replace(/^https?:\/\/[^/]+/, '').split('?')[0];
  const product = productIdFromQr(path);
  if (product) return `/product/${product}`;
  const order = /^\/don-hang\/([^/]+)$/.exec(path);
  if (order) return `/don-hang/${order[1]}`;
  if (path.startsWith('/don-hang')) return '/don-hang';
  if (path.startsWith('/kho-voucher') || path.startsWith('/tai-khoan/voucher')) return '/kho-voucher';
  return null;
}
