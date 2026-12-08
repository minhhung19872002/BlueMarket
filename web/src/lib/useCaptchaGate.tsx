import { useState } from 'react';
import { ApiError } from '../api/http';
import Captcha, { captchaChallengeOf, type CaptchaChallenge } from '../components/Captcha';

/**
 * 7.2: sending an OTP asks for a captcha once an address has requested several codes. Feed every failed call to
 * absorb(); when the API asks, the widget appears (a fresh one per try — tokens are single-use) and token carries
 * the answer into the next request.
 */
export const useCaptchaGate = () => {
  const [challenge, setChallenge] = useState<CaptchaChallenge | null>(null);
  const [token, setToken] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  const absorb = (err: unknown) => {
    const next = err instanceof ApiError ? captchaChallengeOf(err.data) : null;
    if (!next && !challenge) return;
    setChallenge(next ?? challenge);
    setToken(null);
    setAttempt((n) => n + 1);
  };

  const widget = challenge ? <Captcha key={attempt} challenge={challenge} onToken={setToken} /> : null;
  return { token, absorb, widget };
};
