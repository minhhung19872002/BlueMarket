import { useCallback, useEffect, useRef } from 'react';
import { AppState } from 'react-native';

/**
 * ATTT 2.1 on the phone: no touch for `minutes`, or longer than that in the background, ends the session.
 * `touch` is called from the root view on every touch; `onExpire` runs once per expiry.
 */
export function useIdleTimeout(minutes: number | undefined, active: boolean, onExpire: () => void) {
  const last = useRef(Date.now());
  const limit = (minutes ?? 0) * 60_000;

  const check = useCallback(() => {
    if (active && limit > 0 && Date.now() - last.current > limit) {
      last.current = Date.now();
      onExpire();
    }
  }, [active, limit, onExpire]);

  const touch = useCallback(() => {
    check();
    last.current = Date.now();
  }, [check]);

  useEffect(() => {
    last.current = Date.now();
    if (!active || limit <= 0) return;
    // Back from the background: the time away counts as idle
    const sub = AppState.addEventListener('change', (s) => { if (s === 'active') check(); });
    const timer = setInterval(check, 30_000);
    return () => { sub.remove(); clearInterval(timer); };
  }, [active, limit, check]);

  return touch;
}
