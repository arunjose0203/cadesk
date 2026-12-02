namespace CaDesk.Domain.Tax;

public sealed record UpdatedReturnInput(
    // first year of the assessment year, e.g. 2024 for AY 2024-25
    int AssessmentYearStart,
    DateOnly FilingDate,
    bool OriginalReturnFiled,
    // tax on the updated total income, including surcharge and cess (s.140B: "tax" includes surcharge and cess)
    decimal TaxOnUpdatedIncome,
    // interest under s.234A/B/C computed on the updated return
    decimal InterestOnUpdatedReturn,
    // interest already paid with the original return
    decimal InterestPaidEarlier,
    // TDS, TCS, advance tax, reliefs and self-assessment tax already paid (including with the original return)
    decimal TaxesPaid,
    // any refund already issued for the year: it increases what is payable
    decimal RefundIssued,
    decimal LateFee234F,
    bool UpdatedReturnIsLoss = false,
    bool OriginalLossReturnWithinDueDate = false,
    // filed in response to a reassessment notice (s.148 of the 1961 Act / s.280 of the 2025 Act) within its time
    bool InResponseToReassessmentNotice = false,
    bool SearchOrSurveyOrRequisition = false,
    bool AssessmentPendingOrCompleted = false,
    bool UpdatedReturnAlreadyFiled = false,
    bool ProsecutionOrOtherBar = false,
    // show-cause notice under s.148A issued after 36 months from the end of the assessment year
    bool ShowCauseNoticeAfter36Months = false);

public sealed record UpdatedReturnResult(
    bool CanFile,
    int Band,
    string BandLabel,
    decimal AdditionalTaxRate,
    decimal ReassessmentSurchargeRate,
    decimal AggregateTaxAndInterest,
    decimal AdditionalIncomeTax,
    decimal TotalPayable,
    DateOnly EarliestFilingDate,
    DateOnly CurrentBandEndsOn,
    DateOnly LastDateToFile,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Notes,
    string LawReference);

/// <summary>
/// Updated return (ITR-U). Filed within 48 months from the end of the assessment year (Finance Act 2025), with
/// additional income-tax of 25%, 50%, 60% or 70% of the aggregate of tax and interest payable for filing within
/// 12, 24, 36 or 48 months. Finance Act 2026 allows filing after a reassessment notice, within the time in that
/// notice, with a further 10%. 1961 Act: s.139(8A) and s.140B; 2025 Act: s.263(6) and s.267.
/// </summary>
public static class UpdatedReturnRules
{
    /// <summary>Rates by band (months after the end of the assessment year).</summary>
    public static readonly decimal[] BandRates = [0.25m, 0.50m, 0.60m, 0.70m];

    public const decimal ReassessmentSurcharge = 0.10m;

    /// <summary>The 48-month window came in from 1 April 2025; AY 2021-22's 24 months had already ended.</summary>
    public const int EarliestEligibleAssessmentYear = 2022;

    /// <summary>Finance Act 2026 changes (filing after a reassessment notice; reducing a loss) apply from this date.</summary>
    public static readonly DateOnly FinanceAct2026From = new(2026, 3, 1);

    public static DateOnly EndOfAssessmentYear(int ayStart) => new(ayStart + 1, 3, 31);

    /// <summary>A revised or belated return can still be filed until 31 December of the assessment year.</summary>
    public static DateOnly RevisedReturnDeadline(int ayStart) => new(ayStart, 12, 31);

    /// <summary>1-4: which 12-month band after the end of the assessment year the filing date falls in; 0 if past 48 months.</summary>
    public static int BandFor(int ayStart, DateOnly filingDate)
    {
        var end = EndOfAssessmentYear(ayStart);
        for (var band = 1; band <= 4; band++)
            if (filingDate <= end.AddYears(band)) return band;
        return 0;
    }

