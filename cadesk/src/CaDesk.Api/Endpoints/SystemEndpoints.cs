using System.Diagnostics;
using System.Text;
using CaDesk.Api.Observability;
using CaDesk.Application.Compliance;
using CaDesk.Application.Documents;
using CaDesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CaDesk.Api.Endpoints;

public static class SystemEndpoints
{
    private static readonly DateTime StartTimeUtc = DateTime.UtcNow;
    private static readonly byte[] ProbePayload = Encoding.UTF8.GetBytes("cadesk-readiness-probe");

    internal static object UnhealthyCheck(string publicMessage) =>
        new { status = "Unhealthy", message = publicMessage };

    internal static bool ShouldServePrometheusMetrics(HttpContext ctx, int configuredMetricsPort) =>
        configuredMetricsPort <= 0 || ctx.Connection.LocalPort == configuredMetricsPort;

    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder app)
    {
        // 1. Backward-compatible basic health endpoint
        app.MapGet("/api/health", () => Results.Ok(new
        {
            status = "ok",
            timestamp = DateTime.UtcNow
        })).AllowAnonymous();

        // 2. Backward-compatible basic database health endpoint
        app.MapGet("/api/health/db", async (AppDbContext db, CancellationToken ct) =>
        {
            var canConnect = await db.Database.CanConnectAsync(ct);
            return canConnect
                ? Results.Ok(new { database = "ok", timestamp = DateTime.UtcNow })
                : Results.Problem(statusCode: 503, title: "Database unavailable");
        }).AllowAnonymous();

        // 3. Kubernetes / Docker Liveness Probe: /health/live and /api/health/live
        // Checks that the process is running, responsive, and not deadlocked.
        var livenessHandler = () =>
        {
            var now = DateTime.UtcNow;
            var uptime = now - StartTimeUtc;
            var process = Process.GetCurrentProcess();

            var payload = new
            {
                status = "Healthy",
                check = "liveness",
                timestamp = now,
                uptime = uptime.ToString(@"d\.hh\:mm\:ss"),
                uptimeSeconds = Math.Round(uptime.TotalSeconds, 2),
                processId = Environment.ProcessId,
                memoryWorkingSetMb = Math.Round(process.WorkingSet64 / (1024.0 * 1024.0), 2),
                gcTotalMemoryMb = Math.Round(GC.GetTotalMemory(false) / (1024.0 * 1024.0), 2),
                threadCount = process.Threads.Count,
                framework = Environment.Version.ToString(),
                service = "CaDesk.Api",
                version = typeof(SystemEndpoints).Assembly.GetName().Version?.ToString() ?? "1.0.0"
            };

            return Results.Ok(payload);
        };

        app.MapGet("/health/live", livenessHandler).AllowAnonymous();
        app.MapGet("/api/health/live", livenessHandler).AllowAnonymous();

        // 4. Kubernetes / Docker Readiness Probe: /health/ready and /api/health/ready
        // Checks PostgreSQL connectivity, live file store write/read/delete probe, and ClamAV PING/PONG.
        var readinessHandler = async (IServiceProvider sp, CancellationToken ct) =>
        {
            var probeSw = Stopwatch.StartNew();
            var checks = new Dictionary<string, object>();
            var isReady = true;

            // Check A: Database connectivity
            try
            {
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var canConnect = await db.Database.CanConnectAsync(ct);

                if (canConnect)
                {
                    checks["database"] = new { status = "Healthy", message = "Connected to PostgreSQL" };
                }
                else
                {
                    isReady = false;
                    checks["database"] = UnhealthyCheck("Cannot connect to database");
                }
            }
            catch (Exception ex)
            {
                isReady = false;
                sp.GetService<ILoggerFactory>()?.CreateLogger("CaDesk.Readiness")
                    .LogError(ex, "Database readiness check failed.");
                checks["database"] = UnhealthyCheck("Database connectivity check failed.");
            }

            // Check B: Storage / Document Vault write/read/delete probe
            try
            {
                var fileStore = sp.GetService<IFileStore>();
                if (fileStore is null)
                {
                    isReady = false;
                    checks["documentStorage"] = UnhealthyCheck("Document storage is not configured.");
                }
                else
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(TimeSpan.FromSeconds(5));
                    var ok = await ProbeFileStoreAsync(fileStore, timeout.Token);
                    if (ok)
                    {
                        checks["documentStorage"] = new { status = "Healthy", message = "FileStore write/read probe ok" };
                    }
                    else
                    {
                        isReady = false;
                        checks["documentStorage"] = UnhealthyCheck("Document storage probe returned mismatched data.");
                    }
                }
            }
            catch (Exception ex)
            {
                isReady = false;
                sp.GetService<ILoggerFactory>()?.CreateLogger("CaDesk.Readiness")
                    .LogError(ex, "Document storage readiness check failed.");
                checks["documentStorage"] = UnhealthyCheck("Document storage check failed.");
            }

            // Check C: ClamAV daemon PING/PONG (when scanning is enabled)
            var metrics = sp.GetService<PlatformMetrics>();
            try
            {
                var scanner = sp.GetService<IVirusScanner>();
                if (scanner is null)
                {
                    isReady = false;
                    metrics?.SetClamAvUp(false);
                    checks["clamav"] = UnhealthyCheck("Virus scanner is not configured.");
                }
                else if (!scanner.Enabled)
                {
                    metrics?.SetClamAvUp(true);
                    checks["clamav"] = new { status = "Healthy", message = "Virus scanning disabled (Mode=None)" };
                }
                else
                {
                    var ping = await scanner.PingAsync(ct);
                    if (ping.Outcome == ScanResult.Clean)
                    {
                        metrics?.SetClamAvUp(true);
                        checks["clamav"] = new { status = "Healthy", message = "ClamAV PING/PONG ok" };
                    }
                    else
                    {
                        isReady = false;
                        metrics?.SetClamAvUp(false);
                        checks["clamav"] = UnhealthyCheck("Virus scanner did not respond to PING.");
                    }
                }
            }
            catch (Exception ex)
            {
                isReady = false;
                metrics?.SetClamAvUp(false);
                sp.GetService<ILoggerFactory>()?.CreateLogger("CaDesk.Readiness")
                    .LogError(ex, "ClamAV readiness check failed.");
                checks["clamav"] = UnhealthyCheck("Virus scanner readiness check failed.");
            }

            probeSw.Stop();
            var overallStatus = isReady ? "Healthy" : "Unhealthy";
            var result = new
            {
                status = overallStatus,
                check = "readiness",
                timestamp = DateTime.UtcNow,
                durationMs = Math.Round(probeSw.Elapsed.TotalMilliseconds, 2),
                checks
            };

            return isReady
                ? Results.Ok(result)
                : Results.Json(result, statusCode: StatusCodes.Status503ServiceUnavailable);
        };

        app.MapGet("/health/ready", readinessHandler).AllowAnonymous();
        app.MapGet("/api/health/ready", readinessHandler).AllowAnonymous();

        // 5. Built-in statutory schema versions & annual refresh schedule (Sprint 79.5)
        app.MapGet("/api/system/schemas", (string? period, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var (fy, ay) = StatutorySchemaRegistry.CurrentIndianPeriods(now);
            return Results.Ok(new
            {
                generatedAtUtc = now,
                currentFy = fy,
                currentAy = ay,
                schemas = StatutorySchemaRegistry.GetCatalog(now, period)
            });
        }).AllowAnonymous();

        return app;
    }

    internal static async Task<bool> ProbeFileStoreAsync(IFileStore store, CancellationToken ct)
    {
        var probeKey = $"00000000000000000000000000000000/1970/01/{Guid.NewGuid():N}";
        try
        {
            await using var writeStream = new MemoryStream(ProbePayload, writable: false);
            await store.SaveAsync(probeKey, writeStream, ct);

            await using var readStream = await store.OpenAsync(probeKey, ct);
            if (readStream is null) return false;

            using var ms = new MemoryStream();
            await readStream.CopyToAsync(ms, ct);
            return ms.ToArray().AsSpan().SequenceEqual(ProbePayload);
        }
        finally
        {
            try { await store.DeleteAsync(probeKey, CancellationToken.None); }
            catch { /* best-effort probe cleanup */ }
        }
    }
}
