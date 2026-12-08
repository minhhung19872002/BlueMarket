using ShopHub.Domain.Common;

namespace ShopHub.Domain.SystemConfig;

/// <summary>
/// ATTT 4.4: a provider credential (SMS API key, SMTP password…) typed in the admin screen instead of living in source
/// code or files. Only the AES-256-GCM ciphertext is stored; the value is never sent back to a screen.
/// </summary>
public class SecretSetting : AuditableEntity
{
    private SecretSetting() { }

    public SecretSetting(string key, string secretValue, string hint)
    {
        Key = key;
        Replace(secretValue, hint);
    }

    public string Key { get; private set; } = string.Empty;

    // Ciphertext — the property name contains "secret", so the audit journal masks it
    public string SecretValue { get; private set; } = string.Empty;

    // Last characters of the clear value ("••••a1b2"), to tell which key is in place
    public string Hint { get; private set; } = string.Empty;

    public void Replace(string secretValue, string hint)
    {
        SecretValue = secretValue;
        Hint = hint;
    }
}
