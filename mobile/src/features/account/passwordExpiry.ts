export interface PasswordExpiryInfo {
  daysLeft: number;
  shouldWarn: boolean;
}

type Translate = (key: string, opts?: Record<string, unknown>) => string;

/**
 * ATTT 1.3c: once the password has no more than SECURITY.PASSWORD_EXPIRY_WARN_DAYS days left (the server decides,
 * shouldWarn) the app asks for a new one; past the end the account is locked until it is changed (1.3đ).
 */
export const passwordExpiryNotice = (expiry: PasswordExpiryInfo | null | undefined, t: Translate): string | null => {
  if (!expiry?.shouldWarn) return null;
  return expiry.daysLeft > 0
    ? t('common.passwordExpiry.soon', { days: expiry.daysLeft })
    : t('common.passwordExpiry.today');
};
