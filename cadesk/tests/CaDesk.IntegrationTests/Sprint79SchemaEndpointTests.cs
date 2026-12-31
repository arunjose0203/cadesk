using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CaDesk.IntegrationTests;

/// <summary>
/// Sprint 79.5 integration test: verifies anonymous GET /api/system/schemas returns
/// the statutory schema catalog with accurate currency/staleness evaluation.
/// </summary>
public sealed class Sprint79SchemaEndpointTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _api;

    public Sprint79SchemaEndpointTests(ApiFactory api) => _api = api;

    [Fact]
    public async Task System_schemas_endpoint_returns_catalog_and_flags_future_assessment_year()
    {
        using var client = _api.CreateClient();

        var defaultResp = await client.GetAsync("/api/system/schemas");
        Assert.Equal(HttpStatusCode.OK, defaultResp.StatusCode);

        var defaultJson = await defaultResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(defaultJson.TryGetProperty("currentFy", out var fyProp));
        Assert.True(defaultJson.TryGetProperty("currentAy", out var ayProp));
        Assert.False(string.IsNullOrWhiteSpace(fyProp.GetString()));
        Assert.False(string.IsNullOrWhiteSpace(ayProp.GetString()));

        var schemas = defaultJson.GetProperty("schemas").EnumerateArray().ToList();
        Assert.Contains(schemas, s => s.GetProperty("key").GetString() == "ITR-1");
        Assert.Contains(schemas, s => s.GetProperty("key").GetString() == "FORM-3CD");
        Assert.Contains(schemas, s => s.GetProperty("key").GetString() == "TDS-FVU");
        Assert.Contains(schemas, s => s.GetProperty("key").GetString() == "GSTR-1");
        Assert.Contains(schemas, s => s.GetProperty("key").GetString() == "GSTR-9");
        Assert.Contains(schemas, s => s.GetProperty("key").GetString() == "CALENDAR");

        // Requesting AY 2027-28 (Income-tax Act, 2025 transition year) marks AY 2026-27 schemas stale
        var futureResp = await client.GetAsync("/api/system/schemas?period=AY%202027-28");
        Assert.Equal(HttpStatusCode.OK, futureResp.StatusCode);

        var futureJson = await futureResp.Content.ReadFromJsonAsync<JsonElement>();
        var futureSchemas = futureJson.GetProperty("schemas").EnumerateArray().ToList();
        var itr1Future = futureSchemas.Single(s => s.GetProperty("key").GetString() == "ITR-1");
        Assert.True(itr1Future.GetProperty("isStale").GetBoolean());
        Assert.Contains("AY 2027-28", itr1Future.GetProperty("warning").GetString());

        var gstr9Future = futureSchemas.Single(s => s.GetProperty("key").GetString() == "GSTR-9");
        Assert.True(gstr9Future.GetProperty("isStale").GetBoolean());
    }
}
