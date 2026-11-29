using CaDesk.Infrastructure.Persistence;

namespace CaDesk.Api.Ops;

/// <summary>
/// Server-side operator CLI commands executed with the owner database role (never exposed over HTTP).
/// Usage:
///   dotnet CaDesk.Api.dll ops set-plan --firm &lt;uuid&gt; --tier &lt;STARTER|GROWTH|ENTERPRISE&gt;
///   dotnet CaDesk.Api.dll ops reset-mfa --firm &lt;uuid&gt; --email &lt;user-email&gt;
/// </summary>
public static class OpsCli
{
    public static bool IsOpsCommand(string[] args) =>
        args.Length > 0 && args[0].Equals("ops", StringComparison.OrdinalIgnoreCase);

    public static bool TryParseSetPlanArgs(string[] args, out Guid firmId, out string tier, out string error)
    {
        firmId = Guid.Empty;
        tier = string.Empty;
        error = string.Empty;

        if (args.Length < 2 || !args[0].Equals("ops", StringComparison.OrdinalIgnoreCase) ||
            !args[1].Equals("set-plan", StringComparison.OrdinalIgnoreCase))
        {
            error = "Unknown ops command. Usage: ops set-plan --firm <uuid> --tier <STARTER|GROWTH|ENTERPRISE>";
            return false;
        }

        string? firmRaw = null;
        string? tierRaw = null;
        for (var i = 2; i < args.Length; i++)
        {
            if (args[i] == "--firm" && i + 1 < args.Length) firmRaw = args[++i];
            else if (args[i] == "--tier" && i + 1 < args.Length) tierRaw = args[++i];
        }

        if (string.IsNullOrWhiteSpace(firmRaw) || !Guid.TryParse(firmRaw, out firmId) || firmId == Guid.Empty)
        {
            error = "Missing or invalid --firm <uuid>.";
            return false;
        }

        var normalized = (tierRaw ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized is not ("STARTER" or "GROWTH" or "ENTERPRISE"))
        {
            error = $"Invalid --tier '{tierRaw}'. CLI supports STARTER, GROWTH, or ENTERPRISE only (use SQL for DEMO/DEV/INTERNAL).";
            return false;
        }

        tier = normalized;
        return true;
    }

    public static bool TryParseResetMfaArgs(string[] args, out Guid firmId, out string email, out string error)
    {
        firmId = Guid.Empty;
        email = string.Empty;
        error = string.Empty;

        if (args.Length < 2 || !args[0].Equals("ops", StringComparison.OrdinalIgnoreCase) ||
            !args[1].Equals("reset-mfa", StringComparison.OrdinalIgnoreCase))
        {
            error = "Unknown ops command. Usage: ops reset-mfa --firm <uuid> --email <user-email>";
            return false;
        }

        string? firmRaw = null;
        string? emailRaw = null;
        for (var i = 2; i < args.Length; i++)
        {
            if (args[i] == "--firm" && i + 1 < args.Length) firmRaw = args[++i];
            else if (args[i] == "--email" && i + 1 < args.Length) emailRaw = args[++i];
        }

        if (string.IsNullOrWhiteSpace(firmRaw) || !Guid.TryParse(firmRaw, out firmId) || firmId == Guid.Empty)
        {
            error = "Missing or invalid --firm <uuid>.";
            return false;
        }

        var trimmedEmail = (emailRaw ?? string.Empty).Trim();
        if (!Auth.AuthService.LooksLikeEmail(trimmedEmail))
        {
            error = $"Missing or invalid --email '{emailRaw}'.";
            return false;
        }

        email = trimmedEmail;
        return true;
    }

    public static async Task<int> RunAsync(string[] args, IConfiguration config, CancellationToken ct = default)
    {
        if (args.Length < 2 || !IsOpsCommand(args))
        {
            Console.Error.WriteLine("Usage: ops <set-plan|reset-mfa> ...");
            return 1;
        }

        var sub = args[1].ToLowerInvariant();
        if (sub is not ("set-plan" or "reset-mfa"))
        {
            Console.Error.WriteLine($"Unknown ops subcommand '{args[1]}'. Expected: set-plan, reset-mfa.");
            return 1;
        }

        var ownerCs = config.GetConnectionString("Owner");
        var appCs = config.GetConnectionString("App") ?? ownerCs;
        if (string.IsNullOrWhiteSpace(ownerCs))
        {
            Console.Error.WriteLine("ConnectionStrings:Owner is required to run operator commands.");
            return 1;
        }

        var db = new PlatformDb(new DatabaseOptions
        {
            AppConnectionString = appCs!,
            OwnerConnectionString = ownerCs,
            MigrateOnStartup = false,
        });

        if (sub == "set-plan")
        {
            if (!TryParseSetPlanArgs(args, out var firmId, out var tier, out var parseError))
            {
                Console.Error.WriteLine(parseError);
                return 1;
            }
            var updated = await db.SetPlanAsync(firmId, tier, allowUnrestricted: false, ct);
            if (!updated)
            {
                Console.Error.WriteLine($"Firm {firmId} was not found.");
                return 2;
            }
            Console.WriteLine($"Updated firm {firmId} plan to {tier} (owner role).");
            return 0;
        }

        if (!TryParseResetMfaArgs(args, out var mfaFirmId, out var email, out var mfaErr))
        {
            Console.Error.WriteLine(mfaErr);
            return 1;
        }

        var (userFound, hadMfa) = await db.ResetUserMfaAsync(mfaFirmId, email, ct);
        if (!userFound)
        {
            Console.Error.WriteLine($"Active user '{email}' was not found in firm {mfaFirmId}.");
            return 2;
        }
        Console.WriteLine(hadMfa
            ? $"Cleared two-step sign-in (user_mfa) for {email} in firm {mfaFirmId} and recorded audit entry."
            : $"User {email} in firm {mfaFirmId} had no MFA enrollment; recorded audit entry.");
        return 0;
    }
}
