namespace CaDesk.Api.Configuration;

/// <summary>
/// Production startup configuration invariants (Sprint 73.6). Ensures Production deployments cannot
/// boot with repo dev secrets, no-op email logging, placeholder DB strings, or an unverified webhook.
/// </summary>
public static class StartupGuards
{
    public const string RepoDevJwtSigningKey = "dev-only-signing-key-change-me-0123456789";

    public static bool HasPlaceholder(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        value.Contains("REPLACE_WITH_", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase);

    public static void Validate(
        bool isProductionLike,
        string? appConnectionString,
        string? ownerConnectionString,
        string? jwtSigningKey,
        string? emailMode,
        string? whatsAppMode,
        string? whatsAppVerifyToken)
    {
        if (string.IsNullOrWhiteSpace(jwtSigningKey) || jwtSigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters.");

        if (!isProductionLike)
            return;

        if (HasPlaceholder(appConnectionString) || HasPlaceholder(ownerConnectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:App and ConnectionStrings:Owner must use real credentials outside Development/Testing.");
        }

        if (jwtSigningKey.Equals(RepoDevJwtSigningKey, StringComparison.Ordinal) ||
            HasPlaceholder(jwtSigningKey) ||
            jwtSigningKey.Contains("dev-only-signing-key", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Jwt:SigningKey must not use the default development key outside Development/Testing.");
        }

        if (string.IsNullOrWhiteSpace(emailMode) ||
            emailMode.Equals("Log", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Notifications:Email:Mode cannot be 'Log' outside Development/Testing. Configure Smtp, SendGrid, or Ses.");
        }

        if (string.Equals(whatsAppMode, "Cloud", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(whatsAppVerifyToken))
        {
            throw new InvalidOperationException(
                "Notifications:WhatsApp:VerifyToken must be configured when Notifications:WhatsApp:Mode is 'Cloud' outside Development/Testing.");
        }
    }
}