    public static UpdatedReturnResult Evaluate(UpdatedReturnInput i)
    {
        var blockers = new List<string>();
        var notes = new List<string>();
        var ayEnd = EndOfAssessmentYear(i.AssessmentYearStart);
        var lastDate = ayEnd.AddYears(4);
        var earliest = RevisedReturnDeadline(i.AssessmentYearStart).AddDays(1);
        var band = BandFor(i.AssessmentYearStart, i.FilingDate);
        var ay = $"AY {i.AssessmentYearStart}-{(i.AssessmentYearStart + 1) % 100:D2}";
        var fa2026 = i.FilingDate >= FinanceAct2026From;

        if (i.AssessmentYearStart < EarliestEligibleAssessmentYear)
            blockers.Add($"{ay}: the window for an updated return closed before the 48-month extension (1 April 2025).");
        if (i.FilingDate < earliest)
            blockers.Add($"A revised or belated return can still be filed for {ay} until {earliest.AddDays(-1):dd MMM yyyy}; an updated return comes after that.");
        if (band == 0)
            blockers.Add($"More than 48 months have passed since the end of {ay} (last date {lastDate:dd MMM yyyy}).");
        if (i.FilingDate < new DateOnly(2025, 4, 1) && band > 2)
            blockers.Add("Before 1 April 2025 an updated return could only be filed within 24 months.");

        if (i.UpdatedReturnIsLoss && !(fa2026 && i.OriginalReturnFiled && i.OriginalLossReturnWithinDueDate))
            blockers.Add("An updated return cannot be a return of loss (from 1 March 2026 it may reduce a loss only if the original loss return was filed by the due date).");
        if (i.SearchOrSurveyOrRequisition)
            blockers.Add("Not allowed where a search, survey or requisition has been initiated for the year.");
        if (i.AssessmentPendingOrCompleted && !(i.InResponseToReassessmentNotice && fa2026))
            blockers.Add("Not allowed while an assessment or reassessment for the year is pending or completed.");
        if (i.InResponseToReassessmentNotice && !fa2026)
            blockers.Add("Filing in response to a reassessment notice is allowed only from 1 March 2026 (Finance Act 2026).");
        if (i.ShowCauseNoticeAfter36Months && !i.InResponseToReassessmentNotice)
            blockers.Add("A show-cause notice under s.148A issued after 36 months bars an updated return, unless the officer has decided it is not a fit case.");
        if (i.UpdatedReturnAlreadyFiled)
            blockers.Add($"An updated return has already been filed for {ay}; only one is allowed.");
        if (i.ProsecutionOrOtherBar)
            blockers.Add("Not allowed where prosecution has been initiated or another statutory bar applies.");

        // s.140B: tax payable on the updated return after credits and earlier payments, increased by any refund,
        // plus interest not already paid
        var taxPart = Math.Max(0m, i.TaxOnUpdatedIncome - i.TaxesPaid + i.RefundIssued);
        var interestPart = Math.Max(0m, i.InterestOnUpdatedReturn - i.InterestPaidEarlier);
        var aggregate = taxPart + interestPart;
        if (aggregate <= 0 && !i.UpdatedReturnIsLoss)
            blockers.Add("No further tax becomes payable: an updated return cannot reduce tax or create or increase a refund.");

        var rate = band is >= 1 and <= 4 ? BandRates[band - 1] : 0m;
        var surcharge = i.InResponseToReassessmentNotice && fa2026 ? ReassessmentSurcharge : 0m;
        var additional = Math.Round(aggregate * (rate + surcharge), 0, MidpointRounding.AwayFromZero);
        var total = aggregate + additional + Math.Max(0m, i.LateFee234F);

        if (band is >= 1 and < 4)
            notes.Add($"Filing after {ayEnd.AddYears(band):dd MMM yyyy} raises the additional tax to {BandRates[band] * 100:0}%.");
        if (surcharge > 0)
            notes.Add("Filed after a reassessment notice: a further 10% of tax and interest is payable (Finance Act 2026).");
        notes.Add("Pay tax, interest, fee and additional tax before filing; attach the challan details to ITR-U.");

        var law = i.AssessmentYearStart >= 2027
            ? "s.263(6) and s.267, Income-tax Act 2025"
            : "s.139(8A) and s.140B, Income-tax Act 1961";
        var label = band is >= 1 and <= 4 ? $"Within {band * 12} months of the end of {ay}" : "Outside the 48-month window";

        return new(blockers.Count == 0, band, label, rate, surcharge, aggregate, additional, total,
            earliest, band is >= 1 and <= 4 ? ayEnd.AddYears(band) : lastDate, lastDate, blockers, notes, law);
    }
}
