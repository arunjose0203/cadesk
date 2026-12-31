using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Application.AntiProfiteering;
using CaDesk.Application.Audit;
using CaDesk.Application.Clients;
using CaDesk.Domain.Audit;
using CaDesk.Infrastructure.Configuration;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>Reports show the firm's and client's own numbers or say they are missing; CaDesk never makes one up.</summary>
public class NoInventedIdentifiersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> FirmAsync(string name) => api.WithToken((await api.SignUpAsync(name)).AccessToken);

    private static async Task<ClientDto> ClientAsync(HttpClient http, string name)
    {
        var res = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, name, null, null, "Company", new Dictionary<string, string> { ["PAN"] = "AAACS7610F" }, null, null, null, null));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<ClientDto>())!;
    }

    [Fact]
    public async Task Audit_report_and_notes_use_real_numbers_or_say_they_are_missing()
    {
        var http = await FirmAsync("Real Numbers & Co");
        var client = await ClientAsync(http, "Malabar Foods");
        var created = await http.PostAsJsonAsync("/api/audit/engagements", new CreateAuditEngagementRequest(
            ClientId: client.Id, FinancialYear: "2025-26", AuditType: AuditType.Statutory, Title: "Statutory audit",
            LeadPartnerId: null, ManagerId: null, PlannedStartDate: new DateOnly(2026, 4, 1), PlannedEndDate: new DateOnly(2026, 9, 30),
            BenchmarkType: BenchmarkType.Revenue, BenchmarkAmount: 10_000_000m));
        created.EnsureSuccessStatusCode();
        var engagement = (await created.Content.ReadFromJsonAsync<AuditEngagementDto>())!;
        var url = $"/api/audit/engagements/{engagement.Id}";

        var draft = await http.PostAsJsonAsync($"{url}/auditor-report/generate", new GenerateAuditorReportRequest());
        draft.EnsureSuccessStatusCode();
        var report = (await draft.Content.ReadFromJsonAsync<IndependentAuditorReportDto>())!;
        Assert.Equal("", report.FirmRegistrationNumber);
        Assert.Equal("", report.PartnerMembershipNumber);

        var html = (await http.GetFromJsonAsync<AuditorReportHtmlExportDto>($"{url}/auditor-report/export-html"))!.HtmlContent;
        Assert.Contains("[CIN not entered]", html);
        Assert.DoesNotContain("U74999MH2018PTC305123", html);

        var notes = await http.PostAsJsonAsync($"{url}/notes-to-accounts/generate", new { });
        notes.EnsureSuccessStatusCode();
        var notesBody = await notes.Content.ReadAsStringAsync();
        Assert.Contains("AAACS7610F", notesBody);
        Assert.DoesNotContain("U74999MH2018PTC305123", notesBody);

        (await http.PutAsJsonAsync("/api/settings/general.firm_registration_number",
            new SaveSettingRequest(JsonSerializer.SerializeToElement("004321S"), null, null, null, "test"))).EnsureSuccessStatusCode();
        var issued = await http.PostAsJsonAsync($"/api/audit/auditor-reports/{report.Id}/issue-udin",
            new IssueReportWithUdinRequest("26123456ABCD123456", new DateOnly(2026, 9, 30)));
        issued.EnsureSuccessStatusCode();
        report = (await issued.Content.ReadFromJsonAsync<IndependentAuditorReportDto>())!;
        Assert.Equal("004321S", report.FirmRegistrationNumber);
        Assert.Equal("123456", report.PartnerMembershipNumber);
    }

    [Fact]
    public async Task Certifying_without_a_udin_is_refused()
    {
        var http = await FirmAsync("No Udin & Co");
        var client = await ClientAsync(http, "Periyar Biscuits");
        var created = await http.PostAsJsonAsync("/api/anti-profiteering/assessments", new SaveAssessmentRequest(
            ClientId: client.Id, AssessmentReference: "APA-1", Title: "Section 171 review", FinancialYear: "2025-26",
            AuditPeriodFrom: new DateTime(2025, 7, 1), AuditPeriodTo: new DateTime(2025, 9, 30), GstNotificationId: null,
            NotificationReference: "", RateCutEffectiveDate: new DateTime(2025, 7, 1), LeadAuditorName: "Partner"));
        created.EnsureSuccessStatusCode();
        var assessment = (await created.Content.ReadFromJsonAsync<AntiProfiteeringAssessmentDto>())!;

        var res = await http.PostAsJsonAsync($"/api/anti-profiteering/assessments/{assessment.Id}/certify",
            new CertifyAssessmentRequest("Partner", ""));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var after = (await http.GetFromJsonAsync<AntiProfiteeringAssessmentDto>($"/api/anti-profiteering/assessments/{assessment.Id}"))!;
        Assert.True(string.IsNullOrEmpty(after.Udin));
    }
}
