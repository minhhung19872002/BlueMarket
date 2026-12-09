// D11: keep screens that show secrets (OTP, gift voucher code) out of screenshots / recordings / the app switcher.
// Android sets FLAG_SECURE; iOS blanks the app in the switcher (captureProtection.ts explains why not more, L235).
import { useEffect, useId } from 'react';
import { Platform } from 'react-native';
import * as ScreenCapture from 'expo-screen-capture';
import { captureProtection } from './captureProtection';

export function useSecureScreen(active = true) {
  const key = useId();
  useEffect(() => {
    if (!active) return;
    if (captureProtection(Platform.OS) === 'switcher') {
      void ScreenCapture.enableAppSwitcherProtectionAsync().catch(() => undefined);
      return () => { void ScreenCapture.disableAppSwitcherProtectionAsync().catch(() => undefined); };
    }
    void ScreenCapture.preventScreenCaptureAsync(key).catch(() => undefined);
    return () => { void ScreenCapture.allowScreenCaptureAsync(key).catch(() => undefined); };
  }, [active, key]);
}
