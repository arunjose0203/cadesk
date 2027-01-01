using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Application.SecurityCompliance;
using CaDesk.Domain.SecurityCompliance;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>
/// The security scores go into a document that firms give to their clients, so a control counts only once it has been
/// checked here or a partner has recorded it. Nothing starts out "Compliant".
/// </summary>
public class SecurityComplianceTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Base = "/api/security-compliance";

    private async Task<(SignedUp Firm, HttpClient Http)> NewFirmAsync(string name)
    {
        var firm = await api.SignUpAsync(name);
        var http = api.WithToken(firm.AccessToken);
        (await http.PostAsJsonAsync("/api/features/security-compliance", new { enabled = true })).EnsureSuccessStatusCode();
        return (firm, http);
    }

    private static Task<JsonElement> SummaryAsync(HttpClient http) => http.GetFromJsonAsync<JsonElement>($"{Base}/assessment");

    private static async Task<Dictionary<string, SecurityControlEvidenceDto>> ControlsAsync(HttpClient http) =>
        (await http.GetFromJsonAsync<List<SecurityControlEvidenceDto>>($"{Base}/controls"))!.ToDictionary(c => c.ControlCode);

    private static async Task RecordAsync(HttpClient http, string code, string status) =>
        (await http.PostAsJsonAsync($"{Base}/controls/{code}", new UpdateControlEvidenceRequest(status, "Seen by partner"))).EnsureSuccessStatusCode();

    [Fact]
    public async Task A_new_firm_starts_with_nothing_reviewed_and_no_score()
    {
        var (_, http) = await NewFirmAsync("Sec New Firm");

        var s = await SummaryAsync(http);
        Assert.Equal(0, s.GetProperty("overallScorePercentage").GetInt32());
        Assert.Equal(0, s.GetProperty("compliantControlsCount").GetInt32());
        Assert.Equal(18, s.GetProperty("underReviewCount").GetInt32());
        Assert.Equal(0, s.GetProperty("operationsScore").GetInt32());
        Assert.Equal(JsonValueKind.Null, s.GetProperty("lastEvaluatedAt").ValueKind);

        Assert.All((await ControlsAsync(http)).Values, c =>
        {
            Assert.Equal(SecurityControlStatus.UnderReview, c.Status);
            Assert.Null(c.TelemetrySignal);
            Assert.Null(c.EvidenceNotes);
            Assert.Null(c.LastTestedAt);
        });
    }

    [Fact]
    public async Task Scores_follow_what_the_partner_records()
    {
        var (_, http) = await NewFirmAsync("Sec Scores");
        await RecordAsync(http, "AC-02", SecurityControlStatus.Compliant);
        await RecordAsync(http, "AC-04", SecurityControlStatus.NotApplicable); // left out of the score
        await RecordAsync(http, "OP-02", SecurityControlStatus.PartiallyCompliant);

        var s = await SummaryAsync(http);
        Assert.Equal(33, s.GetProperty("accessControlScore").GetInt32());   // 1 of 3
        Assert.Equal(13, s.GetProperty("operationsScore").GetInt32());      // half of 1 in 4, rounded
        Assert.Equal(9, s.GetProperty("overallScorePercentage").GetInt32()); // 1.5 of 17
        Assert.Equal(15, s.GetProperty("underReviewCount").GetInt32());
    }

    [Fact]
    public async Task The_automatic_check_changes_only_what_it_can_check()
    {
        var (_, http) = await NewFirmAsync("Sec Scan");
        (await http.PostAsync($"{Base}/telemetry/evaluate", null)).EnsureSuccessStatusCode();

        var c = await ControlsAsync(http);
        Assert.Equal(SecurityControlStatus.Compliant, c["AC-01"].Status); // row-level security, read from the database
        Assert.NotEqual(SecurityControlStatus.Compliant, c["AC-03"].Status); // the only user has no two-step sign-in
        Assert.Contains("0 of 1", c["AC-03"].TelemetrySignal);
        foreach (var code in new[] { "CR-01", "CR-04", "OP-02", "PE-02", "PE-03", "PR-02", "PR-03" })
        {
            Assert.Equal(SecurityControlStatus.UnderReview, c[code].Status);
            Assert.Null(c[code].LastTestedAt);
        }
    }

    [Fact]
    public async Task The_automatic_check_keeps_what_the_partner_recorded()
    {
        var (_, http) = await NewFirmAsync("Sec Keep");
        await RecordAsync(http, "OP-02", SecurityControlStatus.PartiallyCompliant);
        (await http.PostAsync($"{Base}/telemetry/evaluate", null)).EnsureSuccessStatusCode();
        Assert.Equal(SecurityControlStatus.PartiallyCompliant, (await ControlsAsync(http))["OP-02"].Status);
    }

    [Fact]
    public async Task The_whitepaper_claims_nothing_that_was_not_reviewed_or_signed()
    {
        var (_, http) = await NewFirmAsync("Sec Paper");
        var html = await http.GetStringAsync($"{Base}/whitepaper");
        Assert.Contains("Not signed off", html);
        Assert.Contains("NOT REVIEWED", html);
        foreach (var claim in new[] { "96%", "FCA Verified", "SHA-256 Validated", "status-pill status-compliant", "reside exclusively", "never transmitted" })
            Assert.DoesNotContain(claim, html);
    }

    [Fact]
    public async Task Scores_filled_in_by_the_old_version_are_cleared()
    {
        var (firm, http) = await NewFirmAsync("Sec Old Data");
        await SummaryAsync(http);
        await RecordAsync(http, "AC-02", SecurityControlStatus.Compliant); // a real record, kept
        await using (var conn = new Npgsql.NpgsqlConnection(ApiFactory.OwnerCs))
        {
            await conn.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand("""
                update security_control_evidences set status = 'Compliant', telemetry_signal = 'made up', last_tested_at = now(),
                    evidence_notes = 'Verified through automated CI/CD security controls and production container configuration.'
                 where firm_id = @f and control_code <> 'AC-02';
                update security_assessments set overall_score_percentage = 96, status = 'Certified' where firm_id = @f;
                """, conn);
            cmd.Parameters.AddWithValue("f", firm.FirmId);
            Assert.Equal(18, await cmd.ExecuteNonQueryAsync());
        }

        var s = await SummaryAsync(http);
        Assert.Equal(6, s.GetProperty("overallScorePercentage").GetInt32()); // 1 of 18
        Assert.Equal("Active", s.GetProperty("status").GetString());
        var c = await ControlsAsync(http);
        Assert.Equal(SecurityControlStatus.Compliant, c["AC-02"].Status);
        Assert.Equal(SecurityControlStatus.UnderReview, c["PE-02"].Status);
        Assert.Null(c["PE-02"].TelemetrySignal);
    }

    [Fact]
    public async Task The_assessment_is_for_the_current_year_and_each_year_keeps_its_own_records()
    {
        var (_, http) = await NewFirmAsync("Sec Years");
        var india = DateTime.UtcNow.AddHours(5.5);
        var start = india.Month >= 4 ? india.Year : india.Year - 1;
        var current = $"{start}-{(start + 1) % 100:D2}";
        Assert.Equal(current, (await SummaryAsync(http)).GetProperty("assessmentPeriod").GetString());

        (await http.PostAsJsonAsync($"{Base}/controls/AC-02", new { status = "Compliant", evidenceNotes = "Last year", assessmentPeriod = "2024-25" }))
            .EnsureSuccessStatusCode();
        Assert.Equal(0, (await SummaryAsync(http)).GetProperty("compliantControlsCount").GetInt32());
        var earlier = await http.GetFromJsonAsync<JsonElement>($"{Base}/assessment?period=2024-25");
        Assert.Equal(1, earlier.GetProperty("compliantControlsCount").GetInt32());

        foreach (var bad in new[] { "last-year", "2024-26" })
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await http.GetAsync($"{Base}/assessment?period={bad}")).StatusCode);
    }
}
