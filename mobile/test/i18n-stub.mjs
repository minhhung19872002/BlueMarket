// Stand-in for '@/i18n' under node --test: Vietnamese strings from the locale files, {{name}} interpolation, _one/_other.
import { readFileSync } from 'node:fs';
const load = (g) => JSON.parse(readFileSync(new URL(`../src/i18n/locales/vi/${g}.json`, import.meta.url), 'utf8'));
const vi = { common: load('common'), discovery: load('discovery'), orders: load('orders'), comms: load('comms') };
const get = (key) => key.split('.').reduce((o, k) => (o == null ? undefined : o[k]), vi);
export const t = (key, opts = {}) => {
  let s = get(key);
  if (typeof s !== 'string' && opts.count !== undefined) s = get(`${key}_${opts.count === 1 ? 'one' : 'other'}`);
  if (typeof s !== 'string') return key;
  return s.replace(/\{\{(\w+)\}\}/g, (_, n) => String(opts[n] ?? ''));
};
export default { t };
