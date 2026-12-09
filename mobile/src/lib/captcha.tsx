// D10 / spec 7.2, ATTT 1.4: when the server answers "captcha required" (sign-in after failures, OTP after a network
// asked too many), show Cloudflare Turnstile or reCAPTCHA in a WebView, then retry the call with the token.
import { useEffect, useState } from 'react';
import { Modal, Pressable, View } from 'react-native';
import { Text } from '@/components/AppText';
import { WebView } from 'react-native-webview';
import Constants from 'expo-constants';
import { ApiError } from './api';
import { colors, space } from './theme';
import i18n, { useTranslation } from '@/i18n';

interface Challenge { captchaRequired: true; captchaProvider: string; captchaSiteKey: string | null }

const challengeOf = (e: unknown): Challenge | null => {
  if (!(e instanceof ApiError)) return null;
  const d = e.data as Partial<Challenge> | null;
  return d?.captchaRequired && d.captchaSiteKey && (d.captchaProvider === 'turnstile' || d.captchaProvider === 'recaptcha')
    ? (d as Challenge) : null;
};

type Ask = (c: Challenge) => Promise<string | null>;
let ask: Ask | null = null;

/** Runs call(undefined); on a captcha challenge asks the user, then runs call(token) once more. */
export async function withCaptcha<T>(call: (captchaToken?: string) => Promise<T>): Promise<T> {
  try {
    return await call(undefined);
  } catch (e) {
    const challenge = challengeOf(e);
    if (!challenge || !ask) throw e;
    const token = await ask(challenge);
    if (!token) throw e;
    return call(token);
  }
}

const page = (c: Challenge, lang: string) => {
  const turnstile = c.captchaProvider === 'turnstile';
  const src = turnstile
    ? 'https://challenges.cloudflare.com/turnstile/v0/api.js?onload=go&render=explicit'
    : `https://www.google.com/recaptcha/api.js?onload=go&render=explicit&hl=${lang}`;
  const render = turnstile
    ? `turnstile.render('#w',{sitekey:K,language:'${lang}',callback:send,'expired-callback':()=>send('')})`
    : `grecaptcha.render('w',{sitekey:K,callback:send,'expired-callback':()=>send('')})`;
  return `<!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1">
<style>body{margin:0;display:flex;justify-content:center;padding-top:16px;font-family:sans-serif}</style></head>
<body><div id="w"></div><script>const K=${JSON.stringify(c.captchaSiteKey)};
function send(t){window.ReactNativeWebView.postMessage(t||'')}function go(){${render}}</script>
<script src="${src}" async defer></script></body></html>`;
};

/** Mount once near the root: hosts the captcha sheet used by withCaptcha. */
export function CaptchaHost() {
  const [pending, setPending] = useState<{ c: Challenge; done: (t: string | null) => void } | null>(null);
  const { t: tr } = useTranslation();
  useEffect(() => {
    ask = (c) => new Promise((done) => setPending({ c, done }));
    return () => { ask = null; };
  }, []);
  const finish = (t: string | null) => { pending?.done(t); setPending(null); };
  // The site key only accepts its own hostnames: load the page as if served from the buyer web site
  const host = (Constants.expoConfig?.extra?.webHost as string | undefined) ?? 'localhost';
  return (
    <Modal visible={!!pending} transparent animationType="fade" onRequestClose={() => finish(null)}>
      <View style={{ flex: 1, backgroundColor: 'rgba(0,0,0,0.45)', justifyContent: 'center', padding: space.lg }}>
        <View style={{ backgroundColor: '#fff', borderRadius: 12, padding: space.md }} testID="captcha-sheet">
          <Text style={{ fontSize: 16, fontWeight: '600', color: colors.text }}>{tr('common.captcha.title')}</Text>
          <Text style={{ color: colors.muted, marginTop: 4 }}>{tr('common.captcha.text')}</Text>
          {pending && (
            <WebView style={{ height: 160, marginTop: space.sm }} originWhitelist={['*']}
              source={{ html: page(pending.c, i18n.language), baseUrl: `https://${host}` }}
              onMessage={(ev) => { const t = ev.nativeEvent.data; if (t) finish(t); }} />
          )}
          <Pressable onPress={() => finish(null)} style={{ alignSelf: 'flex-end', padding: space.sm }}>
            <Text style={{ color: colors.primary, fontWeight: '600' }}>{tr('common.actions.cancel')}</Text>
          </Pressable>
        </View>
      </View>
    </Modal>
  );
}
