import type { ConfigContext, ExpoConfig } from 'expo/config';
import { currentBrand } from './brand.config.ts';

// app.json holds everything brand-neutral; the brand (name, ids, scheme, colour, linked web host) is applied here.
// Paths of the buyer web site that open in the app when tapped on the phone (SPEC_MOBILE 7)
const LINKED_PATHS = ['/san-pham/', '/shop/', '/tin-tuc/', '/lp/', '/flash-sale', '/ma-giam-gia', '/tai-khoan/don-mua/', '/chat'];

export default ({ config }: ConfigContext): ExpoConfig => {
  const brand = currentBrand();
  // D12: EAS Update only once the publisher's Expo project exists (EAS_PROJECT_ID); otherwise updates stay off
  const projectId = process.env.EAS_PROJECT_ID || config.extra?.eas?.projectId || '';
  return {
    ...config,
    name: brand.name,
    slug: brand.slug,
    scheme: brand.scheme,
    ios: {
      ...config.ios,
      bundleIdentifier: brand.appId,
      associatedDomains: [`applinks:${brand.webHost}`],
      // App Store: API reasons declared for AsyncStorage / file timestamps / boot time / disk space used by RN and Expo modules
      privacyManifests: {
        NSPrivacyAccessedAPITypes: [
          { NSPrivacyAccessedAPIType: 'NSPrivacyAccessedAPICategoryUserDefaults', NSPrivacyAccessedAPITypeReasons: ['CA92.1'] },
          { NSPrivacyAccessedAPIType: 'NSPrivacyAccessedAPICategoryFileTimestamp', NSPrivacyAccessedAPITypeReasons: ['C617.1'] },
          { NSPrivacyAccessedAPIType: 'NSPrivacyAccessedAPICategorySystemBootTime', NSPrivacyAccessedAPITypeReasons: ['35F9.1'] },
          { NSPrivacyAccessedAPIType: 'NSPrivacyAccessedAPICategoryDiskSpace', NSPrivacyAccessedAPITypeReasons: ['E174.1'] },
        ],
      },
    },
    android: {
      ...config.android,
      package: brand.appId,
      adaptiveIcon: { ...config.android?.adaptiveIcon, backgroundColor: brand.primaryColor },
      intentFilters: [
        { action: 'VIEW', category: ['BROWSABLE', 'DEFAULT'], data: [{ scheme: brand.scheme }] },
        // App Links: verified against https://<webHost>/.well-known/assetlinks.json
        {
          action: 'VIEW',
          autoVerify: true,
          category: ['BROWSABLE', 'DEFAULT'],
          data: LINKED_PATHS.map((pathPrefix) => ({ scheme: 'https', host: brand.webHost, pathPrefix })),
        },
      ],
    },
    runtimeVersion: { policy: 'appVersion' },
    updates: projectId
      ? { url: `https://u.expo.dev/${projectId}`, checkAutomatically: 'ON_LOAD', fallbackToCacheTimeout: 0 }
      : { enabled: false },
    plugins: [...(config.plugins ?? []), ['./plugins/withSslPinning.js', { host: brand.webHost }]],
    extra: { ...config.extra, eas: { ...config.extra?.eas, projectId }, brand: process.env.BRAND ?? 'chotet-congdoan', webHost: brand.webHost },
  };
};
