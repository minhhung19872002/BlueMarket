import AsyncStorage from '@react-native-async-storage/async-storage';
import { contentApi } from './api';

// UC56 số lượt truy cập: the app counts as a visitor with an anonymous id kept on the phone (like the web's local storage id)
const VISITOR_KEY = 'chotet-visitor-id';
let recorded = false;

/** A v4-shaped random id (expo-crypto is not installed); the server only needs [A-Za-z0-9-]{8,64}. */
function randomId(): string {
  const hex = (n: number) => Array.from({ length: n }, () => Math.floor(Math.random() * 16).toString(16)).join('');
  return `${hex(8)}-${hex(4)}-4${hex(3)}-${(8 + Math.floor(Math.random() * 4)).toString(16)}${hex(3)}-${hex(12)}`;
}

async function visitorId(): Promise<string> {
  const saved = await AsyncStorage.getItem(VISITOR_KEY);
  if (saved && /^[A-Za-z0-9-]{8,64}$/.test(saved)) return saved;
  const id = randomId();
  await AsyncStorage.setItem(VISITOR_KEY, id);
  return id;
}

/** POST /api/site/visits once per app launch; failures are ignored (retried at the next launch). */
export async function recordAppVisit(): Promise<void> {
  if (recorded) return;
  recorded = true;
  try {
    await contentApi.recordVisit(await visitorId());
  } catch {
    recorded = false;
  }
}
