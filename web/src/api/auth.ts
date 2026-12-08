import { apiCommand, apiRequest } from './http';
import type { AuthResult } from '../stores/auth';
import type { MembershipInput } from './members';

export type OtpPurpose = 'Register' | 'Login' | 'ResetPassword' | 'Activate';

export interface OtpIssued {
  expiresInSeconds: number;
  resendAfterSeconds: number;
}

export const authApi = {
  // captchaToken: once the API asks for one (CAPTCHA_REQUIRED, spec 7.2)
  sendOtp: (target: string, purpose: OtpPurpose, captchaToken?: string | null) =>
    apiRequest<OtpIssued>('/auth/otp/send', { method: 'POST', body: { target, purpose, captchaToken: captchaToken ?? undefined }, auth: false }),

  verifyOtp: (target: string, purpose: Exclude<OtpPurpose, 'Login'>, code: string) =>
    apiRequest<{ ticket: string }>('/auth/otp/verify', { method: 'POST', body: { target, purpose, code }, auth: false }),

  register: (body: { target: string; ticket: string; password: string; fullName: string; acceptTerms: boolean; member?: MembershipInput }) =>
    apiRequest<AuthResult>('/auth/register', { method: 'POST', body, auth: false }),

  login: (identifier: string, password: string, captchaToken?: string | null) =>
    apiRequest<AuthResult>('/auth/login', { method: 'POST', body: { identifier, password, captchaToken: captchaToken ?? undefined }, auth: false }),

  // UC01 second step: ticket from the first step + the authenticator app code
  loginTwoFactor: (ticket: string, code: string) =>
    apiRequest<AuthResult>('/auth/login-2fa', { method: 'POST', body: { ticket, code }, auth: false }),
  loginWithOtp: (phone: string, code: string) =>
    apiRequest<AuthResult>('/auth/login-otp', { method: 'POST', body: { phone, code }, auth: false }),

  logout: () => apiCommand('/auth/logout', { method: 'POST', body: {}, auth: false }),

  providers: () => apiRequest<{ googleClientId: string | null }>('/auth/providers', { auth: false }),

  google: (idToken: string, acceptTerms: boolean) =>
    apiRequest<AuthResult>('/auth/google', { method: 'POST', body: { idToken, acceptTerms }, auth: false }),

  forgotPassword: (target: string, captchaToken?: string | null) =>
    apiRequest<OtpIssued>('/auth/forgot-password', { method: 'POST', body: { target, captchaToken: captchaToken ?? undefined }, auth: false }),

  resetPassword: (target: string, ticket: string, newPassword: string) =>
    apiCommand('/auth/reset-password', { method: 'POST', body: { target, ticket, newPassword }, auth: false }),
};
