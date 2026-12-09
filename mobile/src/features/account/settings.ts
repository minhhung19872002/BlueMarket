import { useEffect, useSyncExternalStore } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';

// M92: settings kept on this phone only (not on the server)

export interface AppSettings {
  /** Chế độ tiết kiệm dữ liệu: smaller images, no autoplay video */
  dataSaver: boolean;
  /** Cỡ chữ lớn */
  largeText: boolean;
}

const KEY = 'chotet-settings';
const DEFAULTS: AppSettings = { dataSaver: false, largeText: false };

let state: AppSettings = DEFAULTS;
let loaded: Promise<void> | null = null;
const listeners = new Set<() => void>();
const emit = () => listeners.forEach((l) => l());

function load() {
  loaded ??= (async () => {
    try {
      const raw = await AsyncStorage.getItem(KEY);
      if (raw) {
        const saved = JSON.parse(raw) as Partial<AppSettings>;
        state = { dataSaver: saved.dataSaver === true, largeText: saved.largeText === true };
        emit();
      }
    } catch {
      // Unreadable settings: keep the defaults
    }
  })();
  return loaded;
}

export const appSettings = {
  get: () => state,
  load,
  set: async (patch: Partial<AppSettings>) => {
    state = { ...state, ...patch };
    emit();
    await AsyncStorage.setItem(KEY, JSON.stringify(state)).catch(() => undefined);
  },
  subscribe: (l: () => void) => { listeners.add(l); return () => { listeners.delete(l); }; },
};

/** The phone's own settings plus a setter; the first use loads them from storage */
export function useAppSettings() {
  useEffect(() => { void load(); }, []);
  const s = useSyncExternalStore(appSettings.subscribe, appSettings.get, appSettings.get);
  return { dataSaver: s.dataSaver, largeText: s.largeText, set: appSettings.set };
}
