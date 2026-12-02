using System.Text.RegularExpressions;

namespace CaDesk.Domain.Tds;

/// <summary>Declarations a payee gives so the payer does not deduct tax: Form 121 from tax year 2026-27, 15G/15H before.</summary>
public static class NilTdsForm
{
    /// <summary>Income-tax Act 1961, s.197A(1)/(1A), Rule 29C: below 60 and persons other than individuals.</summary>
    public const string Form15G = "15G";
    /// <summary>Income-tax Act 1961, s.197A(1C), Rule 29C: resident individuals aged 60 or more.</summary>
    public const string Form15H = "15H";
    /// <summary>Income-tax Act 2025, s.393(6), Rule 211 of the Income-tax Rules 2026: replaces 15G and 15H from 1 April 2026.</summary>
    public const string Form121 = "121";

    public static readonly string[] All = [Form15G, Form15H, Form121];
}

public static class DeclarantStatus
{
    public const string Individual = "Individual";
    public const string Huf = "HUF";
    public const string Trust = "Trust";
    public const string Aop = "AOP/BOI";
    public const string Company = "Company";
    public const string Firm = "Firm/LLP";

    public static readonly string[] All = [Individual, Huf, Trust, Aop, Company, Firm];
}

public sealed record NilTdsDeclarationInput(
    // first year of the financial year / tax year, e.g. 2026 for 2026-27
    int TaxYearStart,
    string DeclarantStatus,
    bool IsResident,
    DateOnly? DateOfBirth,
    string? Pan,
    decimal EstimatedTotalIncome,
    // tax on the estimated total income after rebate; must be nil
    decimal EstimatedTax,
    // aggregate of the incomes for which declarations are given to all payers in the year
    decimal IncomeCoveredByDeclarations,
    decimal? BasicExemptionLimitOverride = null);

public sealed record NilTdsDeclarationAssessment(
    string Form,
    bool Eligible,
    int? AgeDuringYear,
    decimal BasicExemptionLimit,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    string LawReference);

/// <summary>
/// Who may give a nil-TDS declaration, which form applies, the payer's reference number (UIN) and when the payer
/// must report it. Form 121 (Income-tax Act 2025, s.393(6), Rule 211) replaced Forms 15G and 15H from 1 April 2026:
/// one form for all ages; companies, firms and non-residents can't use it; PAN is mandatory; tax must be nil.
/// </summary>
public static partial class NilTdsDeclarationRules
{
    /// <summary>Form 121 applies from tax year 2026-27 (1 April 2026).</summary>
    public const int Form121FromTaxYear = 2026;

    [GeneratedRegex("^[A-Z]{5}[0-9]{4}[A-Z]$")]
    private static partial Regex PanPattern();

    public static bool IsValidPan(string? pan) => pan is not null && PanPattern().IsMatch(pan.Trim().ToUpperInvariant());

    /// <summary>"Of the age of sixty years or more at any time during the year": age on the last day of the year.</summary>
    public static int AgeDuringYear(DateOnly dateOfBirth, int taxYearStart)
    {
        var yearEnd = new DateOnly(taxYearStart + 1, 3, 31);
        var age = yearEnd.Year - dateOfBirth.Year;
        if (dateOfBirth > yearEnd.AddYears(-age)) age--;
        return age;
    }

    public static string FormFor(int taxYearStart, int? ageDuringYear, string declarantStatus) =>
        taxYearStart >= Form121FromTaxYear ? NilTdsForm.Form121
        : declarantStatus == DeclarantStatus.Individual && ageDuringYear >= 60 ? NilTdsForm.Form15H
        : NilTdsForm.Form15G;

    /// <summary>
    /// Basic exemption limit used for the "income covered must not exceed the amount not chargeable" test.
    /// New regime (the default since FY 2023-24): ₹3 lakh for 2023-24 and 2024-25, ₹4 lakh from 2025-26.
    /// Old regime: ₹2.5 lakh, ₹3 lakh at 60, ₹5 lakh at 80. Firms can override it per declaration.
    /// </summary>
    public static decimal DefaultBasicExemption(int taxYearStart, int? age, bool newRegime = true)
    {
        if (newRegime && taxYearStart >= 2023) return taxYearStart >= 2025 ? 400_000m : 300_000m;
        return age >= 80 ? 500_000m : age >= 60 ? 300_000m : 250_000m;
    }

