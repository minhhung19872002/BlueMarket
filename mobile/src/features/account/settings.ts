import { useEffect, useSyncExternalStore } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';
import i18n, { LANGUAGES, type Language } from '@/i18n';

// M92: settings kept on this phone only (not on the server)

export interface AppSettings {
  /** Chế độ tiết kiệm dữ liệu: smaller images, no autoplay video */
  dataSaver: boolean;
  /** Cỡ chữ lớn */
  largeText: boolean;
  /** UI language (Q41 / D7); Vietnamese by default */
  language: Language;
}

const KEY = 'chotet-settings';
// Language: 'vi' unless the build's default (src/i18n) already picked another supported one
const DEFAULTS: AppSettings = { dataSaver: false, largeText: false, language: LANGUAGES.includes(i18n.language as Language) ? (i18n.language as Language) : 'vi' };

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
        const language = LANGUAGES.includes(saved.language as Language) ? (saved.language as Language) : DEFAULTS.language;
        state = { dataSaver: saved.dataSaver === true, largeText: saved.largeText === true, language };
        if (i18n.language !== language) await i18n.changeLanguage(language);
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
    if (patch.language && i18n.language !== patch.language) await i18n.changeLanguage(patch.language);
    emit();
    await AsyncStorage.setItem(KEY, JSON.stringify(state)).catch(() => undefined);
  },
  subscribe: (l: () => void) => { listeners.add(l); return () => { listeners.delete(l); }; },
};

/** The phone's own settings plus a setter; the first use loads them from storage */
export function useAppSettings() {
  useEffect(() => { void load(); }, []);
  const s = useSyncExternalStore(appSettings.subscribe, appSettings.get, appSettings.get);
  return { dataSaver: s.dataSaver, largeText: s.largeText, language: s.language, set: appSettings.set };
}
