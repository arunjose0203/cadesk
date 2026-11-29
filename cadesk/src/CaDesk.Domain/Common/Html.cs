using System.Globalization;
using System.Net;

namespace CaDesk.Domain.Common;

/// <summary>Shared HTML encoding helper for all server-generated HTML dossiers, letters, and reports.</summary>
public static class Html
{
    public static string E(object? value) =>
        value is null ? string.Empty : WebUtility.HtmlEncode(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
}
