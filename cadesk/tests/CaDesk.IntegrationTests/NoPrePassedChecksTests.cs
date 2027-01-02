using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Application.Clients;

namespace CaDesk.IntegrationTests;

/// <summary>A check counts as passed only when a person says so. Leaving it out of the request must never pass it.</summary>
public class NoPrePassedChecksTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Http, Guid ClientId)> StartAsync()
    {
        var http = api.WithToken((await api.SignUpAsync("Checks LLP")).AccessToken);
        var res = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, "Malabar Spices Pvt Ltd", null, null, "Company", new Dictionary<string, string> { ["PAN"] = "AAACB1234F" }, null, null, null, null));
        res.EnsureSuccessStatusCode();
        return (http, (await res.Content.ReadFromJsonAsync<ClientDto>())!.Id);
    }

    private static async Task<JsonElement> OkAsync(Task<HttpResponseMessage> call)
    {
        var res = await call;
        Assert.True(res.IsSuccessStatusCode, $"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string> RefusedAsync(Task<HttpResponseMessage> call, HttpStatusCode expected)
    {
        var res = await call;
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == expected, $"{res.StatusCode}: {body}");
        return body;
    }

    [Fact]
    public async Task Kyc_sanctions_and_adverse_media_are_not_cleared_unless_someone_says_so()
    {
        var (http, clientId) = await StartAsync();
        var kyc = await OkAsync(http.PostAsJsonAsync("/api/kyc", new { clientId }));
        Assert.False(kyc.GetProperty("sanctionsCheckCleared").GetBoolean());
        Assert.False(kyc.GetProperty("adverseMediaCheckCleared").GetBoolean());
    }

    [Fact]
    public async Task A_company_needs_its_own_roc_and_a_new_directors_kyc_is_pending()
    {
        var (http, clientId) = await StartAsync();
        object Company(string? roc) => new
        {
            clientId, cin = "U74999KL2018PTC123456", companyName = "Malabar Spices Pvt Ltd", authorizedCapital = 100000, paidUpCapital = 100000,
            registeredOfficeAddress = "MG Road, Kochi", rocJurisdiction = roc, incorporationDate = "2018-04-01",
        };
        Assert.Contains("RoC", await RefusedAsync(http.PostAsJsonAsync("/api/mca/companies", Company(null)), HttpStatusCode.BadRequest));
        var company = await OkAsync(http.PostAsJsonAsync("/api/mca/companies", Company("RoC-Ernakulam")));
        var director = await OkAsync(http.PostAsJsonAsync("/api/mca/directors", new
        {
            companyId = company.GetProperty("id").GetGuid(), din = "01234567", directorName = "A. Menon", appointmentDate = "2018-04-01",
        }));
        Assert.Equal("Pending", director.GetProperty("dir3KycStatus").GetString());
    }

    [Fact]
    public async Task An_audit_report_makes_no_statutory_statement_and_cannot_be_issued_until_the_partner_confirms_them()
    {
        var (http, clientId) = await StartAsync();
        var eng = await OkAsync(http.PostAsJsonAsync("/api/audit/engagements", new { clientId, financialYear = "2025-26", auditType = "statutory", title = "Statutory audit", benchmarkType = "revenue", benchmarkAmount = 10000000 }));
        var url = $"/api/audit/engagements/{eng.GetProperty("id").GetGuid()}/auditor-report";
        var report = await OkAsync(http.PostAsJsonAsync($"{url}/generate", new { }));
        Assert.Equal("", report.GetProperty("placeOfSignature").GetString());
        Assert.Equal("NotReviewed", report.GetProperty("rule11_g_AuditTrailStatus").GetString());
        Assert.False(report.GetProperty("clause143_3_b_ProperBooksKept").GetBoolean());

        async Task<string> HtmlAsync() => (await http.GetFromJsonAsync<JsonElement>($"{url}/export-html")).GetProperty("htmlContent").GetString()!;
        var draft = await HtmlAsync();
        Assert.Contains("NOT FOR SIGNING", draft);
        Assert.DoesNotContain("proper books of account as required by law have been kept", draft);
        Assert.DoesNotContain("Mumbai", draft);

        var id = report.GetProperty("id").GetGuid();
        var issue = new { udin = "26045678AAAA998877", reportDate = "2026-07-20" };
        Assert.Contains("not confirmed", await RefusedAsync(http.PostAsJsonAsync($"/api/audit/auditor-reports/{id}/issue-udin", issue), HttpStatusCode.Conflict));

        object Statements(string place, string? explanation) => new
        {
            placeOfSignature = place, informationObtained = true, properBooksKept = false, agreesWithBooks = true, compliesWithStandards = true,
            directorsDisqualified = false, controlsReportAttached = true, caroReportAttached = false, explanation,
            pendingLitigations = "None.", foreseeableLosses = "None.", iepfTransfers = "None due.", intermediaryFunds = "None.", dividendCompliance = "No dividend.",
            auditTrailStatus = "SoftwareLackedAuditTrailFeature", auditTrailRemarks = "The software had no edit log.",
        };
        var put = $"/api/audit/auditor-reports/{id}/statements";
        await RefusedAsync(http.PutAsJsonAsync(put, new { placeOfSignature = "Kochi" }), HttpStatusCode.BadRequest); // every question needs an answer
        await RefusedAsync(http.PutAsJsonAsync(put, Statements("", "Stock records were missing.")), HttpStatusCode.BadRequest);
        await RefusedAsync(http.PutAsJsonAsync(put, Statements("Kochi", null)), HttpStatusCode.BadRequest); // a "no" has to be explained
        await OkAsync(http.PutAsJsonAsync(put, Statements("Kochi", "Stock records were missing.")));
        await OkAsync(http.PostAsJsonAsync($"/api/audit/auditor-reports/{id}/issue-udin", issue));

        var final = await HtmlAsync();
        Assert.DoesNotContain("NOT FOR SIGNING", final);
        Assert.Contains("have not been kept", final);
        Assert.Contains("Stock records were missing.", final);
        Assert.Contains("The software had no edit log.", final);
        Assert.Contains("Place: Kochi", final);
    }

    [Fact]
    public async Task A_treaty_rate_applies_only_after_the_documents_are_marked_as_checked()
    {
        var (http, clientId) = await StartAsync();
        var a = await OkAsync(http.PostAsJsonAsync("/api/foreign-remittance/assessments", new
        {
            clientId, financialYear = "2025-26", remitterPan = "AAACB1234F", remitterName = "Malabar Spices Pvt Ltd", beneficiaryName = "Acme GmbH",
            beneficiaryCountry = "Germany", remittanceCurrency = "EUR", foreignAmount = 10000, exchangeRate = 90, proposedRemittanceDate = "2025-08-01T00:00:00Z",
            isChargeableToTax = true, domesticTaxRate = 20, cessRate = 4, treatyBenefitClaimed = true, treatyTaxRate = 10, invoiceNumber = "INV-7",
        }));
        var id = a.GetProperty("id").GetGuid();
        Assert.Equal(20.8m, a.GetProperty("finalWithholdingRate").GetDecimal());
        Assert.All(a.GetProperty("checklist").EnumerateArray(), c => Assert.Equal("Pending", c.GetProperty("status").GetString()));

        foreach (var item in a.GetProperty("checklist").EnumerateArray().Where(c => c.GetProperty("itemCode").GetString() is "TRC" or "FORM_10F" or "NO_PE" or "BENEFICIAL_OWNER"))
            await OkAsync(http.PutAsJsonAsync($"/api/foreign-remittance/assessments/{id}/checklist/{item.GetProperty("id").GetGuid()}", new { status = "Verified", verificationNotes = "Seen." }));

        a = await http.GetFromJsonAsync<JsonElement>($"/api/foreign-remittance/assessments/{id}");
        Assert.True(a.GetProperty("hasTrc").GetBoolean());
        Assert.Equal(10m, a.GetProperty("finalWithholdingRate").GetDecimal());
    }

    [Fact]
    public async Task A_branch_cannot_send_returns_without_saying_what_its_report_was()
    {
        var (http, clientId) = await StartAsync();
        var eng = await OkAsync(http.PostAsJsonAsync("/api/branchaudit/engagements", new { clientId, financialYear = "2025-26", title = "Branch audit" }));
        var url = $"/api/branchaudit/engagements/{eng.GetProperty("id").GetGuid()}/branches";
        var branch = await OkAsync(http.PostAsJsonAsync(url, new { branchCode = "BR-01", branchName = "Kochi" }));
        Assert.Equal("Pending", branch.GetProperty("branchReportType").GetString());
        var token = await OkAsync(http.PostAsJsonAsync($"{url}/{branch.GetProperty("id").GetGuid()}/generate-token", new { }));
        await RefusedAsync(http.PostAsJsonAsync("/api/branchaudit/portal/submit", new { token = token.GetProperty("rawToken").GetString(), branchReportType = "Pending" }), HttpStatusCode.BadRequest);
    }
}
