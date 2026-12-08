import { useCallback, useEffect, useRef, useState } from 'react'

// ATTT cấp độ 2, mục 2.1: after `minutes` without any input the session ends. One minute before, `warning` turns on
// so the screen can ask "Tiếp tục làm việc?". Activity in another tab of the same app counts too (localStorage).
const STORAGE_KEY = 'sh-seller-last-activity'
const WARN_BEFORE_MS = 60_000
const EVENTS = ['mousemove', 'mousedown', 'keydown', 'scroll', 'touchstart', 'wheel'] as const

export function useIdleTimeout(minutes: number | undefined, onTimeout: () => void) {
  const [secondsLeft, setSecondsLeft] = useState<number | null>(null)
  const lastActivity = useRef(Date.now())
  const timedOut = useRef(false)
  const timeoutRef = useRef(onTimeout)
  timeoutRef.current = onTimeout

  const touch = useCallback(() => {
    const now = Date.now()
    // Throttle: a moving mouse would otherwise write storage on every pixel
    if (now - lastActivity.current < 1000) return
    lastActivity.current = now
    try {
      localStorage.setItem(STORAGE_KEY, String(now))
    } catch {
      // storage unavailable (private mode): this tab still tracks itself
    }
  }, [])

  useEffect(() => {
    if (!minutes || minutes <= 0) return
    const limit = minutes * 60_000
    lastActivity.current = Date.now()
    timedOut.current = false
    EVENTS.forEach((e) => window.addEventListener(e, touch, { passive: true }))
    const onStorage = (e: StorageEvent) => {
      if (e.key === STORAGE_KEY && e.newValue) lastActivity.current = Math.max(lastActivity.current, Number(e.newValue))
    }
    window.addEventListener('storage', onStorage)

    const timer = window.setInterval(() => {
      const idle = Date.now() - lastActivity.current
      if (idle >= limit) {
        if (!timedOut.current) {
          timedOut.current = true
          setSecondsLeft(null)
          timeoutRef.current()
        }
        return
      }
      setSecondsLeft(idle >= limit - WARN_BEFORE_MS ? Math.ceil((limit - idle) / 1000) : null)
    }, 1000)

    return () => {
      window.clearInterval(timer)
      EVENTS.forEach((e) => window.removeEventListener(e, touch))
      window.removeEventListener('storage', onStorage)
    }
  }, [minutes, touch])

  const stay = useCallback(() => {
    lastActivity.current = 0
    touch()
    setSecondsLeft(null)
  }, [touch])

  return { warning: secondsLeft !== null, secondsLeft: secondsLeft ?? 0, stay }
}
