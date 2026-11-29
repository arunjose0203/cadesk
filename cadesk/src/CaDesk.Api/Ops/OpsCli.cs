using CaDesk.Infrastructure.Persistence;

namespace CaDesk.Api.Ops;

/// <summary>
/// Server-side operator CLI commands executed with the owner database role (never exposed over HTTP).
/// Usage: dotnet CaDesk.Api.dll ops set-plan --firm &lt;uuid&gt; --tier &lt;STARTER|GROWTH|ENTERPRISE&gt;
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

    public static async Task<int> RunAsync(string[] args, IConfiguration config, CancellationToken ct = default)
    {
        if (!TryParseSetPlanArgs(args, out var firmId, out var tier, out var parseError))
        {
            Console.Error.WriteLine(parseError);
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

        var updated = await db.SetPlanAsync(firmId, tier, allowUnrestricted: false, ct);
        if (!updated)
        {
            Console.Error.WriteLine($"Firm {firmId} was not found.");
            return 2;
        }

        Console.WriteLine($"Updated firm {firmId} plan to {tier} (owner role).");
        return 0;
    }
}
