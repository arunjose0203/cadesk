using System.Net;
using System.Net.Http.Json;
using CaDesk.Application.Clients;
using CaDesk.Application.Mca;
using CaDesk.Application.Tax;
using CaDesk.Application.Tds;
using CaDesk.Domain.Tax;
using CaDesk.Domain.Tds;

namespace CaDesk.IntegrationTests;

/// <summary>Form 121 / 15G / 15H register, ITR-U cases, trust audit plans and LLP Forms 8 / 11 through the real API.</summary>
public class ComplianceModulesTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static async Task<ClientDto> NewClientAsync(HttpClient http, string name, Dictionary<string, string> taxIds)
    {
        var res = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(null, name, null, null, "Company", taxIds, null, null, null, null));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<ClientDto>())!;
    }

    private static NilTdsDeclarationRequest Declaration(Guid clientId, int year, string pan, string name = "Lakshmi Menon",
        DateOnly? dob = null, decimal covered = 120_000) =>
        new(clientId, year, name, pan, DeclarantStatus.Individual, true, dob ?? new DateOnly(1985, 6, 1), 250_000, 0, covered,
            "Interest on deposits", new DateOnly(year, 7, 10));

    [Fact]
    public async Task Declarations_get_a_running_UIN_per_payer_and_year_and_ineligible_ones_are_refused()
    {
        var firm = await api.SignUpAsync("Declaration Firm");
        var http = api.WithToken(firm.AccessToken);
        var payer = await NewClientAsync(http, "Kerala Co-op Bank", new() { ["PAN"] = "AAACK1234F", ["TAN"] = "TVDK01234E" });

        var first = await http.PostAsJsonAsync("/api/tds/declarations", Declaration(payer.Id, 2026, "ABCPM1234K"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var d1 = (await first.Content.ReadFromJsonAsync<NilTdsDeclarationDto>())!;
        Assert.Equal("121", d1.Form);
        Assert.Equal("0000000001/2026-27/TVDK01234E", d1.Uin);
        Assert.Equal(new DateOnly(2026, 8, 7), d1.StatementDueDate);   // monthly: 7th of the next month

        var d2 = (await (await http.PostAsJsonAsync("/api/tds/declarations", Declaration(payer.Id, 2026, "ABCPN1234K", "Ravi Nair")))
            .Content.ReadFromJsonAsync<NilTdsDeclarationDto>())!;
        Assert.StartsWith("0000000002/", d2.Uin);

        // 15H before 2026-27 has its own series and the quarterly due date
        var h = (await (await http.PostAsJsonAsync("/api/tds/declarations", Declaration(payer.Id, 2025, "ABCPS1234K", "Sara Joseph", new DateOnly(1955, 1, 1))))
            .Content.ReadFromJsonAsync<NilTdsDeclarationDto>())!;
        Assert.Equal("H000000001/2025-26/TVDK01234E", h.Uin);
        Assert.Equal(new DateOnly(2025, 10, 15), h.StatementDueDate);

        // no PAN or a firm as declarant: refused, nothing saved
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/tds/declarations", Declaration(payer.Id, 2026, ""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/tds/declarations",
            Declaration(payer.Id, 2026, "AAAFK1234F") with { DeclarantStatus = DeclarantStatus.Firm })).StatusCode);

        var list = await http.GetFromJsonAsync<List<NilTdsDeclarationDto>>($"/api/tds/declarations?clientId={payer.Id}");
        Assert.Equal(3, list!.Count);

        var reported = await http.PostAsJsonAsync("/api/tds/declarations/reported", new { ids = new[] { d1.Id, d2.Id }, reportedOn = "2026-08-05" });
        Assert.Equal(HttpStatusCode.OK, reported.StatusCode);
        var pending = await http.GetFromJsonAsync<List<NilTdsStatementDue>>("/api/tds/declarations/pending-statements");
        Assert.Single(pending!, p => p.ClientId == payer.Id);        // only the 15H is left

        var csv = await http.GetStringAsync($"/api/tds/declarations/export?clientId={payer.Id}&taxYear=2026");
        Assert.Contains("0000000001/2026-27/TVDK01234E", csv);
        Assert.Contains("ABCPN1234K", csv);

        // another firm sees none of it
        var other = await api.SignUpAsync("Other Declaration Firm");
        var otherList = await api.WithToken(other.AccessToken).GetFromJsonAsync<List<NilTdsDeclarationDto>>("/api/tds/declarations");
        Assert.Empty(otherList!);
    }

    [Fact]
    public async Task Updated_return_and_trust_audit_cases_are_computed_saved_and_tracked()
    {
        var firm = await api.SignUpAsync("ITR-U Firm");
        var http = api.WithToken(firm.AccessToken);
        var client = await NewClientAsync(http, "Anil Kumar", new() { ["PAN"] = "AAACA1234F" });

        var input = new UpdatedReturnInput(2024, new DateOnly(2026, 12, 2), true, 100_000, 10_000, 0, 20_000, 0, 1_000);
        var calc = (await (await http.PostAsJsonAsync("/api/tax/updated-returns/calculate", input)).Content.ReadFromJsonAsync<UpdatedReturnResult>())!;
        Assert.Equal(0.50m, calc.AdditionalTaxRate);
        Assert.Equal(45_000m, calc.AdditionalIncomeTax);
        Assert.Equal(136_000m, calc.TotalPayable);

        var saved = await http.PostAsJsonAsync("/api/tax/updated-returns", new SaveUpdatedReturnRequest(client.Id, input));
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var itrU = (await saved.Content.ReadFromJsonAsync<UpdatedReturnCaseDto>())!;
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PutAsJsonAsync($"/api/tax/updated-returns/{itrU.Id}/status", new UpdateCaseStatusRequest("filed", null, null))).StatusCode);
        var filed = await http.PutAsJsonAsync($"/api/tax/updated-returns/{itrU.Id}/status", new UpdateCaseStatusRequest("filed", "ACK123456789", null));
        Assert.Equal("filed", (await filed.Content.ReadFromJsonAsync<UpdatedReturnCaseDto>())!.Status);

        var npo = new NpoAuditInput(2026, 10_000_000m, 10_000_000m, 1_500_000m, 0, 9_000_000m, 0, 0, 0);
        var plan = await http.PostAsJsonAsync("/api/tax/npo-audit", new SaveNpoAuditRequest(client.Id, npo));
        Assert.Equal(HttpStatusCode.Created, plan.StatusCode);
        var p = (await plan.Content.ReadFromJsonAsync<NpoAuditAssessmentDto>())!;
        Assert.Equal("112", p.Result.Form);
        Assert.Equal("Large NPO", p.Result.Size);                   // foreign contribution above ₹10 lakh
        Assert.Equal(new DateOnly(2027, 9, 30), p.Result.DueDate);
    }

    [Fact]
    public async Task An_LLP_can_be_enrolled_by_LLPIN_and_gets_its_Form_11_and_Form_8()
    {
        var firm = await api.SignUpAsync("LLP Firm");
        var http = api.WithToken(firm.AccessToken);
        var client = await NewClientAsync(http, "Malabar Spices LLP", new() { ["PAN"] = "AAAFM1234F" });

        var create = await http.PostAsJsonAsync("/api/mca/companies", new CreateCompanyRequest(
            client.Id, "aab-1234", "Malabar Spices LLP", "LLP", 0m, 3_000_000m, "Kochi", "RoC-Ernakulam",
            new DateOnly(2020, 4, 1), null, null, 3, 5_000_000m));
        Assert.True(create.IsSuccessStatusCode, await create.Content.ReadAsStringAsync());
        var llp = (await create.Content.ReadFromJsonAsync<CompanyMasterDto>())!;
        Assert.Equal("AAB-1234", llp.Cin);

        var gen = await http.PostAsJsonAsync($"/api/mca/companies/{llp.Id}/llp-annual-filings", new GenerateLlpFilingsRequest(2025, null));
        Assert.Equal(HttpStatusCode.OK, gen.StatusCode);
        var r = (await gen.Content.ReadFromJsonAsync<LlpAnnualFilingsResult>())!;
        Assert.False(r.Compliance.IsSmallLlp);                     // contribution ₹30 lakh
        Assert.True(r.Compliance.AuditRequired);                   // turnover ₹50 lakh, contribution ₹30 lakh
        Assert.Equal(2, r.Filings.Count);
        Assert.Contains(r.Filings, f => f.FormType == "LLP-11" && f.DueDate == new DateOnly(2026, 5, 30) && f.NormalFee == 400m);
        Assert.Contains(r.Filings, f => f.FormType == "LLP-8" && f.DueDate == new DateOnly(2026, 10, 30));

        // running it again does not duplicate
        var again = (await (await http.PostAsJsonAsync($"/api/mca/companies/{llp.Id}/llp-annual-filings", new GenerateLlpFilingsRequest(2025, null)))
            .Content.ReadFromJsonAsync<LlpAnnualFilingsResult>())!;
        Assert.Equal(2, again.Filings.Count);

        // late Form 11: 45 days, not a small LLP -> 8x the ₹400 normal fee
        var fee = await http.PostAsJsonAsync("/api/mca/late-fee/calculate",
            new CalculateMcaLateFeeRequest("LLP-11", new DateOnly(2026, 5, 30), new DateOnly(2026, 7, 14), 3_000_000m, 5_000_000m));
        var f = (await fee.Content.ReadFromJsonAsync<McaLateFeeCalculationResult>())!;
        Assert.Equal(3_200m, f.LateFee);

        // a company still needs a CIN
        var badCin = await http.PostAsJsonAsync("/api/mca/companies", new CreateCompanyRequest(
            client.Id, "AAB-1234", "Not An LLP Pvt Ltd", "Private", 100_000m, 100_000m, "Kochi", "RoC-Ernakulam",
            new DateOnly(2020, 4, 1), null, null, 3));
        Assert.Equal(HttpStatusCode.BadRequest, badCin.StatusCode);
    }
}
