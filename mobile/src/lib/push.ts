import { Platform } from 'react-native';
import * as Device from 'expo-device';
import * as Notifications from 'expo-notifications';
import { auth } from './endpoints';

// Spec 7.5 / 9: the API pushes through FCM (Android) and APNs via FCM (iOS) — register the native device token

Notifications.setNotificationHandler({
  handleNotification: async () => ({ shouldShowBanner: true, shouldShowList: true, shouldPlaySound: true, shouldSetBadge: true }),
});

export async function registerForPush(): Promise<void> {
  try {
    if (!Device.isDevice) return;
    if (Platform.OS === 'android') {
      await Notifications.setNotificationChannelAsync('default', { name: 'Thông báo', importance: Notifications.AndroidImportance.DEFAULT });
    }
    let { status } = await Notifications.getPermissionsAsync();
    if (status !== 'granted') status = (await Notifications.requestPermissionsAsync()).status;
    if (status !== 'granted') return;
    const token = await Notifications.getDevicePushTokenAsync();
    await auth.registerDevice(Platform.OS === 'ios' ? 'ios' : 'android', String(token.data));
  } catch {
    // Push is a convenience: never block the app on it
  }
}

/** The link carried by a tapped notification (e.g. /don-hang/ABC123 or /product/{id}) */
export const linkOf = (n: Notifications.Notification | null | undefined): string | null => {
  const data = n?.request.content.data as { link?: unknown } | undefined;
  return typeof data?.link === 'string' ? data.link : null;
};
