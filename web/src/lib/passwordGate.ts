export type PasswordGateReason = 'expired' | 'issued';

interface GateInput {
  mustChangePassword: boolean;
  passwordExpiry?: { expiresAt: string } | null;
}

/**
 * Why the account must change its password before anything else (ATTT 1.3a, 1.3đ-e), or null when it need not:
 * past its expiry date, or a password the system issued (temporary, imported, reset by an administrator).
 */
export const passwordGateReason = (me: GateInput, now = Date.now()): PasswordGateReason | null => {
  if (!me.mustChangePassword) return null;
  const expiresAt = me.passwordExpiry ? Date.parse(me.passwordExpiry.expiresAt) : NaN;
  return Number.isFinite(expiresAt) && expiresAt <= now ? 'expired' : 'issued';
};
