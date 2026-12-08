import * as SecureStore from 'expo-secure-store';

// The refresh token lives in the keychain / keystore; the access token only in memory (15 minutes)
const REFRESH_KEY = 'sh_refresh_token';
const BIOMETRIC_KEY = 'sh_biometric_enabled';

export const session = {
  accessToken: null as string | null,
  getRefresh: () => SecureStore.getItemAsync(REFRESH_KEY),
  setRefresh: (token: string) => SecureStore.setItemAsync(REFRESH_KEY, token),
  clearRefresh: () => SecureStore.deleteItemAsync(REFRESH_KEY),
  biometricEnabled: async () => (await SecureStore.getItemAsync(BIOMETRIC_KEY)) === '1',
  setBiometric: (on: boolean) => (on ? SecureStore.setItemAsync(BIOMETRIC_KEY, '1') : SecureStore.deleteItemAsync(BIOMETRIC_KEY)),
};
