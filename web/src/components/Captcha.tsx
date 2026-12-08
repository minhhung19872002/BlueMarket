import { useEffect, useRef } from 'react'

/** What the sign-in API returns (as the error's data) once a captcha is required (ATTT 1.4). */
export interface CaptchaChallenge {
  captchaRequired: true
  captchaProvider: 'turnstile' | 'recaptcha' | 'none'
  captchaSiteKey: string | null
}

export const captchaChallengeOf = (data: unknown): CaptchaChallenge | null => {
  const d = data as Partial<CaptchaChallenge> | null
  return d?.captchaRequired && d.captchaSiteKey && d.captchaProvider !== 'none' ? (d as CaptchaChallenge) : null
}

interface WidgetApi {
  render: (el: HTMLElement, options: Record<string, unknown>) => string | number
  remove?: (id: string) => void
  reset?: (id?: string | number) => void
}

const SCRIPTS = {
  turnstile: { src: 'https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit', global: 'turnstile' },
  recaptcha: { src: 'https://www.google.com/recaptcha/api.js?render=explicit&hl=vi', global: 'grecaptcha' },
} as const

const loading: Partial<Record<keyof typeof SCRIPTS, Promise<WidgetApi>>> = {}

const load = (provider: keyof typeof SCRIPTS): Promise<WidgetApi> => {
  const { src, global } = SCRIPTS[provider]
  const ready = () => (window as unknown as Record<string, WidgetApi | undefined>)[global]
  loading[provider] ??= new Promise<WidgetApi>((resolve, reject) => {
    const script = document.createElement('script')
    script.src = src
    script.async = true
    script.onerror = () => {
      delete loading[provider]
      reject(new Error('captcha script'))
    }
    document.head.appendChild(script)
    // Both libraries define their global a moment after the script loads
    const started = Date.now()
    const poll = window.setInterval(() => {
      const api = ready()
      if (api?.render) {
        window.clearInterval(poll)
        resolve(api)
      } else if (Date.now() - started > 15_000) {
        window.clearInterval(poll)
        delete loading[provider]
        reject(new Error('captcha timeout'))
      }
    }, 100)
  })
  return loading[provider]!
}

/** Cloudflare Turnstile or Google reCAPTCHA v2 checkbox; calls onToken with the answer (null when it expires). */
const Captcha = ({ challenge, onToken }: { challenge: CaptchaChallenge; onToken: (token: string | null) => void }) => {
  const box = useRef<HTMLDivElement>(null)
  const callback = useRef(onToken)
  callback.current = onToken

  useEffect(() => {
    if (challenge.captchaProvider === 'none' || !challenge.captchaSiteKey) return
    let id: string | number | undefined
    let api: WidgetApi | undefined
    let cancelled = false
    load(challenge.captchaProvider).then((loaded) => {
      if (cancelled || !box.current) return
      api = loaded
      id = loaded.render(box.current, {
        sitekey: challenge.captchaSiteKey,
        callback: (token: string) => callback.current(token),
        'expired-callback': () => callback.current(null),
        'error-callback': () => callback.current(null),
      })
    }).catch(() => callback.current(null))
    return () => {
      cancelled = true
      if (id !== undefined && api?.remove) api.remove(String(id))
      else if (id !== undefined) api?.reset?.(id)
    }
  }, [challenge.captchaProvider, challenge.captchaSiteKey])

  return <div ref={box} className="captcha-box" data-testid="captcha" style={{ minHeight: 65, margin: '8px 0' }} />
}

export default Captcha
