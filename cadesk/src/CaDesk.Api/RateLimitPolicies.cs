namespace CaDesk.Api;

/// <summary>
/// Rate-limit policy names for routes that work without a sign-in (Sprint 76.2). Every anonymous route has one;
/// signed-in calls also share a global per-user limit (see Program.cs). Limits come from RateLimits:* settings.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>Public pages and links: SA 505 confirmations, trust centre, branch-auditor portal. Per IP.</summary>
    public const string Public = "public";

    /// <summary>Anything that sends a one-time code (email/WhatsApp costs money and can be abused). Per IP.</summary>
    public const string Otp = "otp";

    /// <summary>Inbound provider webhooks (WhatsApp Cloud). Per IP, generous: providers batch deliveries.</summary>
    public const string Webhook = "webhook";

    /// <summary>Local Tally/Busy sync agents. Per IP.</summary>
    public const string Agent = "agent";
}
