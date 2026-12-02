using System.Security.Cryptography;
using System.Text;

namespace CaDesk.Api.Notifications;

/// <summary>
/// Meta signs every WhatsApp Cloud webhook delivery with the app secret: header
/// <c>X-Hub-Signature-256: sha256=&lt;hex HMAC-SHA256 of the raw body&gt;</c> (Sprint 76.1).
/// Unsigned or wrongly signed deliveries are refused, so nobody can forge delivery/read receipts.
/// </summary>
public static class WhatsAppWebhookSignature
{
    public const string Header = "X-Hub-Signature-256";
    private const string Prefix = "sha256=";

    public static bool IsValid(string? appSecret, string? signatureHeader, ReadOnlySpan<byte> rawBody)
    {
        if (string.IsNullOrWhiteSpace(appSecret) || string.IsNullOrWhiteSpace(signatureHeader)) return false;
        var header = signatureHeader.Trim();
        if (!header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return false;

        byte[] presented;
        try { presented = Convert.FromHexString(header[Prefix.Length..]); }
        catch (FormatException) { return false; }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), rawBody);
        return CryptographicOperations.FixedTimeEquals(expected, presented);
    }

    /// <summary>The header value Meta would send for this body (used by tests and local tooling).</summary>
    public static string Sign(string appSecret, ReadOnlySpan<byte> rawBody) =>
        Prefix + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), rawBody)).ToLowerInvariant();
}
