// node --test: resolve the app's '@/…' path alias; '@/i18n' goes to a stub (the real one needs React Native).
import { register } from 'node:module';
register('data:text/javascript,' + encodeURIComponent(`
export async function resolve(spec, ctx, next) {
  if (spec === '@/i18n') return next(new URL('./i18n-stub.mjs', ${JSON.stringify(import.meta.url)}).href, ctx);
  if (spec.startsWith('@/')) return next(new URL('../src/' + spec.slice(2) + '.ts', ${JSON.stringify(import.meta.url)}).href, ctx);
  return next(spec, ctx);
}`));
