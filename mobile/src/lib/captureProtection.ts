// How a screen that shows a secret (OTP, gift voucher code) is kept out of captures, per platform (D11, L235).
// Android: FLAG_SECURE ('block') — screenshots / recordings come out black, the screen stays accessible.
// iOS: blank the app in the app switcher ('switcher'). The capture block of expo-screen-capture moves the window into a
// secure text field's layer, which also hides the whole screen from VoiceOver and UI automation (XCTest).
export type CaptureProtection = 'block' | 'switcher';

export const captureProtection = (os: string): CaptureProtection => (os === 'ios' ? 'switcher' : 'block');
