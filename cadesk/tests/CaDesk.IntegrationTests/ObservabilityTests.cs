using System.Net;
using System.Text.Json;
using CaDesk.Api.Observability;
using CaDesk.Application.Documents;
using CaDesk.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CaDesk.IntegrationTests;

/// <summary>Sprint 75.1 & 75.4: OpenTelemetry Prometheus metrics + real DB/storage/ClamAV readiness probes.</summary>
public sealed class ObservabilityTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_ready_checks_database_storage_and_clamav_and_returns_503_when_scanner_down()
    {
        var okRes = await api.Raw().GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

        var okJson = JsonDocument.Parse(await okRes.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("Healthy", okJson.GetProperty("status").GetString());
        var checks = okJson.GetProperty("checks");
        Assert.Equal("Healthy", checks.GetProperty("database").GetProperty("status").GetString());
        Assert.Equal("Healthy", checks.GetProperty("documentStorage").GetProperty("status").GetString());
        Assert.Equal("Healthy", checks.GetProperty("clamav").GetProperty("status").GetString());

        try
        {
            TestVirusScanner.Down = true;
            var failRes = await api.Raw().GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failRes.StatusCode);

            var failJson = JsonDocument.Parse(await failRes.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("Unhealthy", failJson.GetProperty("status").GetString());
            Assert.Equal("Unhealthy", failJson.GetProperty("checks").GetProperty("clamav").GetProperty("status").GetString());
        }
        finally
        {
            TestVirusScanner.Down = false;
        }
    }

    [Fact]
    public async Task Metrics_endpoint_exports_OpenTelemetry_and_background_platform_gauges()
    {
        // Trigger a request so ASP.NET Core HTTP duration histograms exist
        var live = await api.Raw().GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);

        // Execute the owner-role background collector explicitly (not run on scrape)
        var platformDb = api.Services.GetRequiredService<PlatformDb>();
        var metrics = api.Services.GetRequiredService<PlatformMetrics>();
        var scanner = api.Services.GetRequiredService<IVirusScanner>();
        var clock = api.Services.GetRequiredService<TimeProvider>();
        var job = new PlatformMetricsJob(platformDb, metrics, scanner, clock, NullLogger<PlatformMetricsJob>.Instance);
        await job.CollectOnceAsync(CancellationToken.None);

        var scrapeRes = await api.Raw().GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, scrapeRes.StatusCode);
        var body = await scrapeRes.Content.ReadAsStringAsync();

        Assert.Contains("http_server_request_duration_seconds", body);
        Assert.Contains("cadesk_firms_total", body);
        Assert.Contains("cadesk_clients_total", body);
        Assert.Contains("cadesk_notification_outbox_oldest_age_seconds", body);
        Assert.Contains("cadesk_db_connections_active", body);
        Assert.Contains("cadesk_db_connections_max", body);
        Assert.Contains("cadesk_clamav_up", body);
    }
}
