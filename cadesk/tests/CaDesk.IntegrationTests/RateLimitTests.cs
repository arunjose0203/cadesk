using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CaDesk.Api.Auth;
using CaDesk.Application.LedgerSync;
using CaDesk.Domain.LedgerSync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CaDesk.IntegrationTests;

/// <summary>
/// The API with tiny rate limits, so the 429s can be seen (Sprint 76.2). The normal <see cref="ApiFactory"/> raises
/// every limit; this one lowers them for its own host only and puts the high values back when it is disposed.
/// </summary>
public sealed class LowLimitApiFactory : WebApplicationFactory<Program>
{
    private static readonly string[] Lowered = ["PublicPerMinute", "AgentPerMinute", "PerUserPerMinute"];

    public LowLimitApiFactory()
    {
        // settings are read by WebApplication.CreateBuilder, so they must be environment variables (see ApiFactory)
        Environment.SetEnvironmentVariable("ConnectionStrings__App", ApiFactory.AppCs);
        Environment.SetEnvironmentVariable("ConnectionStrings__Owner", ApiFactory.OwnerCs);
        Environment.SetEnvironmentVariable("Jwt__SigningKey", "test-only-signing-key-32-chars-minimum-0123456789");
        Environment.SetEnvironmentVariable("Observability__MetricsPort", "0");
        Environment.SetEnvironmentVariable("RateLimits__PublicPerMinute", "2");
        Environment.SetEnvironmentVariable("RateLimits__AgentPerMinute", "2");
        Environment.SetEnvironmentVariable("RateLimits__PerUserPerMinute", "3");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(s =>
            s.AddSingleton<CaDesk.Application.Documents.IVirusScanner, TestVirusScanner>());
    }

    public HttpClient Https() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
    });

    public override async ValueTask DisposeAsync()
    {
        foreach (var key in Lowered) Environment.SetEnvironmentVariable("RateLimits__" + key, "100000");
        await base.DisposeAsync();
    }
}

public class RateLimitTests(LowLimitApiFactory api) : IClassFixture<LowLimitApiFactory>
{
    [Fact]
    public async Task Public_anonymous_route_returns_429_past_the_limit()
    {
        var http = api.Https();
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/legal/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/legal/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await http.GetAsync("/api/legal/documents")).StatusCode);
    }

    [Fact]
    public async Task Sync_agent_route_returns_429_past_the_limit()
    {
        var http = api.Https();
        http.DefaultRequestHeaders.Add(LedgerSyncService.AgentTokenHeader, "ca_sync_not_a_real_token");
        var body = new AgentHeartbeatRequest("", AgentSyncStatus.Connected, null);
        for (var i = 0; i < 2; i++)
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await http.PostAsJsonAsync("/api/ledger-sync/agents/heartbeat", body)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await http.PostAsJsonAsync("/api/ledger-sync/agents/heartbeat", body)).StatusCode);
    }

    [Fact]
    public async Task Signed_in_user_shares_one_limit_across_routes()
    {
        var token = api.Services.GetRequiredService<TokenIssuer>()
            .Issue(Guid.NewGuid(), Guid.NewGuid(), ["Partner"], TestData.AllPermissions);
        var http = api.Https();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // different routes, one budget (3 per minute in this host)
        foreach (var path in new[] { "/api/health", "/api/auth/me", "/api/health/live" })
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await http.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await http.GetAsync("/api/health")).StatusCode);

        // a different user is not affected
        var other = api.Services.GetRequiredService<TokenIssuer>()
            .Issue(Guid.NewGuid(), Guid.NewGuid(), ["Partner"], TestData.AllPermissions);
        var otherHttp = api.Https();
        otherHttp.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await otherHttp.GetAsync("/api/health")).StatusCode);
    }
}
