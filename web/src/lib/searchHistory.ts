import { apiCommand, apiRequest } from '../api/http';

// The viewer's own recent searches. Guests keep them in this browser only; signed-in buyers also keep them on the
// server (UC29) so the web and the app share one history.
const KEY = 'sh:search-history';
const LIMIT = 8;

export const readSearchHistory = (): string[] => {
  try {
    const raw = window.localStorage.getItem(KEY);
    const list: unknown = raw ? JSON.parse(raw) : [];
    return Array.isArray(list) ? list.filter((x): x is string => typeof x === 'string').slice(0, LIMIT) : [];
  } catch {
    return [];
  }
};

/** Puts the keyword first (once, case-insensitively) and keeps the newest few. */
export const pushSearchHistory = (keyword: string, list: string[] = readSearchHistory()): string[] => {
  const k = keyword.trim().replace(/\s+/g, ' ');
  if (!k) return list;
  const next = [k, ...list.filter((x) => x.toLowerCase() !== k.toLowerCase())].slice(0, LIMIT);
  try {
    window.localStorage.setItem(KEY, JSON.stringify(next));
  } catch {
    // storage blocked (private window): the history simply is not kept
  }
  return next;
};

export const clearSearchHistory = (): void => {
  try {
    window.localStorage.removeItem(KEY);
  } catch {
    // nothing kept
  }
};

/** Signed-in only: the server history, after uploading what this browser kept as a guest (oldest first). */
export const syncSearchHistory = async (): Promise<string[]> => {
  const local = readSearchHistory();
  if (local.length > 0) {
    await apiCommand('/account/search-history', { method: 'POST', body: { keywords: [...local].reverse() } });
    clearSearchHistory();
  }
  return apiRequest<string[]>(`/account/search-history?take=${LIMIT}`);
};

export const recordSearch = (keyword: string): void => {
  const k = keyword.trim().replace(/\s+/g, ' ');
  if (k) void apiCommand('/account/search-history', { method: 'POST', body: { keywords: [k.slice(0, 100)] } }).catch(() => undefined);
};

export const clearServerSearchHistory = (): void => {
  void apiCommand('/account/search-history', { method: 'DELETE' }).catch(() => undefined);
};
