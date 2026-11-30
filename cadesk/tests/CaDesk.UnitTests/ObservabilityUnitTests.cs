using CaDesk.Api.Endpoints;
using CaDesk.Api.Observability;
using CaDesk.Infrastructure.Documents;
using Microsoft.AspNetCore.Http;
using Sentry;

namespace CaDesk.UnitTests;

public sealed class ObservabilityUnitTests
{
    [Fact]
    public void PiiScrubber_ScrubsGstinPanAadhaarEmailPhone_WhilePreservingErrorRefsAndGuids()
    {
        var input =
            "Error E-00ABCD1234 for firm 01950a20-1234-7000-8000-000000000001: " +
            "GSTIN 32AAACA1234F1ZJ PAN AAACA1234F Aadhaar 2345 6789 0123 (alt 234567890123) " +
            "email partner@firm.in phone +91 9876543210 / 98765 43210";

        var scrubbed = PiiScrubber.Scrub(input);

        Assert.Contains("E-00ABCD1234", scrubbed);
        Assert.Contains("01950a20-1234-7000-8000-000000000001", scrubbed);
        Assert.DoesNotContain("32AAACA1234F1ZJ", scrubbed);
        Assert.DoesNotContain("AAACA1234F", scrubbed);
        Assert.DoesNotContain("2345 6789 0123", scrubbed);
        Assert.DoesNotContain("234567890123", scrubbed);
        Assert.DoesNotContain("partner@firm.in", scrubbed);
        Assert.DoesNotContain("9876543210", scrubbed);
        Assert.DoesNotContain("98765 43210", scrubbed);
        Assert.Contains("[REDACTED_GSTIN]", scrubbed);
        Assert.Contains("[REDACTED_PAN]", scrubbed);
        Assert.Contains("[REDACTED_AADHAAR]", scrubbed);
        Assert.Contains("[REDACTED_EMAIL]", scrubbed);
        Assert.Contains("[REDACTED_PHONE]", scrubbed);
    }

    [Fact]
    public void SentryConfig_ScrubEvent_RemovesUserPiiHeadersBodyAndSensitiveText()
    {
        var ev = new SentryEvent
        {
            Message = new SentryMessage { Message = "Failed for PAN ABCDE1234F", Formatted = "Email ca@firm.in" },
            Request = new SentryRequest
            {
                Url = "https://app.cadesk.in/api/clients",
                QueryString = "gstin=29ABCDE1234F1Z5",
                Data = "{\"aadhaar\":\"234567890123\"}",
                Cookies = "cadesk_rt=secret",
            },
            User = new SentryUser { Id = "u1", Email = "ca@firm.in", Username = "ca", IpAddress = "10.0.0.5" },
        };
        ev.Request.Headers["Authorization"] = "Bearer abc";
        ev.Request.Headers["X-Test"] = "+91 9876543210";
        ev.SetExtra("detail", "Aadhaar 2345 6789 0123");

        var result = SentryConfig.ScrubEvent(ev);

        Assert.Equal("Failed for PAN [REDACTED_PAN]", result.Message?.Message);
        Assert.Equal("Email [REDACTED_EMAIL]", result.Message?.Formatted);
        Assert.Equal("gstin=[REDACTED_GSTIN]", result.Request?.QueryString);
        Assert.Null(result.Request?.Data);
        Assert.Null(result.Request?.Cookies);
        Assert.DoesNotContain("Bearer", result.Request?.Headers["Authorization"] ?? string.Empty);
        Assert.True(result.Request?.Headers["Authorization"] is "[REDACTED]" or "[Filtered]");
        Assert.Equal("[REDACTED_PHONE]", result.Request?.Headers["X-Test"]);
        Assert.Equal("u1", result.User?.Id);
        Assert.Null(result.User?.Email);
        Assert.Null(result.User?.Username);
        Assert.Null(result.User?.IpAddress);
        Assert.Equal("Aadhaar [REDACTED_AADHAAR]", result.Extra["detail"]);
    }

    [Fact]
    public void ShouldServePrometheusMetrics_AllowsOnlyConfiguredInternalPort()
    {
        var publicCtx = new DefaultHttpContext();
        publicCtx.Connection.LocalPort = 8080;

        var internalCtx = new DefaultHttpContext();
        internalCtx.Connection.LocalPort = 9090;

        Assert.False(SystemEndpoints.ShouldServePrometheusMetrics(publicCtx, 9090));
        Assert.True(SystemEndpoints.ShouldServePrometheusMetrics(internalCtx, 9090));
        Assert.True(SystemEndpoints.ShouldServePrometheusMetrics(publicCtx, 0));
    }

    [Fact]
    public async Task ProbeFileStoreAsync_WritesReadsAndCleansUpProbeObject()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cadesk-probe-test-{Guid.NewGuid():N}");
        try
        {
            var store = new LocalFileStore(dir);
            var ok = await SystemEndpoints.ProbeFileStoreAsync(store, CancellationToken.None);
            Assert.True(ok);
            Assert.Empty(Directory.GetFiles(dir, "*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
