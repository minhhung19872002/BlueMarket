// D9 / Q42: crash reporting is off unless EXPO_PUBLIC_SENTRY_DSN is set at build time (a self-hosted Sentry keeps the data
// in Vietnam). Nothing personal leaves the phone: no IP, no user fields, request bodies and query strings stripped.
import * as Sentry from '@sentry/react-native';
import Constants from 'expo-constants';

const dsn = process.env.EXPO_PUBLIC_SENTRY_DSN;
export const monitoringEnabled = !!dsn;

const PHONE = /(\+?84|0)\d{9,10}/g;
const scrub = (s?: string) => s?.replace(PHONE, '***');

if (dsn) {
  Sentry.init({
    dsn,
    release: `${Constants.expoConfig?.slug}@${Constants.expoConfig?.version}`,
    environment: process.env.EXPO_PUBLIC_ENV ?? (__DEV__ ? 'development' : 'production'),
    sendDefaultPii: false,
    tracesSampleRate: 0,
    beforeSend(event) {
      delete event.user;
      if (event.request) { delete event.request.data; delete event.request.cookies; event.request.url = event.request.url?.split('?')[0]; }
      if (event.message) event.message = scrub(event.message);
      event.exception?.values?.forEach((v) => { v.value = scrub(v.value); });
      return event;
    },
    beforeBreadcrumb(b) {
      if (b.category === 'console') return null;
      if (b.data?.url) b.data.url = String(b.data.url).split('?')[0];
      return b;
    },
  });
}

/** Wraps the root component when monitoring is on (error boundary + native crash handler). */
export const withMonitoring = (C: () => React.JSX.Element) => (dsn ? Sentry.wrap(C) : C);
