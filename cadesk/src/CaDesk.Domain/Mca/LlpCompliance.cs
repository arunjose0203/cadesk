using System.Text.RegularExpressions;

namespace CaDesk.Domain.Mca;

public sealed record LlpAdditionalFee(int DaysLate, decimal Multiple, decimal PerDayBeyond360, decimal AdditionalFee, string Slab);

public sealed record LlpAnnualCompliance(
    bool IsSmallLlp,
    bool AuditRequired,
    bool Form11NeedsCsCertificate,
    decimal NormalFeePerForm,
    DateOnly Form11DueDate,
    DateOnly Form8DueDate,
    IReadOnlyList<string> Notes);

/// <summary>
/// LLP annual filings under the LLP Act 2008 and LLP Rules 2009: Form 11 (annual return) by 30 May and Form 8
/// (statement of account and solvency) by 30 October. Since 1 April 2022 late filing costs a multiple of the
/// normal fee, smaller for a small LLP, not the old ₹100 a day.
/// </summary>
public static partial class LlpCompliance
{
    public const string Form11 = "LLP-11";
    public const string Form8 = "LLP-8";

    /// <summary>
    /// Small LLP (s.2(1)(ta)): contribution up to ₹25 lakh and turnover up to ₹40 lakh, unless higher limits
    /// (at most ₹5 crore and ₹50 crore) are prescribed. Firms can change these if MCA prescribes higher limits.
    /// </summary>
    public const decimal SmallLlpContributionLimit = 2_500_000m;
    public const decimal SmallLlpTurnoverLimit = 4_000_000m;

    [GeneratedRegex("^[A-Z]{3}-[0-9]{4}$")]
    private static partial Regex LlpinPattern();

    /// <summary>LLP identification number, e.g. AAB-1234.</summary>
    public static bool IsValidLlpin(string? llpin) => llpin is not null && LlpinPattern().IsMatch(llpin.Trim().ToUpperInvariant());

    /// <summary>Normal filing fee for Forms 8 and 11, by the LLP's contribution.</summary>
    public static decimal NormalFee(decimal contribution) => contribution switch
    {
        <= 100_000m => 50m,
        <= 500_000m => 100m,
        <= 1_000_000m => 150m,
        <= 2_500_000m => 200m,
        <= 10_000_000m => 400m,
        _ => 600m,
    };

    public static bool IsSmallLlp(decimal contribution, decimal turnover,
        decimal contributionLimit = SmallLlpContributionLimit, decimal turnoverLimit = SmallLlpTurnoverLimit) =>
        contribution <= contributionLimit && turnover <= turnoverLimit;

    /// <summary>Rule 24(8): accounts need no audit if turnover is up to ₹40 lakh or contribution up to ₹25 lakh.</summary>
    public static bool AuditRequired(decimal contribution, decimal turnover) => turnover > 4_000_000m && contribution > 2_500_000m;

    /// <summary>Form 11 must carry a practising Company Secretary's certificate above ₹5 crore turnover or ₹50 lakh contribution.</summary>
    public static bool Form11NeedsCsCertificate(decimal contribution, decimal turnover) => turnover > 50_000_000m || contribution > 5_000_000m;

    /// <summary>Due dates for the financial year starting in <paramref name="fyStartYear"/> (April-March year).</summary>
    public static DateOnly DueDate(string form, int fyStartYear) => form switch
    {
        Form11 => new DateOnly(fyStartYear + 1, 5, 30),
        Form8 => new DateOnly(fyStartYear + 1, 10, 30),
        _ => throw new ArgumentException($"Unknown LLP form '{form}'.", nameof(form)),
    };

    /// <summary>Additional fee for late Form 8 or Form 11 (LLP Rules, as amended from 1 April 2022).</summary>
    public static LlpAdditionalFee AdditionalFee(decimal normalFee, int daysLate, bool smallLlp)
    {
        if (daysLate <= 0) return new(0, 0, 0, 0, "Filed on time");
        (decimal multiple, string slab) = daysLate switch
        {
            <= 15 => (1m, "up to 15 days"),
            <= 30 => (smallLlp ? 2m : 4m, "16 to 30 days"),
            <= 60 => (smallLlp ? 4m : 8m, "31 to 60 days"),
            <= 90 => (smallLlp ? 6m : 12m, "61 to 90 days"),
            <= 180 => (smallLlp ? 10m : 20m, "91 to 180 days"),
            _ => (smallLlp ? 15m : 30m, daysLate <= 360 ? "181 to 360 days" : "beyond 360 days"),
        };
        var perDay = daysLate > 360 ? (smallLlp ? 10m : 20m) : 0m;
        var fee = normalFee * multiple + perDay * Math.Max(0, daysLate - 360);
        return new(daysLate, multiple, perDay, fee,
            $"{slab}: {multiple:0}x normal fee{(perDay > 0 ? $" + ₹{perDay:0} per day beyond 360 days" : "")} ({(smallLlp ? "small LLP" : "other LLP")})");
    }

    public static LlpAnnualCompliance Annual(int fyStartYear, decimal contribution, decimal turnover,
        decimal contributionLimit = SmallLlpContributionLimit, decimal turnoverLimit = SmallLlpTurnoverLimit)
    {
        var small = IsSmallLlp(contribution, turnover, contributionLimit, turnoverLimit);
        var audit = AuditRequired(contribution, turnover);
        var cs = Form11NeedsCsCertificate(contribution, turnover);
        var notes = new List<string>
        {
            small ? "Small LLP: lower additional fees if late." : "Not a small LLP: additional fees are double a small LLP's.",
            audit ? "Accounts must be audited (turnover above ₹40 lakh and contribution above ₹25 lakh)." : "Audit of accounts is not mandatory.",
            "Form 8 Part A (solvency) is signed by the designated partners; Part B (accounts) is certified by a practising CA, CS or CMA.",
        };
        if (cs) notes.Add("Form 11 needs a certificate from a practising Company Secretary.");
        notes.Add("Contribution shown in Form 11 must match Form 8.");
        return new(small, audit, cs, NormalFee(contribution), DueDate(Form11, fyStartYear), DueDate(Form8, fyStartYear), notes);
    }
}
