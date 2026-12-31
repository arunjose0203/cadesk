namespace CaDesk.Application.ConnectedBanking;

public sealed record PayoutItemDto(
    Guid Id,
    Guid BatchId,
    string PayoutType,
    string BeneficiaryName,
    string BeneficiaryAccountNumber,
    string BeneficiaryIfsc,
    string? BeneficiaryPan,
    decimal Amount,
    string PaymentMode,
    string Narration,
    string? InvoiceOrChallanRef,
    string Status,
    string? UtrNumber,
    string? FailureReason
);

public sealed record PayoutBatchDto(
    Guid Id,
    string BatchNumber,
    Guid BankAccountId,
    string BankName,
    string AccountNumber,
    Guid ClientId,
    string ClientName,
    string Title,
    decimal TotalAmount,
    int TotalCount,
    string Status,
    Guid CreatedByUserId,
    string MakerName,
    string? MakerRemarks,
    Guid? AuthorizedByUserId,
    string? CheckerName,
    DateTime? AuthorizedAt,
    string? AuthMethod,
    string? AuthReference,
    string? RejectionReason,
    DateTime CreatedAt,
    IReadOnlyList<PayoutItemDto> Items
);

public sealed record CreatePayoutItemInput(
    string PayoutType,
    string BeneficiaryName,
    string BeneficiaryAccountNumber,
    string BeneficiaryIfsc,
    string? BeneficiaryPan,
    decimal Amount,
    string PaymentMode,
    string Narration,
    string? InvoiceOrChallanRef
);

public sealed record CreatePayoutBatchRequest(
    Guid BankAccountId,
    string Title,
    string? MakerRemarks,
    DateOnly? ScheduledExecutionDate,
    List<CreatePayoutItemInput> Items
);

/// <summary>The approver signs in again to approve: their password, and their authenticator code when two-step sign-in is on.</summary>
public sealed record AuthorizePayoutBatchRequest(
    string Password,
    string? Code
);

public sealed record RejectPayoutBatchRequest(
    string Reason
);

/// <summary>
/// A tax payment by NEFT/RTGS. The challan is created on the tax portal first; its mandate form
/// gives the reference and the account to pay. CaDesk does not hold or guess government accounts.
/// </summary>
public sealed record CreateTaxChallanPayoutRequest(
    Guid BankAccountId,
    string PayoutType, // AdvanceTaxChallan, TdsChallan, GstChallan
    string TaxpayerId, // PAN, TAN or GSTIN
    string ChallanReference, // CRN or CPIN
    string BeneficiaryName,
    string BeneficiaryAccountNumber,
    string BeneficiaryIfsc,
    decimal Amount,
    string PaymentMode, // NEFT or RTGS
    DateOnly ValidTill
);

public sealed record BankFileDto(string FileName, string Content, int Count);

public sealed record PayoutItemResult(Guid ItemId, bool Paid, string? UtrNumber, string? FailureReason);

/// <summary>What the bank did with each payment, read from the bank's own report.</summary>
public sealed record RecordPayoutResultsRequest(List<PayoutItemResult> Results);
