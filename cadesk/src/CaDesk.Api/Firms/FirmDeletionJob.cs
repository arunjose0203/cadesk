using CaDesk.Api.Auth;
using CaDesk.Application.Documents;
using CaDesk.Infrastructure.Persistence;

namespace CaDesk.Api.Firms;

/// <summary>
/// Sprint 77.3: every hour, erases closed firms whose DPA window (Offboarding:DeletionDays) has passed:
/// all their rows (purge_firm_data), then their stored files, then a confirmation email to the partners.
/// Set Offboarding:PurgeEnabled=false to only log what is due (for example while a restore drill is running).
/// </summary>
public sealed class FirmDeletionJob(
    IServiceScopeFactory scopes,
    PlatformDb platform,
    IFileStore files,
    IConfiguration config,
    TimeProvider clock,
    ILogger<FirmDeletionJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);   // let start-up (migrations) finish first
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Firm deletion run failed"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Returns how many firms were erased.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var due = await platform.FirmsDueForDeletionAsync(clock.GetUtcNow(), ct);
        if (due.Count == 0) return 0;

        if (!config.GetValue("Offboarding:PurgeEnabled", true))
        {
            foreach (var f in due)
                log.LogWarning("Closed firm {Firm} ({Name}) is due for deletion since {Due:u}, but Offboarding:PurgeEnabled is false",
                    f.FirmId, f.Name, f.DeletionDueAt);
            return 0;
        }

        var erased = 0;
        foreach (var firm in due)
        {
            try
            {
                // read what the rows point at before the rows are gone
                var keys = await platform.FirmStorageKeysAsync(firm.FirmId, ct);
                var partners = await platform.PartnerEmailsAsync(firm.FirmId, ct);

                var deleted = await platform.PurgeFirmAsync(firm, keys.Count, partners, ct);

                // files after rows: a failure here leaves an orphan file (logged), never a row pointing at nothing
                var filesFailed = 0;
                foreach (var key in keys)
                {
                    try { await files.DeleteAsync(key, ct); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        filesFailed++;
                        log.LogError(ex, "Could not delete stored file {Key} of erased firm {Firm}", key, firm.FirmId);
                    }
                }

                await using (var scope = scopes.CreateAsyncScope())
                {
                    var mail = scope.ServiceProvider.GetRequiredService<TransactionalEmailSender>();
                    var now = clock.GetUtcNow().UtcDateTime;
                    foreach (var to in partners)
                        await mail.SendFirmDeletedAsync(to, firm.Name, now, keys.Count - filesFailed, ct);
                }

                log.LogWarning("Erased closed firm {Firm} ({Name}): rows {Rows}; files {Files} ({Failed} failed)",
                    firm.FirmId, firm.Name, deleted, keys.Count, filesFailed);
                erased++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Erasing closed firm {Firm} failed; it will be retried next hour", firm.FirmId);   // one firm never stops the others
            }
        }
        return erased;
    }
}
