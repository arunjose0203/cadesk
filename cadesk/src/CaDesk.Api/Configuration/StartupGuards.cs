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

    /// <summary>
    /// Sprint 76.1: with WhatsApp Cloud on, the app secret is needed to check Meta's webhook signature.
    /// Without it every delivery receipt would be refused, so refuse to start instead of failing quietly.
    /// </summary>
    public static void ValidateWhatsAppWebhook(bool isProductionLike, string? whatsAppMode, string? whatsAppAppSecret)
    {
        if (isProductionLike &&
            string.Equals(whatsAppMode, "Cloud", StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(whatsAppAppSecret) || HasPlaceholder(whatsAppAppSecret)))
        {
            throw new InvalidOperationException(
                "Notifications:WhatsApp:AppSecret must be configured when Notifications:WhatsApp:Mode is 'Cloud' outside Development/Testing (it verifies X-Hub-Signature-256).");
        }
    }

    /// <summary>
    /// CaDesk's own Razorpay account. Test keys accept test cards, so in production they would hand out paid plans for
    /// free: refused unless allowed on purpose (staging). Live keys are refused in development, where a test would
    /// charge real money. Taking payment in production also needs the real supplier details for the GST invoice.
    /// </summary>
    public static void ValidateSubscriptionPayments(bool isProductionLike, string? keyId, string? keySecret, string? webhookSecret,
        string? supplierName, string? supplierGstin, string? supplierAddress, bool allowTestPayments)
    {
        if (string.IsNullOrWhiteSpace(keyId)) return;
        var test = keyId.StartsWith("rzp_test_", StringComparison.Ordinal);
        if (!test && !keyId.StartsWith("rzp_live_", StringComparison.Ordinal))
            throw new InvalidOperationException("Subscriptions:Razorpay:KeyId must start with rzp_test_ or rzp_live_.");

        if (!isProductionLike)
        {
            if (!test) throw new InvalidOperationException("Subscriptions:Razorpay:KeyId is a live key. Use an rzp_test_ key in Development/Testing.");
            return;
        }
        if (test && !allowTestPayments)
            throw new InvalidOperationException(
                "Subscriptions:Razorpay:KeyId is a test key, so anyone could get a paid plan with a test card. Use a live key, or set Subscriptions:Razorpay:AllowTestPayments=true on a staging server.");
        if (HasPlaceholder(keySecret) || HasPlaceholder(webhookSecret))
            throw new InvalidOperationException("Subscriptions:Razorpay:KeySecret and WebhookSecret must be set when KeyId is set.");
        if (HasPlaceholder(supplierName) || HasPlaceholder(supplierGstin) || HasPlaceholder(supplierAddress) ||
            supplierGstin!.Trim() == Application.Subscriptions.SubscriptionBillingOptions.SampleGstin)
            throw new InvalidOperationException(
                "Subscriptions:Supplier:Name, Gstin and Address must be CaDesk's real details before taking payments: they are printed on the GST invoice.");
    }
}
