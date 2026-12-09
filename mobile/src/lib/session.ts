import * as SecureStore from 'expo-secure-store';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { dropSessionLeftByPreviousInstall } from './installGuard';

// The refresh token lives in the keychain / keystore; the access token only in memory (15 minutes)
const REFRESH_KEY = 'sh_refresh_token';
const BIOMETRIC_KEY = 'sh_biometric_enabled';
const INSTALL_KEY = 'sh_installed';

export const session = {
  accessToken: null as string | null,
  getRefresh: () => SecureStore.getItemAsync(REFRESH_KEY),
  setRefresh: (token: string) => SecureStore.setItemAsync(REFRESH_KEY, token),
  clearRefresh: () => SecureStore.deleteItemAsync(REFRESH_KEY),
  biometricEnabled: async () => (await SecureStore.getItemAsync(BIOMETRIC_KEY)) === '1',
  setBiometric: (on: boolean) => (on ? SecureStore.setItemAsync(BIOMETRIC_KEY, '1') : SecureStore.deleteItemAsync(BIOMETRIC_KEY)),
  /** The keychain outlives the app on iOS: a fresh install starts signed out (L234) */
  forgetIfReinstalled: () => dropSessionLeftByPreviousInstall(
    { get: () => AsyncStorage.getItem(INSTALL_KEY), set: () => AsyncStorage.setItem(INSTALL_KEY, '1') },
    async () => { await SecureStore.deleteItemAsync(REFRESH_KEY); await SecureStore.deleteItemAsync(BIOMETRIC_KEY); },
  ),
};
