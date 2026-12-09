import { Platform } from 'react-native';
import * as Device from 'expo-device';
import * as Notifications from 'expo-notifications';
import { auth } from './endpoints';
import { t } from '@/i18n';

// The token this phone registered, so sign-out can remove it from the server (SPEC_MOBILE 7)
let registeredToken: string | null = null;
export const pushToken = () => registeredToken;

// Spec 7.5 / 9: the API pushes through FCM (Android) and APNs via FCM (iOS) — register the native device token

Notifications.setNotificationHandler({
  handleNotification: async () => ({ shouldShowBanner: true, shouldShowList: true, shouldPlaySound: true, shouldSetBadge: true }),
});

export async function registerForPush(): Promise<void> {
  try {
    if (!Device.isDevice) return;
    if (Platform.OS === 'android') {
      // SPEC_MOBILE 7: one channel per kind, each can be switched off in the phone's settings
      await Notifications.setNotificationChannelAsync('default', { name: t('common.push.default'), importance: Notifications.AndroidImportance.DEFAULT });
      await Notifications.setNotificationChannelAsync('orders', { name: t('common.push.orders'), importance: Notifications.AndroidImportance.HIGH });
      await Notifications.setNotificationChannelAsync('chat', { name: t('common.push.chat'), importance: Notifications.AndroidImportance.HIGH });
      await Notifications.setNotificationChannelAsync('promotions', { name: t('common.push.promotions'), importance: Notifications.AndroidImportance.LOW });
    }
    let { status } = await Notifications.getPermissionsAsync();
    if (status !== 'granted') status = (await Notifications.requestPermissionsAsync()).status;
    if (status !== 'granted') return;
    const token = await Notifications.getDevicePushTokenAsync();
    await auth.registerDevice(Platform.OS === 'ios' ? 'ios' : 'android', String(token.data));
    registeredToken = String(token.data);
  } catch {
    // Push is a convenience: never block the app on it
  }
}

/** The link carried by a tapped notification (e.g. /don-hang/ABC123 or /product/{id}) */
export const linkOf = (n: Notifications.Notification | null | undefined): string | null => {
  const data = n?.request.content.data as { link?: unknown } | undefined;
  return typeof data?.link === 'string' ? data.link : null;
};
