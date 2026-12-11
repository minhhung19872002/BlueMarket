namespace ShopHub.Infrastructure.Seed;

/// <summary>
/// ATTT 1.3a (Phase 17 item 32): accounts that still sign in with a password the system issued — created by an
/// administrator, or the sample / demo accounts whose generated password was printed by the seed (phones 0900000xxx) —
/// and that never changed it, must change it at the next sign-in. Run once by the migration
/// <c>ForcePasswordChangeForIssuedPasswords</c>; an account whose owner already chose a password is left alone.
/// </summary>
public static class IssuedPasswordBackfill
{
    public const string Sql = """
        UPDATE iam.users SET must_change_password = true
        WHERE NOT must_change_password
          AND password_hash IS NOT NULL
          AND deleted_at IS NULL
          AND (password_changed_at IS NULL OR password_changed_at <= created_at + interval '1 minute')
          AND ((created_by IS NOT NULL AND created_by <> id) OR phone LIKE '0900000___');
        """;
}
