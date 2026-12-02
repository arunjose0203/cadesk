using CaDesk.Api.Auth;
using CaDesk.Application.Abstractions;

namespace CaDesk.Api;

/// <summary>
/// What an endpoint may tell the client about an exception (Sprint 76.4). Messages written by CaDesk's own code
/// ("Client not found", "Notice is already closed") are shown; anything thrown by EF Core, Npgsql or the framework
/// can carry table, constraint or query details, so the client gets a fixed sentence instead.
/// </summary>
public static class ApiErrors
{
    public const string Generic = "The request could not be completed. Check the details and try again.";

    public static string Safe(Exception ex) => ex switch
    {
        RequestValidationException or BusinessRuleException or AuthFailedException => ex.Message,
        _ when ThrownByCaDesk(ex) => ex.Message,
        _ => Generic,
    };

    /// <summary>True when our own code threw it, not EF Core, Npgsql or the framework.</summary>
    public static bool ThrownByCaDesk(Exception ex) =>
        ex.TargetSite?.DeclaringType?.FullName?.StartsWith("CaDesk.", StringComparison.Ordinal) == true;
}
