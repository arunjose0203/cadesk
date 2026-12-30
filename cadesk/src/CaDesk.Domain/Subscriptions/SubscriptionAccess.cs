namespace CaDesk.Domain.Subscriptions;

public enum SubscriptionAccessLevel
{
    /// <summary>Everything works.</summary>
    Full,
    /// <summary>The firm can read and export its data but not change it until it pays.</summary>
    ReadOnly,
}

public sealed record SubscriptionAccessDecision(SubscriptionAccessLevel Level, string Reason, DateTime? AccessEndsAt);

/// <summary>
/// Sprint 78.3: what happens when the 14-day trial ends or a paid period lapses. After the trial the firm goes
/// read-only (it can still sign in, read and export everything, and pay). A paid period gets
/// <see cref="GraceDays"/> days of grace for renewals. Operator plans (INTERNAL, DEV, DEMO) are never limited.
/// </summary>
/// <summary>Which dates a payment covers.</summary>
public static class SubscriptionPeriods
{
    /// <summary>Renewing the same plan before it ends adds to the end; anything else starts now.</summary>
    public static (DateTime Start, DateTime End) Next(FirmSubscription? sub, string tier, string interval, DateTime nowUtc)
    {
        var renews = sub is { Status: SubscriptionStatus.Active } && sub.CurrentPeriodEnd > nowUtc
            && string.Equals(sub.PlanTier, tier, StringComparison.OrdinalIgnoreCase);
        var from = renews ? sub!.CurrentPeriodEnd : nowUtc;
        var end = string.Equals(interval, SubscriptionBillingInterval.Annual, StringComparison.OrdinalIgnoreCase)
            ? from.AddYears(1) : from.AddMonths(1);
        return (renews ? sub!.CurrentPeriodStart : nowUtc, end);
    }
}

public static class SubscriptionAccess
{
    public const int TrialDays = 14;
    public const int GraceDays = 7;
    private static readonly HashSet<string> OperatorPlans = new(StringComparer.OrdinalIgnoreCase) { "INTERNAL", "DEV", "DEMO" };

    /// <param name="firmPlanCode">firms.plan_code</param>
    /// <param name="firmCreatedAt">used when the firm has no subscription row yet (trial counted from sign-up)</param>
    /// <param name="sub">the firm's subscription row, if any</param>
    public static SubscriptionAccessDecision Evaluate(string? firmPlanCode, DateTime firmCreatedAt, FirmSubscription? sub, DateTime nowUtc)
    {
        if (firmPlanCode is not null && OperatorPlans.Contains(firmPlanCode))
            return new(SubscriptionAccessLevel.Full, "operator plan", null);

        if (sub is null)
        {
            var trialEnd = firmCreatedAt.AddDays(TrialDays);
            return trialEnd > nowUtc
                ? new(SubscriptionAccessLevel.Full, "trial", trialEnd)
                : new(SubscriptionAccessLevel.ReadOnly, "The free trial has ended.", trialEnd);
        }

        switch (sub.Status)
        {
            case SubscriptionStatus.Active:
            case SubscriptionStatus.PastDue:
            {
                var paidUntil = sub.CurrentPeriodEnd.AddDays(GraceDays);
                return paidUntil > nowUtc
                    ? new(SubscriptionAccessLevel.Full, sub.CurrentPeriodEnd > nowUtc ? "paid" : "renewal grace period", paidUntil)
                    : new(SubscriptionAccessLevel.ReadOnly, "The subscription has lapsed.", paidUntil);
            }
            case SubscriptionStatus.Trialing:
                return sub.TrialEndsAt > nowUtc
                    ? new(SubscriptionAccessLevel.Full, "trial", sub.TrialEndsAt)
                    : new(SubscriptionAccessLevel.ReadOnly, "The free trial has ended.", sub.TrialEndsAt);
            case SubscriptionStatus.Cancelled:
                // cancelled subscriptions run to the end of the period they paid for
                return sub.CurrentPeriodEnd > nowUtc
                    ? new(SubscriptionAccessLevel.Full, "cancelled, paid to period end", sub.CurrentPeriodEnd)
                    : new(SubscriptionAccessLevel.ReadOnly, "The subscription was cancelled.", sub.CurrentPeriodEnd);
            default:
                return new(SubscriptionAccessLevel.ReadOnly, "The subscription has expired.", null);
        }
    }
}
