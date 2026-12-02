using CaDesk.Domain.Common;

namespace CaDesk.Domain.Tax;

/// <summary>An updated return (ITR-U) being prepared for a client: the inputs, the computed liability and its progress.</summary>
public class UpdatedReturnCase : Entity, ITenantOwned
{
    public Guid FirmId { get; set; }
    public Guid ClientId { get; set; }
    public int AssessmentYearStart { get; set; }
    public DateOnly PlannedFilingDate { get; set; }
    public string InputsJson { get; set; } = "{}";
    public int Band { get; set; }
    public decimal AdditionalTaxRate { get; set; }
    public decimal AggregateTaxAndInterest { get; set; }
    public decimal AdditionalIncomeTax { get; set; }
    public decimal TotalPayable { get; set; }
    public string Status { get; set; } = ComplianceCaseStatus.Draft;
    public string? AcknowledgementNo { get; set; }
    public DateOnly? FiledOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>Audit report planning for a client trust / NPO: which form (10B, 10BB or 112), due date and progress.</summary>
public class NpoAuditAssessment : Entity, ITenantOwned
{
    public Guid FirmId { get; set; }
    public Guid ClientId { get; set; }
    public int TaxYearStart { get; set; }
    public string InputsJson { get; set; } = "{}";
    public bool AuditRequired { get; set; }
    public string Form { get; set; } = "";
    public string Size { get; set; } = "";
    public DateOnly DueDate { get; set; }
    public string Status { get; set; } = ComplianceCaseStatus.Draft;
    public string? AcknowledgementNo { get; set; }
    public DateOnly? FiledOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public static class ComplianceCaseStatus
{
    public const string Draft = "draft";
    public const string TaxPaid = "tax_paid";
    public const string Filed = "filed";
    public static readonly string[] All = [Draft, TaxPaid, Filed];
}
