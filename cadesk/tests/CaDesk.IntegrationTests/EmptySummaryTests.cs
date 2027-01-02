using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Application.Clients;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>With nothing recorded there is nothing to score, so a percentage must be empty and never 100.</summary>
public class EmptySummaryTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> NewFirmAsync() => api.WithToken((await api.SignUpAsync("Empty Summary LLP")).AccessToken);

    private static async Task<ClientDto> ClientAsync(HttpClient http, string pan = "AAACB1234F")
    {
        var res = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, "Bharat Manufacturing Ltd", null, null, "Company", new Dictionary<string, string> { ["PAN"] = pan }, null, null, null, null));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<ClientDto>())!;
    }

    [Theory]
    [InlineData("/api/cost-audit/summary", "averageRecordsComplianceScorePct")]
    [InlineData("/api/secretarial-audit/summary", "averageComplianceScore")]
    [InlineData("/api/related-party/summary", "armLengthComplianceRate")]
    [InlineData("/api/fixed-assets/summary", "verificationCompliancePercent")]
    [InlineData("/api/communications/gateway/status", "deliverySuccessRate")]
    public async Task A_new_firm_has_no_percentage(string url, string field)
    {
        var json = await (await NewFirmAsync()).GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(JsonValueKind.Null, json.GetProperty(field).ValueKind);
    }

    [Fact]
    public async Task A_cost_audit_with_no_record_heads_has_no_score()
    {
        var http = await NewFirmAsync();
        var client = await ClientAsync(http);
        var res = await http.PostAsJsonAsync("/api/cost-audit/engagements", new
        {
            clientId = client.Id, engagementReference = "CA-1", financialYear = "2025-26", periodStart = "2025-04-01T00:00:00Z",
            periodEnd = "2026-03-31T00:00:00Z", sectorType = "Regulated", sectorCategory = "DrugsAndPharma",
            costAuditorName = "R. Nair", costAuditorFirmName = "Nair and Co", costAuditorMembershipNo = "12345", costAuditorFirmRegNo = "000123",
            seedDefaultHeads = false,
        });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recordsComplianceScorePct").ValueKind);
        var summary = await http.GetFromJsonAsync<JsonElement>("/api/cost-audit/summary");
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("averageRecordsComplianceScorePct").ValueKind);
    }

    [Fact]
    public async Task Asset_numbers_follow_on_per_client_and_a_used_number_is_refused_by_name()
    {
        var http = await NewFirmAsync();
        var a = await ClientAsync(http);
        var b = await ClientAsync(http, "AAACC1234F");

        async Task<string> NextAsync(Guid clientId) =>
            (await http.GetFromJsonAsync<JsonElement>($"/api/fixed-assets/next-tag?clientId={clientId}&year=2027")).GetProperty("assetTag").GetString()!;
        Task<HttpResponseMessage> AddAsync(Guid clientId, string tag) => http.PostAsJsonAsync("/api/fixed-assets", new
        {
            clientId, assetTag = tag, name = "Lathe", assetClass = "PlantAndMachinery", purchaseDate = "2026-05-01",
            capitalizationDate = "2026-05-01", purchaseCost = 100000, usefulLifeYears = 10, companyDepreciationMethod = "SLM",
            shiftType = "SingleShift", incomeTaxBlockRatePercent = 15,
        });

        Assert.Equal("FA-2027-001", await NextAsync(a.Id));
        (await AddAsync(a.Id, "FA-2027-001")).EnsureSuccessStatusCode();
        (await AddAsync(a.Id, "FA-2027-009")).EnsureSuccessStatusCode();
        (await AddAsync(a.Id, "FA-2026-044")).EnsureSuccessStatusCode();
        (await AddAsync(a.Id, "FA-2027-OLD")).EnsureSuccessStatusCode();
        Assert.Equal("FA-2027-010", await NextAsync(a.Id));
        Assert.Equal("FA-2027-001", await NextAsync(b.Id));

        var clash = await AddAsync(a.Id, "FA-2027-009");
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Contains("FA-2027-009", await clash.Content.ReadAsStringAsync());
    }
}
