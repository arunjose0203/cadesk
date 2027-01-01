using System.Net;
using System.Net.Http.Json;
using CaDesk.Application.Clients;
using CaDesk.Application.UaeTax;
using CaDesk.Domain.Features;
using CaDesk.Domain.UaeTax;
using Npgsql;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>
/// The tax authority's reference is proof of filing, so it exists only once somebody has filed the return and typed it in.
/// The names on a return are those of the people who prepared and approved it.
/// </summary>
public class UaeReturnFilingTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Base = "/api/uae-tax/returns";

    private async Task<(SignedUp Firm, HttpClient Http, UaeCorporateTaxReturnDto Return)> NewReturnAsync(string name)
    {
        var firm = await api.SignUpAsync(name);
        await SqlAsync("update users set name = 'Meera Nair' where id = @id", ("id", firm.UserId));
        var http = api.WithToken(firm.AccessToken);
        (await http.PostAsJsonAsync($"/api/features/{FeatureKeys.UaeCorporateTax}", new { enabled = true })).EnsureSuccessStatusCode();
        var client = await ReadAsync<ClientDto>(await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, "Gulf Trading", null, null, "Company",
            new Dictionary<string, string> { ["PAN"] = "AAACH7650F" }, null, null, null, null)));
        var profile = await ReadAsync<UaeTaxProfileDto>(await http.PostAsJsonAsync("/api/uae-tax/profiles", new CreateOrUpdateTaxProfileRequest(
            client.Id, "100456789000003", "Dubai", "Mainland", UaeTaxpayerCategory.ResidentJuridicalPerson,
            FreeZoneRegime.Mainland, 1, false, "IFRS", true)));
        var ret = await ReadAsync<UaeCorporateTaxReturnDto>(await http.PostAsJsonAsync(Base, new
        {
            taxProfileId = profile.Id, returnYear = 2025, taxPeriodStart = "2025-01-01", taxPeriodEnd = "2025-12-31",
            grossRevenue = 4_500_000m, netAccountingProfitLoss = 1_500_000m, smallBusinessReliefElection = "NotEligible", exchangeRateToInr = 23m,
        }));
        return (firm, http, ret);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task SqlAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var conn = new NpgsqlConnection(ApiFactory.OwnerCs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<UaeCorporateTaxReturnDto> ApproveAsync(HttpClient http, Guid id) =>
        await ReadAsync<UaeCorporateTaxReturnDto>(await http.PostAsJsonAsync($"{Base}/{id}/approve", new ApproveUaeReturnRequest("Checked")));

    private static Task<HttpResponseMessage> FileAsync(HttpClient http, Guid id, string? reference) =>
        http.PostAsJsonAsync($"{Base}/{id}/filing-reference", new { ftaReference = reference });

    [Fact]
    public async Task Approval_names_the_person_and_creates_no_authority_reference()
    {
        var (_, http, ret) = await NewReturnAsync("UAE Approve");
        Assert.Equal("Meera Nair", ret.PreparedByName);

        var approved = await ApproveAsync(http, ret.Id);
        Assert.Equal("Meera Nair", approved.ApprovedByName);
        Assert.Equal(ReturnFilingStatus.PartnerApproved, approved.Status);
        Assert.Null(approved.FtaSubmissionReference);

        var pkg = await http.GetFromJsonAsync<EmaraTaxSubmissionExportDto>($"{Base}/{ret.Id}/export-emaratax");
        Assert.Contains("Meera Nair", pkg!.SubmissionJson);
        Assert.DoesNotContain("FTA-CT-", pkg.SubmissionJson);
    }

    [Fact]
    public async Task The_reference_typed_in_after_filing_is_kept()
    {
        var (_, http, ret) = await NewReturnAsync("UAE File");
        Assert.Equal(HttpStatusCode.Conflict, (await FileAsync(http, ret.Id, "20250001")).StatusCode); // not approved yet

        await ApproveAsync(http, ret.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await FileAsync(http, ret.Id, "  ")).StatusCode);

        var filed = await ReadAsync<UaeCorporateTaxReturnDto>(await FileAsync(http, ret.Id, " 20250001 "));
        Assert.Equal("20250001", filed.FtaSubmissionReference);
        Assert.Equal(ReturnFilingStatus.SubmittedToEmaraTax, filed.Status);

        // a typing mistake can be put right; approving again must not undo the filing
        Assert.Equal("20250002", (await ReadAsync<UaeCorporateTaxReturnDto>(await FileAsync(http, ret.Id, "20250002"))).FtaSubmissionReference);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"{Base}/{ret.Id}/approve", new ApproveUaeReturnRequest("Again"))).StatusCode);

        var pkg = await http.GetFromJsonAsync<EmaraTaxSubmissionExportDto>($"{Base}/{ret.Id}/export-emaratax");
        Assert.Contains("20250002", pkg!.SubmissionJson);
    }

    [Fact]
    public async Task Another_firm_cannot_record_a_reference()
    {
        var (_, http, ret) = await NewReturnAsync("UAE Own");
        await ApproveAsync(http, ret.Id);
        var (_, other, _) = await NewReturnAsync("UAE Other");
        Assert.Equal(HttpStatusCode.NotFound, (await FileAsync(other, ret.Id, "20250001")).StatusCode);
    }

    [Fact]
    public async Task References_made_up_by_the_old_version_are_cleared_and_typed_ones_kept()
    {
        var (_, http, old) = await NewReturnAsync("UAE Old");
        await ApproveAsync(http, old.Id);
        await SqlAsync("""
            update uae_corporate_tax_returns set fta_submission_reference = 'FTA-CT-2025-1A2B3C4D', approved_by_name = 'Managing Partner',
                prepared_by_name = 'CA Staff', submission_payload_json = '{"ftaReference":"FTA-CT-2025-1A2B3C4D"}' where id = @id
            """, ("id", old.Id));
        var (_, http2, real) = await NewReturnAsync("UAE Real");
        await ApproveAsync(http2, real.Id);
        (await FileAsync(http2, real.Id, "20250001")).EnsureSuccessStatusCode();

        var asm = typeof(CaDesk.Infrastructure.Persistence.AppDbContext).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith("0092_no_invented_uae_references.sql", StringComparison.Ordinal));
        using var sql = new StreamReader(asm.GetManifestResourceStream(name)!);
        await SqlAsync(await sql.ReadToEndAsync());

        var cleared = (await http.GetFromJsonAsync<UaeCorporateTaxReturnDto>($"{Base}/{old.Id}"))!;
        Assert.Null(cleared.FtaSubmissionReference);
        Assert.Equal("Meera Nair", cleared.ApprovedByName);
        Assert.Equal("Meera Nair", cleared.PreparedByName);
        var pkg = await http.GetFromJsonAsync<EmaraTaxSubmissionExportDto>($"{Base}/{old.Id}/export-emaratax");
        Assert.DoesNotContain("FTA-CT-", pkg!.SubmissionJson);
        Assert.Equal("20250001", (await http2.GetFromJsonAsync<UaeCorporateTaxReturnDto>($"{Base}/{real.Id}"))!.FtaSubmissionReference);
    }
}
