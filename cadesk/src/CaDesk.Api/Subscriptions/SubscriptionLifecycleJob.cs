using CaDesk.Application.Subscriptions;
using CaDesk.Domain.Subscriptions;
using CaDesk.Infrastructure.Persistence;

namespace CaDesk.Api.Subscriptions;

/// <summary>
/// Periodically sends idempotent 7-, 3-, and 1-day trial-ending reminders for active trial firms.
/// Uses TimeProvider + PlatformOpsDb + IServiceScopeFactory so each milestone fires at most once cleanly.
/// </summary>
public sealed class SubscriptionLifecycleJob(
    PlatformOpsDb opsDb,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<SubscriptionLifecycleJob> log) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try
                {
                    await RunTrialRemindersAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogError(ex, "Subscription lifecycle trial-reminder pass failed.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal graceful shutdown
        }
    }

    public async Task<int> RunTrialRemindersAsync(CancellationToken ct = default)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var candidates = await opsDb.GetTrialReminderCandidatesAsync(nowUtc, ct);
        var sentCount = 0;

        foreach (var candidate in candidates)
        {
            if (candidate.TrialEndsAt <= nowUtc) continue;

            var daysRemaining = SubscriptionEngine.GetTrialDaysRemaining(candidate.TrialEndsAt, nowUtc);
            int? milestone = daysRemaining switch
            {
                <= 1 when candidate.Reminder1dSentAt is null => 1,
                <= 3 when candidate.Reminder3dSentAt is null => 3,
                <= 7 when candidate.Reminder7dSentAt is null => 7,
                _ => null
            };

            if (milestone is null) continue;

            if (!await opsDb.TryClaimTrialReminderAsync(candidate.FirmId, milestone.Value, candidate.TrialEndsAt, nowUtc, ct))
                continue;

            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var notifier = scope.ServiceProvider.GetRequiredService<ISubscriptionNotifier>();
                await notifier.SendTrialExpiryReminderAsync(
                    candidate.FirmId, candidate.FirmName, milestone.Value, candidate.TrialEndsAt, ct);
                sentCount++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Failed delivering {Days}d trial reminder for firm {FirmId}",
                    milestone.Value, candidate.FirmId);
            }
        }

        return sentCount;
    }
}
