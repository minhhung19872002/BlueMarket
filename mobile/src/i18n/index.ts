// Q41 / D7: every user-facing string lives in locales/<lang>.json; Vietnamese is the default and the fallback.
// Keys are grouped by screen / feature ("orders.cart.title"). English is filled in when the programme asks for it.
import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import { getLocales } from 'expo-localization';
// One file per screen group (keys prefixed with the group: "orders.cancel.title")
import viCommon from './locales/vi/common.json';
import viDiscovery from './locales/vi/discovery.json';
import viOrders from './locales/vi/orders.json';
import viComms from './locales/vi/comms.json';
import enCommon from './locales/en/common.json';
import enDiscovery from './locales/en/discovery.json';
import enOrders from './locales/en/orders.json';
import enComms from './locales/en/comms.json';

const vi = { common: viCommon, discovery: viDiscovery, orders: viOrders, comms: viComms };
const en = { common: enCommon, discovery: enDiscovery, orders: enOrders, comms: enComms };

export const LANGUAGES = ['vi', 'en'] as const;
export type Language = (typeof LANGUAGES)[number];

const device = getLocales()[0]?.languageCode;
// Default Vietnamese whatever the phone says: English only when explicitly chosen and translated
const initial: Language = process.env.EXPO_PUBLIC_DEFAULT_LANG === 'en' && device === 'en' ? 'en' : 'vi';

void i18n.use(initReactI18next).init({
  resources: { vi: { translation: vi }, en: { translation: en } },
  lng: initial,
  fallbackLng: 'vi',
  interpolation: { escapeValue: false },
  returnNull: false,
});

export default i18n;
export { useTranslation } from 'react-i18next';
/** For code outside components (alerts, helpers). */
export const t = i18n.t.bind(i18n);
