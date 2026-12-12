export interface PasswordExpiryInfo {
  daysLeft: number;
  shouldWarn: boolean;
}

/**
 * ATTT 1.3c: once the password has no more than SECURITY.PASSWORD_EXPIRY_WARN_DAYS days left (the server decides,
 * shouldWarn) every app asks for a new one; past the end the account is locked until it is changed (1.3đ).
 */
export const passwordExpiryNotice = (expiry: PasswordExpiryInfo | null | undefined): string | null => {
  if (!expiry?.shouldWarn) return null;
  return expiry.daysLeft > 0
    ? `Mật khẩu của bạn sẽ hết hạn sau ${expiry.daysLeft} ngày. Vui lòng đổi mật khẩu.`
    : 'Mật khẩu của bạn hết hạn hôm nay. Vui lòng đổi mật khẩu.';
};
