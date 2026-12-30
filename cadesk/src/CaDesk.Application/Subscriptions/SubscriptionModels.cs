using CaDesk.Domain.Subscriptions;

namespace CaDesk.Application.Subscriptions;

public record SubscriptionStatusDto(
    string PlanTier,
    string DisplayName,
    string Status,
    string BillingInterval,
    DateTime TrialStartsAt,
    DateTime TrialEndsAt,
    int DaysRemainingInTrial,
    bool IsTrialActive,
    DateTime CurrentPeriodEnd,
    bool CancelAtPeriodEnd,
    int CurrentUsersCount,
    int UserLimit,
    int CurrentClientsCount,
    int ClientLimit,
    int ActiveAuditsCount,
    int ActiveAuditsLimit,
    bool IsDemoDataSeeded,
    IReadOnlyList<string> IncludedFeatures,
    decimal LastPaymentAmount,
    DateTime? LastPaymentDate,
    string? LastPaymentInvoiceNumber,
    bool IsReadOnly = false,
    string? AccessReason = null,
    bool IsOverUserLimit = false,
    bool IsOverClientLimit = false,
    bool OnlinePayment = false,
    bool PaymentTestMode = false
);

public record PlanPricingOptionDto(
    string TierCode,
    string DisplayName,
    string Description,
    decimal MonthlyPrice,
    decimal AnnualPrice,
    int UserLimit,
    int ClientLimit,
    int ActiveAuditsLimit,
    IReadOnlyList<string> IncludedFeatures,
    bool IsPopular
);

public record UpgradePlanRequest(
    string TargetTier,
    string BillingInterval = SubscriptionBillingInterval.Monthly,
    string PaymentMethod = "UPI AutoPay",
    string? FirmGstin = null,
    string? TransactionReference = null
);

public record UpgradePlanResponseDto(
    bool Success,
    string PlanTier,
    string Status,
    string InvoiceNumber,
    decimal TotalAmountPaid,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    string Message,
    Guid? InvoiceId = null,
    string? PaymentUrl = null,
    bool CheckoutReady = false
);

public record SubscriptionInvoiceDto(
    Guid Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string PlanTier,
    string BillingInterval,
    decimal BaseAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TotalAmount,
    string SacCode,
    string PaymentStatus,
    string PaymentMethod,
    string TransactionReference,
    DateTime CreatedAt,
    string? PaymentUrl = null,
    string? FirmGstin = null,
    bool IsInterState = false,
    string? SupplierStateCode = null,
    string? RecipientStateCode = null,
    DateTime? PaidAt = null
);

/// <summary>Platform Razorpay & supplier GST details bound from configuration ("Subscriptions").</summary>
public sealed record SubscriptionBillingOptions(
    string SupplierName,
    string SupplierGstin,
    string SupplierAddress,
    string? RazorpayKeyId,
    string? RazorpayKeySecret,
    string? RazorpayWebhookSecret)
{
    /// <summary>The made-up details used in samples and tests. Never valid on a real invoice.</summary>
    public const string SampleGstin = "32AAACC1234D1ZL";

    public bool CanTakePayments => !string.IsNullOrWhiteSpace(RazorpayKeyId) && !string.IsNullOrWhiteSpace(RazorpayKeySecret);
    public bool IsTestMode => RazorpayKeyId?.StartsWith("rzp_test_", StringComparison.Ordinal) == true;
    public bool HasSupplierDetails =>
        !string.IsNullOrWhiteSpace(SupplierName) && !string.IsNullOrWhiteSpace(SupplierGstin) && !string.IsNullOrWhiteSpace(SupplierAddress);
}

/// <summary>Sends platform subscription billing & trial-expiry transactional emails.</summary>
public interface ISubscriptionNotifier
{
    Task SendSubscriptionInvoicePaidAsync(Guid firmId, string firmName, SubscriptionInvoice invoice, byte[] pdfBytes, CancellationToken ct);
    Task SendTrialExpiryReminderAsync(Guid firmId, string firmName, int daysRemaining, DateTime trialEndsAt, CancellationToken ct);
}

public record SeedDemoDataResultDto(
    bool Success,
    int ClientsCreated,
    int AuditEngagementsCreated,
    int BankTransactionsCreated,
    int ConfirmationsCreated,
    string Message
);

public record PurgeDemoDataResultDto(
    bool Success,
    int ClientsPurged,
    string Message
);
