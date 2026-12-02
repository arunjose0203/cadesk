using CaDesk.Domain.Subscriptions;

namespace CaDesk.UnitTests;

/// <summary>Sprint 78.3: when a firm goes read-only.</summary>
public class SubscriptionAccessUnitTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 6, 0, 0, DateTimeKind.Utc);

    private static FirmSubscription Sub(string status, int trialEndDays, int periodEndDays) => new()
    {
        Status = status, TrialEndsAt = Now.AddDays(trialEndDays), CurrentPeriodEnd = Now.AddDays(periodEndDays),
    };

    [Theory]
    [InlineData("STARTER", "Trialing", 2, 2, SubscriptionAccessLevel.Full)]
    [InlineData("STARTER", "Trialing", -1, -1, SubscriptionAccessLevel.ReadOnly)]
    [InlineData("GROWTH", "Active", -380, 300, SubscriptionAccessLevel.Full)]
    [InlineData("GROWTH", "Active", -380, -3, SubscriptionAccessLevel.Full)]      // renewal grace
    [InlineData("GROWTH", "Active", -380, -8, SubscriptionAccessLevel.ReadOnly)]
    [InlineData("GROWTH", "PastDue", -380, -1, SubscriptionAccessLevel.Full)]
    [InlineData("GROWTH", "Cancelled", -380, 10, SubscriptionAccessLevel.Full)]   // paid to period end
    [InlineData("GROWTH", "Cancelled", -380, -1, SubscriptionAccessLevel.ReadOnly)]
    [InlineData("GROWTH", "Expired", -380, 100, SubscriptionAccessLevel.ReadOnly)]
    [InlineData("INTERNAL", "Trialing", -50, -50, SubscriptionAccessLevel.Full)]  // operator plans never limited
    [InlineData("demo", "Expired", -50, -50, SubscriptionAccessLevel.Full)]
    public void Evaluate_follows_the_trial_grace_and_operator_rules(string plan, string status, int trialEnd, int periodEnd,
        SubscriptionAccessLevel expected) =>
        Assert.Equal(expected, SubscriptionAccess.Evaluate(plan, Now.AddDays(-400), Sub(status, trialEnd, periodEnd), Now).Level);

    [Fact]
    public void Without_a_subscription_row_the_trial_counts_from_sign_up()
    {
        Assert.Equal(SubscriptionAccessLevel.Full, SubscriptionAccess.Evaluate("STARTER", Now.AddDays(-3), null, Now).Level);
        Assert.Equal(SubscriptionAccessLevel.ReadOnly, SubscriptionAccess.Evaluate("STARTER", Now.AddDays(-20), null, Now).Level);
    }
}
