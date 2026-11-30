using System.Diagnostics.Metrics;
using CaDesk.Application.Documents;
using CaDesk.Infrastructure.Persistence;

namespace CaDesk.Api.Observability;

/// <summary>
/// Holds platform-wide OpenTelemetry gauges updated on a background schedule as the owner role (Sprint 75.1),
/// rather than executing cross-tenant queries on every Prometheus scrape.
/// </summary>
public sealed class PlatformMetrics : IDisposable
{
    public const string MeterName = "CaDesk.Platform";

    private readonly Meter _meter = new(MeterName, "1.0.0");
    private long _activeFirms;
    private long _activeClients;
    private double _outboxOldestAgeSeconds;
    private long _dbActiveConnections;
    private long _dbMaxConnections = 1;
    private long _clamAvUp = 1;
    private long _lastCollectedUnixSeconds;

    public PlatformMetrics()
    {
        _meter.CreateObservableGauge("cadesk_firms_total", () => Volatile.Read(ref _activeFirms),
            description: "Active and trial CA firms in CaDesk.");
        _meter.CreateObservableGauge("cadesk_clients_total", () => Volatile.Read(ref _activeClients),
            description: "Non-deleted clients across active firms.");
        _meter.CreateObservableGauge("cadesk_notification_outbox_oldest_age_seconds",
            () => Volatile.Read(ref _outboxOldestAgeSeconds),
            unit: "s",
            description: "Age in seconds of the oldest overdue queued notification.");
        _meter.CreateObservableGauge("cadesk_db_connections_active", () => Volatile.Read(ref _dbActiveConnections),
            description: "Active PostgreSQL connections for the CaDesk database.");
        _meter.CreateObservableGauge("cadesk_db_connections_max", () => Volatile.Read(ref _dbMaxConnections),
            description: "PostgreSQL max_connections setting.");
        _meter.CreateObservableGauge("cadesk_clamav_up", () => Volatile.Read(ref _clamAvUp),
            description: "1 when ClamAV responds to PING (or scanning is disabled), 0 when unreachable.");
        _meter.CreateObservableGauge("cadesk_metrics_last_collected_timestamp_seconds",
            () => Volatile.Read(ref _lastCollectedUnixSeconds),
            unit: "s",
            description: "Unix timestamp of the last successful background platform metrics collection.");
    }

    public void UpdateDatabaseMetrics(PlatformMetricsSnapshot snapshot, DateTimeOffset now)
    {
        Volatile.Write(ref _activeFirms, snapshot.ActiveFirms);
        Volatile.Write(ref _activeClients, snapshot.ActiveClients);
        Volatile.Write(ref _outboxOldestAgeSeconds, snapshot.OutboxOldestAgeSeconds);
        Volatile.Write(ref _dbActiveConnections, snapshot.DbActiveConnections);
        Volatile.Write(ref _dbMaxConnections, snapshot.DbMaxConnections);
        Volatile.Write(ref _lastCollectedUnixSeconds, now.ToUnixTimeSeconds());
    }

    public void SetClamAvUp(bool up) => Volatile.Write(ref _clamAvUp, up ? 1 : 0);

    public void Dispose() => _meter.Dispose();
}

/// <summary>
/// Periodically computes firm/client counts, outbox lag, DB connection utilization, and ClamAV status
/// so Prometheus scrapes remain constant-time and never query tenant tables directly (Sprint 75.1).
/// </summary>
public sealed class PlatformMetricsJob(
    PlatformDb platform,
    PlatformMetrics metrics,
    IVirusScanner scanner,
    TimeProvider clock,
    ILogger<PlatformMetricsJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            await CollectOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task CollectOnceAsync(CancellationToken ct)
    {
        try
        {
            var snapshot = await platform.CollectMetricsAsync(ct);
            metrics.UpdateDatabaseMetrics(snapshot, clock.GetUtcNow());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Background platform metrics collection failed.");
        }

        try
        {
            var scan = await scanner.PingAsync(ct);
            metrics.SetClamAvUp(!scanner.Enabled || scan.Outcome == ScanResult.Clean);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            metrics.SetClamAvUp(false);
            log.LogWarning(ex, "Background ClamAV ping failed.");
        }
    }
}
