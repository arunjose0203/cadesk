using System.Text.RegularExpressions;

namespace CaDesk.Api.Observability;

/// <summary>
/// Scrubs Indian statutory identifiers and contact PII (GSTIN, PAN, Aadhaar, email, phone) from error
/// tracking payloads and diagnostic text before anything leaves the server (Sprint 75.2 / 77.4).
/// </summary>
public static partial class PiiScrubber
{
    [GeneratedRegex(@"(?<![A-Za-z0-9])\d{2}[A-Z]{5}\d{4}[A-Z][1-9A-Z]Z[0-9A-Z](?![A-Za-z0-9])")]
    private static partial Regex GstinRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Z]{5}\d{4}[A-Z](?![A-Za-z0-9])")]
    private static partial Regex PanRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9-])(?:[2-9]\d{3}[\s-]\d{4}[\s-]\d{4}|[2-9]\d{11})(?![A-Za-z0-9-])")]
    private static partial Regex AadhaarRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:\+91[\s-]?|0)?[6-9]\d{4}[\s-]?\d{5}(?![A-Za-z0-9])")]
    private static partial Regex PhoneRegex();

    public static string Scrub(string? input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;

        var s = GstinRegex().Replace(input, "[REDACTED_GSTIN]");
        s = PanRegex().Replace(s, "[REDACTED_PAN]");
        s = AadhaarRegex().Replace(s, "[REDACTED_AADHAAR]");
        s = EmailRegex().Replace(s, "[REDACTED_EMAIL]");
        s = PhoneRegex().Replace(s, "[REDACTED_PHONE]");
        return s;
    }
}
