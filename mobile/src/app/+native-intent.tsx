import { routeFor, splitLink } from '@/lib/format';

// Incoming deep links and app links (chotetcongdoan://order/…, https://<web host>/san-pham/…) go through the same
// mapping as notifications and banners (SPEC_MOBILE 7). A link that already names an app screen is left as it is (its
// query string, e.g. don-hang?tab=Processing, is kept), and so is a link without an app screen.
export function redirectSystemPath({ path }: { path: string; initial: boolean }): string {
  try {
    const to = routeFor(path);
    return to && to !== splitLink(path).path ? to : path;
  } catch {
    return path;
  }
}
