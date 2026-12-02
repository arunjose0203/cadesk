namespace CaDesk.Domain.Tax;

public sealed record NpoAuditInput(
    // first year of the previous year / tax year, e.g. 2025 for 2025-26
    int TaxYearStart,
    // total income computed without the trust exemptions (1961: s.11/12 or 10(23C); 2025: without Chapter XVII-B)
    decimal TotalIncomeBeforeExemption,
    // regular income (2025 Act s.335); for years under the 1961 Act use the income available for application
    decimal RegularIncome,
    decimal ForeignContribution,
    decimal IncomeAppliedOutsideIndia,
    decimal IncomeAppliedInIndia,
    decimal AccumulatedOrDeemedApplied,
    decimal TotalDonations,
    decimal AnonymousDonations,
    bool WhollyReligious = false,
    decimal? MaxAmountNotChargeable = null);

public sealed record NpoAuditResult(
    bool AuditRequired,
    string Form,
    string Size,
    IReadOnlyList<string> Reasons,
    DateOnly DueDate,
    decimal RequiredApplication,
    decimal ApplicationShortfall,
    decimal ApplicationPercent,
    decimal AnonymousDonationsTaxable,
    decimal TaxOnAnonymousDonations,
    string LawReference);

/// <summary>
/// Audit report of a registered trust / non-profit organisation. Up to tax year 2025-26 (1961 Act, Rules 16CC/17B):
/// Form 10B if total income without the exemptions exceeds ₹5 crore, or any foreign contribution was received, or
/// any income was applied outside India; otherwise Form 10BB. From tax year 2026-27 (2025 Act, s.348): one Form 112;
/// the NPO is "small" only if regular income is up to ₹5 crore and foreign contribution and income applied outside
/// India are each up to ₹10 lakh. Due on or before 30 September after the year. 85% of income must be applied;
/// anonymous donations above the higher of ₹1 lakh or 5% of donations are taxed at 30%.
/// </summary>
public static class NpoAuditRules
{
    public const int Form112FromTaxYear = 2026;
    public const decimal LargeIncomeThreshold = 50_000_000m;
    public const decimal Form112ForeignLimit = 1_000_000m;
    public const decimal ApplicationRate = 0.85m;
    public const decimal AnonymousDonationRate = 0.30m;

    public static NpoAuditResult Evaluate(NpoAuditInput i)
    {
        var reasons = new List<string>();
        var newAct = i.TaxYearStart >= Form112FromTaxYear;
        var notChargeable = i.MaxAmountNotChargeable ?? (newAct ? 400_000m : 250_000m);
        var audit = i.TotalIncomeBeforeExemption > notChargeable;
        reasons.Add(audit
            ? $"Audit required: total income before exemption (₹{i.TotalIncomeBeforeExemption:N0}) exceeds the amount not chargeable (₹{notChargeable:N0})."
            : $"No audit report required: total income before exemption is within ₹{notChargeable:N0}.");

        string form, size;
        if (newAct)
        {
            var large = new List<string>();
            if (i.RegularIncome > LargeIncomeThreshold) large.Add("regular income above ₹5 crore");
            if (i.ForeignContribution > Form112ForeignLimit) large.Add("foreign contribution above ₹10 lakh");
            if (i.IncomeAppliedOutsideIndia > Form112ForeignLimit) large.Add("income applied outside India above ₹10 lakh");
            form = "112";
            size = large.Count == 0 ? "Small NPO" : "Large NPO";
            reasons.Add(large.Count == 0 ? "Small NPO: all three tests are within the limits." : "Large NPO: " + string.Join(", ", large) + ".");
        }
        else
        {
            var tenB = new List<string>();
            if (i.TotalIncomeBeforeExemption > LargeIncomeThreshold) tenB.Add("total income above ₹5 crore");
            if (i.ForeignContribution > 0) tenB.Add("foreign contribution received");
            if (i.IncomeAppliedOutsideIndia > 0) tenB.Add("income applied outside India");
            form = tenB.Count == 0 ? "10BB" : "10B";
            size = tenB.Count == 0 ? "Form 10BB" : "Form 10B";
            reasons.Add(tenB.Count == 0 ? "Form 10BB: none of the Form 10B tests apply." : "Form 10B: " + string.Join(", ", tenB) + ".");
        }

        var required = Math.Round(i.RegularIncome * ApplicationRate, 0, MidpointRounding.AwayFromZero);
        var shortfall = Math.Max(0m, required - i.IncomeAppliedInIndia - i.AccumulatedOrDeemedApplied);
        var percent = i.RegularIncome > 0 ? Math.Round(i.IncomeAppliedInIndia / i.RegularIncome * 100m, 2) : 0m;
        if (shortfall > 0)
            reasons.Add($"Application shortfall of ₹{shortfall:N0} against 85% of income (₹{required:N0}): accumulate it (with the prescribed form) or it becomes taxable.");

        var exempt = Math.Max(100_000m, i.TotalDonations * 0.05m);
        var anonTaxable = i.WhollyReligious ? 0m : Math.Max(0m, i.AnonymousDonations - exempt);
        var anonTax = Math.Round(anonTaxable * AnonymousDonationRate, 0, MidpointRounding.AwayFromZero);
        if (anonTaxable > 0)
            reasons.Add($"Anonymous donations above ₹{exempt:N0} (the higher of ₹1 lakh or 5% of donations) are taxed at 30%: ₹{anonTax:N0}.");

        var law = newAct
            ? "Form 112: s.348; application s.336/341; anonymous donations s.334/337 (Income-tax Act 2025)"
            : "Form 10B/10BB: s.12A(1)(b) / 10(23C), Rules 16CC and 17B; application s.11(1)(a); anonymous donations s.115BBC (Income-tax Act 1961)";

        return new(audit, form, size, reasons, new DateOnly(i.TaxYearStart + 1, 9, 30),
            required, shortfall, percent, anonTaxable, anonTax, law);
    }
}
