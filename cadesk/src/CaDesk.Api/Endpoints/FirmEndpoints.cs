using CaDesk.Api.Auth;
using CaDesk.Api.Firms;
using CaDesk.Domain.Users;

namespace CaDesk.Api.Endpoints;

/// <summary>Sprint 77.3: the firm's own data: full export, and closing the account.</summary>
public static class FirmEndpoints
{
    public static IEndpointRouteBuilder MapFirmEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/firm").WithTags("Firm data & offboarding");

        g.MapGet("/offboarding", (FirmDataService svc) => Results.Ok(new { deletionDays = svc.DeletionDays }))
            .RequirePermission(Perms.SettingsManage);

        // A ZIP of every firm table (JSON lines) and every stored document. Built in a temp file that is
        // deleted when the response has been sent.
        g.MapGet("/export", async (FirmDataService svc, CancellationToken ct) =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"cadesk-export-{Guid.NewGuid():N}.zip");
            var fs = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920,
                FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            try
            {
                await svc.WriteExportAsync(fs, ct);
                fs.Position = 0;
            }
            catch
            {
                await fs.DisposeAsync();
                throw;
            }
            return Results.File(fs, "application/zip", $"cadesk-export-{DateTime.UtcNow:yyyyMMdd-HHmm}.zip");
        }).RequirePermission(Perms.SettingsManage);

        g.MapPost("/close", async (CloseFirmRequest req, FirmDataService svc, CancellationToken ct) =>
            Results.Ok(await svc.CloseAsync(req, ct)))
            .RequirePermission(Perms.SettingsManage);

        return app;
    }
}
