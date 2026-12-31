using System.Globalization;

namespace CaDesk.Application.Compliance;

public sealed record StatutorySchemaSpec(
    string Key,
    string FormName,
    string Authority,
    string BuiltInVersion,
    string VerifiedThroughPeriod,
    bool PeriodIsAssessmentYear,
    string RefreshSchedule,
    string OwnerRole,
    string RefreshNotes);

public sealed record StatutorySchemaStatusDto(
    string Key,
    string FormName,
    string Authority,
    string BuiltInVersion,
    string VerifiedThroughPeriod,
    bool PeriodIsAssessmentYear,
    string RefreshSchedule,
    string OwnerRole,
    string RefreshNotes,
    bool IsStale,
    string? Warning);

/// <summary>
/// Sprint 79.5: Central registry of built-in statutory return/export schemas and annual refresh dates.
/// Warns practitioners whenever the active year or selected export period goes past the verified schema release
/// (including the Income-tax Act, 2025 schema transition from FY 2026-27 / AY 2027-28).
/// </summary>
public static class StatutorySchemaRegistry
{
    public static readonly IReadOnlyList<StatutorySchemaSpec> All =
    [
        new("ITR-1", "ITR-1 (Sahaj)", "CBDT", "AY 2026-27 V1.1", "2026-27", true,
            "Annual (May, post-CBDT schema utility release)", "Direct Tax Schema Owner",
            "Built-in schema targets AY 2026-27. Re-validate against CBDT's AY 2027-28 (Income-tax Act, 2025) JSON schema when notified."),
        new("ITR-2", "ITR-2 (Capital Gains / VDA)", "CBDT", "AY 2026-27 V1.2", "2026-27", true,
            "Annual (May–June)", "Direct Tax Schema Owner",
            "Built-in schema targets AY 2026-27. Check new Schedule CG / VDA tags before AY 2027-28 filings."),
        new("ITR-3", "ITR-3 (Business / Profession)", "CBDT", "AY 2026-27 V1.1", "2026-27", true,
            "Annual (June)", "Direct Tax Schema Owner",
            "Built-in schema targets AY 2026-27. Check Income-tax Act, 2025 form renumbering from AY 2027-28."),
        new("ITR-4", "ITR-4 (Sugam Presumptive)", "CBDT", "AY 2026-27 V1.1", "2026-27", true,
            "Annual (May)", "Direct Tax Schema Owner",
            "Built-in schema targets AY 2026-27. Verify presumptive thresholds & sections under Income-tax Act, 2025."),
        new("ITR-5", "ITR-5 (Firm / LLP)", "CBDT", "AY 2026-27 V1.1", "2026-27", true,
            "Annual (June–July)", "Direct Tax Schema Owner",
            "Built-in schema targets AY 2026-27."),
        new("ITR-6", "ITR-6 (Company)", "CBDT", "AY 2026-27 V1.0", "2026-27", true,
            "Annual (July)", "Direct Tax Schema Owner",
            "Built-in schema targets AY 2026-27."),
        new("ITR-7", "ITR-7 (Trust / Institution)", "CBDT", "AY 2026-27 V0.1", "2026-27", true,
            "Annual (July–August)", "Direct Tax Schema Owner",
            "Built-in schema targets AY 2026-27 (includes Form 10B/10BB cross-references)."),
        new("FORM-3CD", "Form 3CA / 3CB / 3CD Tax Audit", "CBDT", "Schema V2.5_0", "2026-27", true,
            "Annual (July–August, pre-30 Sep due date)", "Tax Audit Schema Owner",
            "Built-in V2.5 schema covers up to AY 2026-27. Re-check clause numbering under Income-tax Act, 2025 for AY 2027-28."),
        new("TDS-FVU", "TDS Statements (24Q / 26Q / 27Q -> Forms 138/140/144)", "Protean / ITD", "FVU 9.5 / FVU 1.2 (2026)", "2026-27", false,
            "Quarterly (April, July, Oct, Jan before FVU release)", "TDS Compliance Owner",
            "FY 2026-27 onwards transitions from Act 1961 forms (24Q/26Q/27Q) to Income-tax Act, 2025 forms (138/140/144). Always validate output .txt in the latest Protean FVU."),
        new("GSTR-1", "GSTR-1 Offline JSON & GSTR-3B Check", "GSTN", "GSTN Offline Tool v3.1+ (Post-July 2025 3B lock)", "2026-27", false,
            "Quarterly + Post-GST Council Notifications", "GST Compliance Owner",
            "Always run generated JSON through the latest GSTN Offline Tool before portal upload; Table 12 HSN 6-digit and auto-populated 3B rules follow post-July 2025 advisories."),
        new("GSTR-9", "GSTR-9 / 9C Annual Return & Reconciliation", "GSTN", "FY 2024-25 / 2025-26 Table Rules", "2025-26", false,
            "Annual (October, pre-31 Dec due date)", "GST Compliance Owner",
            "Covers Tables 4, 5 & 17 offline export and working tables. Verify annual GSTN Table 6/8/14 portal changes before certifying FY 2026-27 returns."),
        new("CALENDAR", "Statutory Due Dates, Extensions & Gazette Holidays", "CBDT / CBIC / MCA", "FY 2026-27 Base Calendar", "2026-27", false,
            "Annual (March) + Ad-hoc Notification Watch", "Compliance Operations Owner",
            "Review central/state gazette holidays and CBDT/CBIC due-date extension circulars at the start of every financial year.")
    ];

