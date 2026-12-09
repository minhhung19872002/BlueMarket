// D11: block screenshots / screen recording while a screen shows secrets (OTP, gift voucher code).
// Android sets FLAG_SECURE; iOS blanks the app in the switcher and in recordings.
import { useEffect, useId } from 'react';
import * as ScreenCapture from 'expo-screen-capture';

export function useSecureScreen(active = true) {
  const key = useId();
  useEffect(() => {
    if (!active) return;
    void ScreenCapture.preventScreenCaptureAsync(key).catch(() => undefined);
    return () => { void ScreenCapture.allowScreenCaptureAsync(key).catch(() => undefined); };
  }, [active, key]);
}
