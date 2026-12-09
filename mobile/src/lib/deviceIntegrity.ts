// D11: warn (once) on a rooted / jailbroken phone — gift vouchers and OTPs are less safe there. Not blocking: the
// check is heuristic and union members on old or modified phones must still be able to buy.
import { Alert } from 'react-native';
import AsyncStorage from '@react-native-async-storage/async-storage';
import * as Device from 'expo-device';

const KEY = 'rooted-warning-shown';

export async function warnIfRooted(): Promise<void> {
  if (__DEV__ || !Device.isDevice) return;
  const rooted = await Device.isRootedExperimentalAsync().catch(() => false);
  if (!rooted || (await AsyncStorage.getItem(KEY))) return;
  await AsyncStorage.setItem(KEY, '1');
  Alert.alert(
    'Thiết bị có thể không an toàn',
    'Điện thoại này đã được root / jailbreak. Ứng dụng khác có thể đọc được mã OTP và phiếu quà tặng của bạn. Hãy cân nhắc dùng thiết bị khác khi thanh toán.',
  );
}