    public static (string Fy, string Ay) CurrentIndianPeriods(DateTime utcNow)
    {
        var ist = utcNow.AddHours(5.5);
        var fyStart = ist.Month >= 4 ? ist.Year : ist.Year - 1;
        return ($"{fyStart}-{(fyStart + 1) % 100:D2}", $"{fyStart + 1}-{(fyStart + 2) % 100:D2}");
    }

    public static int? ParseStartYear(string? period)
    {
        if (string.IsNullOrWhiteSpace(period)) return null;
        var span = period.Trim();
        // Handle "AY 2026-27", "FY 2025-26", or "2026-27"
        var digitsIdx = 0;
        while (digitsIdx < span.Length && !char.IsDigit(span[digitsIdx])) digitsIdx++;
        if (digitsIdx + 4 > span.Length) return null;
        return int.TryParse(span.AsSpan(digitsIdx, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            ? year
            : null;
    }

    public static IReadOnlyList<StatutorySchemaStatusDto> GetCatalog(DateTime utcNow, string? requestedPeriod = null)
    {
        var (currentFy, _) = CurrentIndianPeriods(utcNow);
        var currentFyYear = ParseStartYear(currentFy) ?? utcNow.Year;
        var requestedYear = ParseStartYear(requestedPeriod);

        return All.Select(spec =>
        {
            var verifiedYear = ParseStartYear(spec.VerifiedThroughPeriod) ?? 2026;
            // Income tax & 3CD filings filed during ongoing FY Y-(Y+1) belong to AY Y-(Y+1) (for prior FY (Y-1)-Y).
            // Annual GSTR-9 filed during ongoing FY Y-(Y+1) similarly covers prior completed FY (Y-1)-Y.
            // Ongoing transaction/quarterly schemas (GSTR-1, TDS-FVU, CALENDAR) target FY Y-(Y+1).
            var activeFilingYear = string.Equals(spec.Key, "GSTR-9", StringComparison.OrdinalIgnoreCase)
                ? currentFyYear - 1
                : currentFyYear;
            var targetYear = requestedYear ?? activeFilingYear;
            var isStale = targetYear > verifiedYear;
            string? warning = null;
            if (isStale)
            {
                var label = spec.PeriodIsAssessmentYear ? "AY" : "FY";
                var defaultLabel = $"{activeFilingYear}-{(activeFilingYear + 1) % 100:D2}";
                var activeLabel = requestedPeriod is { Length: > 0 } ? requestedPeriod.Trim() : $"{label} {defaultLabel}";
                if (!activeLabel.StartsWith("AY", StringComparison.OrdinalIgnoreCase) &&
                    !activeLabel.StartsWith("FY", StringComparison.OrdinalIgnoreCase))
                {
                    activeLabel = $"{label} {activeLabel}";
                }

                warning =
                    $"Built-in {spec.FormName} schema ({spec.BuiltInVersion}) is verified through {label} {spec.VerifiedThroughPeriod}, " +
                    $"which is older than {activeLabel}. Validate output in the official {spec.Authority} tool and refresh before filing.";
            }

            return new StatutorySchemaStatusDto(
                spec.Key, spec.FormName, spec.Authority, spec.BuiltInVersion,
                spec.VerifiedThroughPeriod, spec.PeriodIsAssessmentYear,
                spec.RefreshSchedule, spec.OwnerRole, spec.RefreshNotes,
                isStale, warning);
        }).ToList();
    }

    public static StatutorySchemaStatusDto? EvaluateSchema(string key, DateTime utcNow, string? targetPeriod = null) =>
        GetCatalog(utcNow, targetPeriod)
            .FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
}
