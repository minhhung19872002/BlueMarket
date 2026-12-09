import { routeFor } from '@/lib/format';

// Incoming deep links and app links (chotetcongdoan://order/…, https://<web host>/san-pham/…) go through the same
// mapping as notifications and banners (SPEC_MOBILE 7); a link without an app screen is left to expo-router.
export function redirectSystemPath({ path }: { path: string; initial: boolean }): string {
  try {
    return routeFor(path) ?? path;
  } catch {
    return path;
  }
}
