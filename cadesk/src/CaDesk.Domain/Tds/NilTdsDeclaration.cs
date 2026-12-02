using CaDesk.Domain.Common;

namespace CaDesk.Domain.Tds;

/// <summary>
/// A nil-TDS declaration (Form 121, or 15G/15H before tax year 2026-27) received by a client acting as payer.
/// The payer allots the UIN, reports the declaration on time and quotes the UIN in its TDS statement.
/// </summary>
public class NilTdsDeclaration : Entity, ITenantOwned
{
    public Guid FirmId { get; set; }
    /// <summary>The client that pays the income and receives the declaration.</summary>
    public Guid ClientId { get; set; }
    public string? PayerTan { get; set; }
    public int TaxYearStart { get; set; }
    public string Form { get; set; } = NilTdsForm.Form121;
    public int SequenceNo { get; set; }
    public string Uin { get; set; } = "";
    public string DeclarantName { get; set; } = "";
    public string DeclarantPan { get; set; } = "";
    public string DeclarantStatus { get; set; } = Tds.DeclarantStatus.Individual;
    public DateOnly? DateOfBirth { get; set; }
    public bool IsResident { get; set; } = true;
    public decimal EstimatedTotalIncome { get; set; }
    public decimal EstimatedTax { get; set; }
    public decimal IncomeCovered { get; set; }
    public string? IncomeNature { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateOnly StatementDueDate { get; set; }
    public DateOnly? ReportedOn { get; set; }
    public string Status { get; set; } = NilTdsDeclarationStatus.Received;
    public string? Warnings { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public static class NilTdsDeclarationStatus
{
    public const string Received = "received";
    public const string Reported = "reported";
}
