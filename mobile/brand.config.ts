// SPEC_MOBILE 2: one codebase, several white-label apps. Pick the brand with the BRAND environment variable at build time
// (EAS profile env or `BRAND=... npx expo start`); app.config.ts reads it. Default: chotet-congdoan.

export interface Brand {
  /** Name under the icon */
  name: string;
  /** Expo slug (EAS project) */
  slug: string;
  /** iOS bundle id = Android package */
  appId: string;
  /** Custom URL scheme for deep links: <scheme>://product/{id} */
  scheme: string;
  /** Web host of the buyer site: universal links / app links (https://<webHost>/san-pham/{id}) */
  webHost: string;
  primaryColor: string;
}

export const BRANDS: Record<string, Brand> = {
  'chotet-congdoan': {
    name: 'Chợ Tết Công đoàn',
    slug: 'chotet-congdoan',
    appId: 'vn.com.bluestar.chotetcongdoan',
    scheme: 'chotetcongdoan',
    // TODO-CONFIRM: tên miền chính thức của sàn (Q39) — đang dùng tên miền giữ chỗ như eas.json
    webHost: 'chotet-congdoan.example',
    primaryColor: '#C93D19',
  },
};

export function currentBrand(): Brand {
  const key = process.env.BRAND ?? 'chotet-congdoan';
  const brand = BRANDS[key];
  if (!brand) throw new Error(`Unknown BRAND "${key}". Known: ${Object.keys(BRANDS).join(', ')}`);
  return brand;
}