    public static NilTdsDeclarationAssessment Assess(NilTdsDeclarationInput i)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        int? age = i.DateOfBirth is { } dob ? AgeDuringYear(dob, i.TaxYearStart) : null;
        var form = FormFor(i.TaxYearStart, age, i.DeclarantStatus);
        var limit = i.BasicExemptionLimitOverride ?? DefaultBasicExemption(i.TaxYearStart, age);

        if (i.DeclarantStatus is DeclarantStatus.Company or DeclarantStatus.Firm)
            errors.Add("Companies and firms (including LLPs) cannot give a nil-TDS declaration.");
        if (!i.IsResident)
            errors.Add("Only residents can give this declaration; tax must be deducted for a non-resident.");
        if (!IsValidPan(i.Pan))
            errors.Add("A valid PAN is mandatory. Without it the declaration is invalid and tax must be deducted.");
        if (i.EstimatedTax > 0)
            errors.Add("Tax on the declarant's estimated total income for the year must be nil.");

        var seniorIndividual = i.DeclarantStatus == DeclarantStatus.Individual && age >= 60;
        if (i.DeclarantStatus == DeclarantStatus.Individual && age is null)
            warnings.Add("Date of birth not given: the declarant is treated as below 60.");

        // Below 60 (and persons other than individuals) the incomes covered must stay within the amount not
        // chargeable to tax: s.197A(1A) for Form 15G, and the same test for Form 121 (Income Tax Department FAQ).
        if (!seniorIndividual && i.IncomeCoveredByDeclarations > limit)
            errors.Add($"Income covered by declarations (₹{i.IncomeCoveredByDeclarations:N0}) exceeds the basic exemption limit (₹{limit:N0}).");

        if (i.EstimatedTax <= 0 && i.EstimatedTotalIncome > limit)
            warnings.Add($"Estimated total income (₹{i.EstimatedTotalIncome:N0}) is above ₹{limit:N0}: nil tax depends on the rebate or deductions. Keep the declarant's computation on file.");

        var law = form switch
        {
            NilTdsForm.Form15H => "Form 15H: s.197A(1C), Rule 29C, Income-tax Act 1961",
            NilTdsForm.Form15G => "Form 15G: s.197A(1)/(1A), Rule 29C, Income-tax Act 1961",
            _ => "Form 121: s.393(6), Rule 211, Income-tax Act 2025 / Income-tax Rules 2026",
        };
        return new(form, errors.Count == 0, age, limit, errors, warnings, law);
    }

    /// <summary>
    /// When the payer must report the declaration. Form 121: monthly statement by the 7th of the following month
    /// (and the UIN is quoted in the quarterly TDS statement, Form 140). Forms 15G/15H: 15 days after the end of
    /// the quarter, 30 April for January-March (Rule 29C).
    /// </summary>
    public static DateOnly StatementDueDate(string form, DateOnly receivedOn)
    {
        if (form == NilTdsForm.Form121)
            return new DateOnly(receivedOn.Year, receivedOn.Month, 1).AddMonths(1).AddDays(6);

        return receivedOn.Month switch
        {
            >= 4 and <= 6 => new DateOnly(receivedOn.Year, 7, 15),
            >= 7 and <= 9 => new DateOnly(receivedOn.Year, 10, 15),
            >= 10 and <= 12 => new DateOnly(receivedOn.Year + 1, 1, 15),
            _ => new DateOnly(receivedOn.Year, 4, 30),
        };
    }

    /// <summary>Quarter of the financial year (1 = April-June) a date falls in.</summary>
    public static int Quarter(DateOnly date) => date.Month switch { >= 4 and <= 6 => 1, >= 7 and <= 9 => 2, >= 10 and <= 12 => 3, _ => 4 };

    /// <summary>
    /// The sequence part of the UIN. 15G: "G" + 9 digits, 15H: "H" + 9 digits, restarting at 1 each year for each
    /// payer TAN. Form 121's sequence format is not published yet: 10 digits, the same running series per TAN and year.
    /// </summary>
    public static string UinSequence(string form, int sequence) => form switch
    {
        NilTdsForm.Form15G => $"G{sequence:D9}",
        NilTdsForm.Form15H => $"H{sequence:D9}",
        _ => $"{sequence:D10}",
    };

    /// <summary>The full UIN: sequence number, financial / tax year and the payer's TAN.</summary>
    public static string Uin(string form, int sequence, int taxYearStart, string? payerTan) =>
        $"{UinSequence(form, sequence)}/{taxYearStart}-{(taxYearStart + 1) % 100:D2}/{(payerTan ?? "").Trim().ToUpperInvariant()}";
}
