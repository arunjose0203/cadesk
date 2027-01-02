using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Application.Clients;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>The API must not score, certify or save a claim that nobody has entered or checked.</summary>
public class NoUnprovenClaimsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> NewFirmAsync() => api.WithToken((await api.SignUpAsync("Evidence LLP")).AccessToken);

    private static async Task<Guid> ClientAsync(HttpClient http)
    {
        var res = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, "Bharat Manufacturing Ltd", null, null, "Company", new Dictionary<string, string> { ["PAN"] = "AAACB1234F" }, null, null, null, null));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<ClientDto>())!.Id;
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

    private static object CostAudit(Guid clientId, string? auditor = "R. Nair", bool seed = true) => new
    {
        clientId, engagementReference = "CA-1", financialYear = "2025-26", periodStart = "2025-04-01T00:00:00Z", periodEnd = "2026-03-31T00:00:00Z",
        sectorType = "Regulated", sectorCategory = "DrugsAndPharma", costAuditorName = auditor, costAuditorFirmName = "Nair and Co",
        costAuditorMembershipNo = "12345", costAuditorFirmRegNo = "000123", seedDefaultHeads = seed, auditStatus = "Draft", auditorOpinion = "Unmodified",
    };

    [Fact]
    public async Task A_secretarial_audit_has_no_score_and_cannot_be_certified_until_every_item_is_reviewed()
    {
        var http = await NewFirmAsync();
        var clientId = await ClientAsync(http);
        var eng = await OkAsync(http.PostAsJsonAsync("/api/secretarial-audit/engagements", new
        {
            clientId, engagementReference = "SA-1", title = "Secretarial audit", financialYear = "2025-26", auditPeriodStart = "2025-04-01T00:00:00Z",
            auditPeriodEnd = "2026-03-31T00:00:00Z", cin = "U74999KL2018PLC123456", companyType = "ListedPublic", auditorName = "A. Menon",
            auditorFirmName = "Menon and Co", membershipType = "FCS", membershipNumber = "1234", certificateOfPracticeNumber = "5678", peerReviewCertificateNumber = "PR-1",
        }));
        var url = $"/api/secretarial-audit/engagements/{eng.GetProperty("id").GetGuid()}";
        Assert.Equal(JsonValueKind.Null, eng.GetProperty("overallComplianceScore").ValueKind);
        Assert.DoesNotContain("Registered Office Address", eng.GetProperty("formMR3ReportText").GetString());

        var certify = new { udin = "F007766B0009876543", certifiedBy = "A. Menon" };
        Assert.Contains("not reviewed", await RefusedAsync(http.PostAsJsonAsync($"{url}/certify", certify), HttpStatusCode.Conflict));

        var items = (await http.GetFromJsonAsync<JsonElement>($"{url}/checklist")).EnumerateArray()
            .Select(i => new { id = i.GetProperty("id").GetGuid(), complianceStatus = "Complied", auditorRemarks = "Seen", isQualification = false, deviationRisk = "None" }).ToList();
        await OkAsync(http.PostAsJsonAsync($"{url}/checklist/batch", new { items }));
        Assert.Equal(100m, (await OkAsync(http.PostAsJsonAsync($"{url}/certify", certify))).GetProperty("overallComplianceScore").GetDecimal());
    }

    [Fact]
    public async Task A_cost_audit_has_no_score_and_cannot_be_certified_by_any_route_until_reviewed()
    {
        var http = await NewFirmAsync();
        var clientId = await ClientAsync(http);
        var eng = await OkAsync(http.PostAsJsonAsync("/api/cost-audit/engagements", CostAudit(clientId)));
        var url = $"/api/cost-audit/engagements/{eng.GetProperty("id").GetGuid()}";
        Assert.Equal(JsonValueKind.Null, eng.GetProperty("recordsComplianceScorePct").ValueKind);

        var certify = new { udin = "24456789BBBBBB1234", certifiedBy = "R. Nair" };
        Assert.Contains("not reviewed", await RefusedAsync(http.PostAsJsonAsync($"{url}/certify", certify), HttpStatusCode.Conflict));
        // the edit form and the CRA-4 step must not be a way round it
        var edit = JsonSerializer.SerializeToNode(CostAudit(clientId))!.AsObject();
        edit["auditStatus"] = "Certified";
        await RefusedAsync(http.PutAsJsonAsync(url, edit), HttpStatusCode.Conflict);
        await RefusedAsync(http.PostAsJsonAsync($"{url}/cra4-filing", new { cra4Srn = "F1", cra4FiledDate = "2026-10-01T00:00:00Z", cra4FilingStatus = "FiledOnTime", cra4XbrlValidated = true }),
            HttpStatusCode.Conflict);

        foreach (var h in eng.GetProperty("recordHeads").EnumerateArray())
            await OkAsync(http.PutAsJsonAsync($"{url}/heads/{h.GetProperty("id").GetGuid()}", new { status = "Compliant", recordMaintenanceSystem = "Tally" }));
        Assert.Equal("Certified", (await OkAsync(http.PostAsJsonAsync($"{url}/certify", certify))).GetProperty("auditStatus").GetString());
    }

    [Fact]
    public async Task A_cost_audit_with_no_auditor_is_a_clear_400()
    {
        var http = await NewFirmAsync();
        Assert.Contains("auditor", await RefusedAsync(http.PostAsJsonAsync("/api/cost-audit/engagements", CostAudit(await ClientAsync(http), auditor: null)), HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Another_firms_client_cannot_be_used()
    {
        var theirs = await ClientAsync(await NewFirmAsync());
        var http = await NewFirmAsync();
        await RefusedAsync(http.PostAsJsonAsync("/api/cost-audit/engagements", CostAudit(theirs)), HttpStatusCode.NotFound);
        await RefusedAsync(http.PostAsJsonAsync("/api/fixed-assets", Asset(theirs, "FA-1")), HttpStatusCode.NotFound);
        await RefusedAsync(http.GetAsync($"/api/fixed-assets/next-tag?clientId={theirs}&year=2026"), HttpStatusCode.NotFound);
        await RefusedAsync(http.PostAsJsonAsync("/api/related-party/transactions", Deal(theirs, Guid.NewGuid(), 0)), HttpStatusCode.NotFound);
    }

    // ---- AQMM ----
    [Fact]
    public async Task Collecting_aqmm_evidence_gives_no_marks_and_keeps_the_partners_own()
    {
        var http = await NewFirmAsync();
        await OkAsync(http.PostAsJsonAsync("/api/aqmm/responses?fy=2025-26", new { questionCode = "AQMM-A2", awardedPoints = 20, partnerRemarks = "Checked 8 of 10 files" }));
        var result = await OkAsync(http.PostAsync("/api/aqmm/auto-score?fy=2025-26", null));
        Assert.Equal(20, result.GetProperty("totalScoreAfter").GetInt32());

        var questions = (await http.GetFromJsonAsync<JsonElement>("/api/aqmm/questions?fy=2025-26")).EnumerateArray().ToList();
        var a2 = questions.Single(q => q.GetProperty("questionCode").GetString() == "AQMM-A2");
        Assert.Equal("Checked 8 of 10 files", a2.GetProperty("partnerRemarks").GetString());
        Assert.Contains("0 of 0 clients", a2.GetProperty("evidenceReference").GetString());
        Assert.All(questions.Where(q => q.GetProperty("questionCode").GetString() != "AQMM-A2"), q => Assert.Equal(0, q.GetProperty("awardedPoints").GetInt32()));
        Assert.DoesNotContain(questions, q => (q.GetProperty("partnerRemarks").GetString() ?? "").Contains("100%"));

        var dossier = await http.GetStringAsync("/api/aqmm/dossier?fy=2025-26");
        Assert.DoesNotContain("in accordance with firm SOP", dossier);
        Assert.DoesNotContain("CA Desk System Telemetry", dossier);
    }

    [Fact]
    public async Task Changing_a_certified_aqmm_score_removes_the_certificate()
    {
        var http = await NewFirmAsync();
        await OkAsync(http.PostAsJsonAsync("/api/aqmm/certify?fy=2025-26", new { leadPartnerName = "A", partnerMembershipNo = "1", firmRegistrationNo = "1S", udin = "24456789BBBBBB1234" }));
        var after = await OkAsync(http.PostAsJsonAsync("/api/aqmm/responses?fy=2025-26", new { questionCode = "AQMM-A1", awardedPoints = 20 }));
        Assert.Equal("Draft", after.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, after.GetProperty("udin").ValueKind);
    }

    // ---- fixed assets ----
    private static object Asset(Guid clientId, string tag, decimal cost = 100000, string capitalised = "2026-05-01") => new
    {
        clientId, assetTag = tag, name = "Lathe", assetClass = "PlantAndMachinery", purchaseDate = "2026-05-01", capitalizationDate = capitalised,
        purchaseCost = cost, usefulLifeYears = 10, companyDepreciationMethod = "SLM", shiftType = "SingleShift", incomeTaxBlockRatePercent = 15,
    };

    [Fact]
    public async Task Bad_asset_input_is_refused_and_one_asset_checked_twice_counts_once()
    {
        var http = await NewFirmAsync();
        var clientId = await ClientAsync(http);
        await RefusedAsync(http.PostAsJsonAsync("/api/fixed-assets", Asset(clientId, "  ")), HttpStatusCode.BadRequest);
        await RefusedAsync(http.PostAsJsonAsync("/api/fixed-assets", Asset(clientId, "FA-1", cost: -5)), HttpStatusCode.BadRequest);
        await RefusedAsync(http.PostAsJsonAsync("/api/fixed-assets", Asset(clientId, "FA-1", capitalised: "2026-04-01")), HttpStatusCode.BadRequest);
        await RefusedAsync(http.GetAsync($"/api/fixed-assets/next-tag?clientId={clientId}&year=-4"), HttpStatusCode.BadRequest);

        var first = (await OkAsync(http.PostAsJsonAsync("/api/fixed-assets", Asset(clientId, "FA-1")))).GetProperty("id").GetGuid();
        await OkAsync(http.PostAsJsonAsync("/api/fixed-assets", Asset(clientId, "FA-2")));
        foreach (var day in new[] { "2026-06-01", "2026-07-01" })
            await OkAsync(http.PostAsJsonAsync($"/api/fixed-assets/{first}/verifications", new { verificationDate = day, verifiedBy = "R", status = "FoundAndGood", locationVerified = "Plant" }));
        var summary = await http.GetFromJsonAsync<JsonElement>($"/api/fixed-assets/summary?clientId={clientId}&financialYear=2026-27");
        Assert.Equal(50m, summary.GetProperty("verificationCompliancePercent").GetDecimal());
    }

    // ---- related parties ----
    private static object Deal(Guid clientId, Guid partyId, decimal benchmark, Guid? omnibusId = null, decimal amount = 1000) => new
    {
        clientId, relatedPartyId = partyId, financialYear = "2025-26", transactionDate = "2025-08-01T00:00:00Z", transactionType = "SaleOfGoods",
        description = "Parts", transactionAmount = amount, annualTurnoverBenchmark = 100000000, netWorthBenchmark = 50000000,
        isOrdinaryCourseOfBusiness = true, benchmarkArmLengthPrice = benchmark, omnibusApprovalId = omnibusId,
    };

    [Fact]
    public async Task Untested_deals_give_no_arms_length_rate_and_are_not_assumed_approved()
    {
        var http = await NewFirmAsync();
        var clientId = await ClientAsync(http);
        var party = (await OkAsync(http.PostAsJsonAsync("/api/related-party/entities", new { clientId, name = "Apex LLP", relationshipType = "Subsidiary", pan = "AAACA1234F", isActive = true }))).GetProperty("id").GetGuid();
        var omni = (await OkAsync(http.PostAsJsonAsync("/api/related-party/omnibus", new
        {
            clientId, financialYear = "2025-26", auditCommitteeMeetingDate = "2025-04-10T00:00:00Z", title = "Omnibus", maximumApprovedLimit = 5000,
            approvalCriteria = "Ordinary course", validityPeriodTo = "2026-03-31T00:00:00Z",
        }))).GetProperty("id").GetGuid();

        var tx = await OkAsync(http.PostAsJsonAsync("/api/related-party/transactions", Deal(clientId, party, 0, omni)));
        Assert.Equal("Pending", tx.GetProperty("auditCommitteeApprovalStatus").GetString());
        var url = $"/api/related-party/summary?clientId={clientId}&fy=2025-26";
        Assert.Equal(JsonValueKind.Null, (await http.GetFromJsonAsync<JsonElement>(url)).GetProperty("armLengthComplianceRate").ValueKind);

        // editing a deal must not use up the omnibus limit a second time
        await OkAsync(http.PutAsJsonAsync($"/api/related-party/transactions/{tx.GetProperty("id").GetGuid()}", Deal(clientId, party, 1000, omni, 1500)));
        var used = (await http.GetFromJsonAsync<JsonElement>($"/api/related-party/omnibus?clientId={clientId}"))[0].GetProperty("utilizedAmount").GetDecimal();
        Assert.Equal(1500m, used);
        Assert.Equal(100m, (await http.GetFromJsonAsync<JsonElement>(url)).GetProperty("armLengthComplianceRate").GetDecimal());
    }

    // ---- AIS into an advance tax plan ----
    [Fact]
    public async Task Ais_tax_goes_to_the_right_instalment_once_and_only_advance_tax_counts()
    {
        var http = await NewFirmAsync();
        var clientId = await ClientAsync(http);
        var plan = (await OkAsync(http.PostAsJsonAsync("/api/advance-tax/plans", new
        {
            clientId, financialYear = "2025-26", assessmentYear = "2026-27", regime = "NewRegime", isPresumptive = false, isSeniorCitizen = false,
            estimatedGrossIncome = 2000000, estimatedDeductions = 0, estimatedTaxBeforeCredits = 150000, estimatedTdsTcs = 0, otherReliefs = 10000,
        }))).GetProperty("id").GetGuid();
        const string ais = """
            { "pan": "AAACB1234F", "financialYear": "2025-26",
              "tdsDetails": [ { "deductorName": "X", "section": "194J", "amountPaid": 400000, "taxDeducted": 40000, "tdsClaimed": 40000 } ],
              "taxPayments": [
                { "minorHead": "Advance Tax (100)", "tenderDate": "2025-06-20", "amount": 1000 },
                { "minorHead": "Advance Tax (100)", "tenderDate": "2025-08-10", "amount": 2000 },
                { "minorHead": "Advance Tax (100)", "tenderDate": "2025-10-10", "amount": 4000 },
                { "minorHead": "Advance Tax (100)", "tenderDate": "2026-01-10", "amount": 8000 },
                { "minorHead": "Self Assessment Tax (300)", "tenderDate": "2026-07-10", "amount": 16000 } ] }
            """;
        for (var run = 0; run < 2; run++) // a second import must change nothing
        {
            var updated = await OkAsync(http.PostAsJsonAsync($"/api/advance-tax/plans/{plan}/import-ais", new { aisJson = ais }));
            Assert.Equal(100000m, updated.GetProperty("assessedTax").GetDecimal()); // 150,000 - 40,000 TDS - 10,000 relief
            var inst = (await http.GetFromJsonAsync<JsonElement>($"/api/advance-tax/plans/{plan}/installments")).EnumerateArray().ToList();
            Assert.Equal([0m, 3000m, 4000m, 8000m], inst.Select(i => i.GetProperty("amountPaid").GetDecimal()));
            Assert.Equal([15000m, 45000m, 75000m, 100000m], inst.Select(i => i.GetProperty("cumulativeTargetAmount").GetDecimal()));
        }
    }

    [Fact]
    public async Task A_new_advance_tax_plan_shows_the_interest_due_when_nothing_is_paid()
    {
        var http = await NewFirmAsync();
        var plan = await OkAsync(http.PostAsJsonAsync("/api/advance-tax/plans", new
        {
            clientId = await ClientAsync(http), financialYear = "2025-26", assessmentYear = "2026-27", regime = "NewRegime", isPresumptive = false, isSeniorCitizen = false,
            estimatedGrossIncome = 1500000, estimatedDeductions = 0, estimatedTaxBeforeCredits = 100000, estimatedTdsTcs = 0, otherReliefs = 0,
        }));
        Assert.Equal(5050m, plan.GetProperty("totalInterest234c").GetDecimal()); // 450 + 1,350 + 2,250 + 1,000
    }

    // ---- FEMA ----
    [Theory]
    [InlineData("FcGpr", null, HttpStatusCode.BadRequest)]
    public async Task A_share_issue_with_no_fair_value_cannot_pass_the_price_check(string type, string? direction, HttpStatusCode expected)
    {
        var http = await NewFirmAsync();
        var body = await RefusedAsync(http.PostAsJsonAsync("/api/foreign-remittance/firms/filings", new
        {
            clientId = await ClientAsync(http), filingType = type, transferDirection = direction ?? "ResidentToNonResident", referenceNumber = "FC-1",
            indianEntityCin = "U74999KL2018PTC123456", indianEntityName = "Bharat", pan = "AAACB1234F", nonResidentPartyName = "Globex", nonResidentCountry = "UAE",
            instrumentType = "EquityShares", numberOfInstruments = 10, faceValuePerInstrument = 10, issueOrTransferPricePerInstrument = 100, fairValuePerInstrument = 0,
            totalConsiderationInr = 1000, totalConsiderationFc = 12, currency = "USD", exchangeRate = 83, valuationMethod = "DCF",
            valuationReportDate = "2026-04-01", dateOfAllotmentOrTransfer = "2026-05-01", fdiRoute = "AutomaticRoute", transferMode = "Sale", valuerName = "S. Rao", sectoralCapPct = 100, postAllotmentForeignShareholdingPct = 10,
        }), expected);
        Assert.True(body.Contains("fair value", StringComparison.OrdinalIgnoreCase), body);
    }
}
