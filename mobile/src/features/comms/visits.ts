import AsyncStorage from '@react-native-async-storage/async-storage';
import { randomUUID } from 'expo-crypto';
import { contentApi } from './api';

// UC56 số lượt truy cập: the app counts as a visitor with an anonymous id kept on the phone (like the web's local storage id)
const VISITOR_KEY = 'chotet-visitor-id';
let recorded = false;

async function visitorId(): Promise<string> {
  const saved = await AsyncStorage.getItem(VISITOR_KEY);
  if (saved && /^[A-Za-z0-9-]{8,64}$/.test(saved)) return saved;
  // A v4 UUID from the platform's secure random source; the server only needs [A-Za-z0-9-]{8,64}
  const id = randomUUID();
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
