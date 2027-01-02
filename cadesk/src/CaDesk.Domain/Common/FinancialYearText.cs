namespace CaDesk.Domain.Common;

public static class FinancialYearText
{
    /// <summary>The calendar year in which a financial year ends, in full: "2025-26" → "2026". Blank when it can't be read.</summary>
    public static string EndYear(string? financialYear) =>
        financialYear?.Trim() is { Length: >= 7 } fy && int.TryParse(fy[..4], out var start) && fy[4] == '-' ? (start + 1).ToString("D4") : "";
}
