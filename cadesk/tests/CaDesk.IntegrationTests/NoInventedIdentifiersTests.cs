using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Application.AntiProfiteering;
using CaDesk.Application.Aqmm;
using CaDesk.Application.Audit;
using CaDesk.Application.Billing;
using CaDesk.Application.Clients;
using CaDesk.Application.PracticeHealth;
using CaDesk.Application.TaxNotices;
using CaDesk.Domain.Audit;
using CaDesk.Domain.Billing;
using CaDesk.Domain.Features;
using CaDesk.Domain.PracticeHealth;
using CaDesk.Domain.TaxNotices;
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
        (await http.PutAsJsonAsync($"/api/audit/auditor-reports/{report.Id}/statements", new ConfirmReportStatementsRequest(
            "Kochi", true, true, true, true, false, true, true, null, "None.", "None.", "None due.", "None.", "No dividend.",
            "PreservedLogsFullYear", "Edit log kept all year."))).EnsureSuccessStatusCode();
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

    [Fact]
    public async Task PracticeHealth_telemetry_is_real_and_valuation_records_actual_user_name()
    {
        var http = await FirmAsync("Real Practice Health Co");
        (await http.PostAsJsonAsync($"/api/features/{FeatureKeys.PracticeHealth}", new { enabled = true })).EnsureSuccessStatusCode();

        var telemetry = await http.GetFromJsonAsync<FirmTelemetryDto>("/api/practice-health/telemetry");
        Assert.NotNull(telemetry);
        Assert.Equal(0m, telemetry.AnnualGrossBillings);
        Assert.Equal(0m, telemetry.AnnualCollections);
        Assert.Equal(0, telemetry.ActiveClientsCount);
        Assert.Equal(0m, telemetry.TotalOutstandingReceivables);
        Assert.Equal(0m, telemetry.EstimatedDsoDays);
        Assert.Equal(0m, telemetry.EstimatedRealizationRate);

        var savedRes = await http.PostAsJsonAsync("/api/practice-health/valuation", new SaveValuationRequest(
            ValuationName: "FY Partner Valuation",
            ValuationDate: new DateOnly(2026, 3, 31),
            Method: ValuationMethod.BlendedWeight,
            AnnualGrossRevenue: 10_000_000m,
            RecurringComplianceRevenue: 7_000_000m,
            AdvisoryAndOneOffRevenue: 3_000_000m,
            Ebitda: 3_000_000m,
            PartnerNormalizedCompensation: 1_500_000m,
            NetWorkingCapital: 1_000_000m,
            NetTangibleAssets: 1_000_000m,
            ProjectedRevenueGrowthRate: 0.12m,
            DiscountRateWacc: 0.14m,
            TerminalGrowthRate: 0.05m,
            ForecastYears: 5,
            RevenueMultipleBase: 1.35m,
            EbitdaMultipleBase: 5.5m,
            AuditFranchiseStickinessPremiumPct: 0.10m,
            PartnerConcentrationDiscountPct: 0.10m,
            RecurringRevenuePremiumPct: 0.15m,
            Notes: null));
        savedRes.EnsureSuccessStatusCode();
        var saved = (await savedRes.Content.ReadFromJsonAsync<PracticeValuationDto>())!;
        Assert.Equal("Test Partner", saved.PreparedByName);
        Assert.DoesNotContain(saved.Id.ToString(), saved.PreparedByName ?? "");

        var approvedRes = await http.PostAsync($"/api/practice-health/valuation/{saved.Id}/approve", null);
        approvedRes.EnsureSuccessStatusCode();
        var approved = (await approvedRes.Content.ReadFromJsonAsync<PracticeValuationDto>())!;
        Assert.Equal("Test Partner", approved.ApprovedByName);
        Assert.NotEqual("Managing Partner", approved.ApprovedByName);
    }

    [Fact]
    public async Task Aqmm_defaults_to_current_fy_and_avoids_placeholder_signer_names()
    {
        var http = await FirmAsync("Real Aqmm Co");
        var expectedFy = NumberFormat.FinancialYear(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5)), 4);

        var summary = await http.GetFromJsonAsync<AqmmAssessmentSummaryDto>("/api/aqmm/current");
        Assert.NotNull(summary);
        Assert.Equal(expectedFy, summary.FinancialYear);

        var dossierHtml = await http.GetStringAsync("/api/aqmm/dossier");
        Assert.Contains($"FY {expectedFy}", dossierHtml);
        Assert.DoesNotContain("Managing Partner", dossierHtml);
        Assert.DoesNotContain("Registered with ICAI", dossierHtml);
        Assert.DoesNotContain("FCA / ACA", dossierHtml);
    }

    [Fact]
    public async Task TaxCopilot_defense_draft_records_actual_user_names()
    {
        var http = await FirmAsync("Real Copilot Co");
        (await http.PostAsJsonAsync($"/api/features/{FeatureKeys.TaxCopilot}", new { enabled = true })).EnsureSuccessStatusCode();
        var client = await ClientAsync(http, "Kochi Textiles");

        var noticeRes = await http.PostAsJsonAsync("/api/tax-notices", new CreateTaxNoticeRequest(
            ClientId: client.Id,
            Authority: TaxAuthority.IncomeTax,
            Category: NoticeCategory.Reassessment148_148A,
            Section: "Section 148A(b)",
            NoticeNumber: "ITBA/AST/F/148A/2026-27/1001",
            Din: "ITBA/COM/F/17/2026-27/1001001001(1)",
            AssessmentYear: "2025-26",
            FinancialYear: "2024-25",
            IssueDate: new DateOnly(2026, 4, 15),
            DueDate: new DateOnly(2026, 5, 1),
            DemandAmount: 500_000m,
            RefundDisallowed: 0m,
            Subject: "Notice reply test",
            Description: "Notice reply test",
            AssignedToUserId: null,
            OfficerName: "NFAC",
            OfficerJurisdiction: "Delhi"));
        noticeRes.EnsureSuccessStatusCode();
        var notice = (await noticeRes.Content.ReadFromJsonAsync<TaxNoticeDto>())!;

        var draftRes = await http.PostAsJsonAsync("/api/tax-copilot/drafts", new CreateDefenseDraftRequest(
            NoticeId: notice.Id,
            Title: "Written Submission u/s 148A(b)",
            Subject: null,
            AddressedTo: null,
            PreliminaryObjections: null,
            FactualMatrix: null,
            MeritGrounds: null,
            CitedPrecedents: null,
            PrayerForRelief: null,
            AnnexureIndex: null));
        draftRes.EnsureSuccessStatusCode();
        var draft = (await draftRes.Content.ReadFromJsonAsync<TaxDefenseDraftDto>())!;
        Assert.Equal("Test Partner", draft.PreparedByName);
        Assert.NotEqual("CA Staff", draft.PreparedByName);

        var approvedRes = await http.PostAsJsonAsync($"/api/tax-copilot/drafts/{draft.Id}/approve",
            new ApproveDefenseDraftRequest("26123456ABCD123456", "Verified"));
        approvedRes.EnsureSuccessStatusCode();
        var approved = (await approvedRes.Content.ReadFromJsonAsync<TaxDefenseDraftDto>())!;
        Assert.Equal("Test Partner", approved.ApprovedByName);
        Assert.NotEqual("Managing Partner", approved.ApprovedByName);
    }

    [Fact]
    public async Task Aqmm_validates_fy_format_and_awarded_points_bounds()
    {
        var http = await FirmAsync("Valid AQMM Bounds");

        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/aqmm/current?fy=not-an-fy")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/aqmm/current?fy=2026-28")).StatusCode);

        var questions = await http.GetFromJsonAsync<List<AqmmQuestionResponseDto>>("/api/aqmm/questions");
        Assert.NotNull(questions);
        Assert.NotEmpty(questions);
        var first = questions[0];

        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PostAsJsonAsync("/api/aqmm/responses",
                new UpdateAqmmResponseRequest(first.QuestionCode, -1, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PostAsJsonAsync("/api/aqmm/responses",
                new UpdateAqmmResponseRequest(first.QuestionCode, first.MaxPoints + 1, null, null))).StatusCode);
    }

    [Fact]
    public async Task PracticeHealth_telemetry_and_benchmark_use_real_sent_invoices_unbilled_wip_and_reject_invalid_inputs()
    {
        var http = await FirmAsync("Real Health WIP Co");
        (await http.PostAsJsonAsync($"/api/features/{FeatureKeys.PracticeHealth}", new { enabled = true })).EnsureSuccessStatusCode();
        var client = await ClientAsync(http, "Malabar Spices Pvt Ltd");

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5));
        var invRes = await http.PostAsJsonAsync("/api/invoices", new CreateInvoiceRequest(
            ClientId: client.Id,
            IssueDate: today,
            DueDate: today.AddDays(30),
            Currency: "INR",
            Notes: null,
            Terms: null,
            Items: [new InvoiceItemInput("Statutory Audit Fee", "998221", 1m, 100_000m, 18m)]));
        invRes.EnsureSuccessStatusCode();
        var invoice = (await invRes.Content.ReadFromJsonAsync<InvoiceDto>())!;

        (await http.PutAsJsonAsync($"/api/invoices/{invoice.Id}/status",
            new InvoiceStatusUpdateRequest(InvoiceStatus.Sent))).EnsureSuccessStatusCode();

        (await http.PostAsJsonAsync("/api/timesheets", new CreateTimeEntryRequest(
            ClientId: client.Id,
            TaskId: null,
            Date: today,
            Hours: 10m,
            HourlyRate: 10_000m,
            Description: "Unbilled statutory audit fieldwork",
            Billable: true))).EnsureSuccessStatusCode();

        var telemetry = (await http.GetFromJsonAsync<FirmTelemetryDto>("/api/practice-health/telemetry"))!;
        Assert.Equal(118_000m, telemetry.AnnualGrossBillings);
        Assert.Equal(118_000m, telemetry.TotalOutstandingReceivables);
        Assert.True(telemetry.EstimatedDsoDays > 0m);

        var benchRes = await http.PostAsJsonAsync("/api/practice-health/benchmarks/generate", new GenerateBenchmarkRequest(
            BenchmarkYear: today.Year,
            FirmTier: FirmTierBenchmark.Tier2MidSizedMultiPartner,
            OverrideActualRevenuePerPartner: null,
            OverrideActualRealizationRate: null,
            OverrideActualDsoDays: null,
            OverrideActualStaffLeverage: null,
            OverrideActualEbitdaMargin: null));
        benchRes.EnsureSuccessStatusCode();
        var bench = (await benchRes.Content.ReadFromJsonAsync<PracticeBenchmarkDto>())!;
        // lock-up = days waiting for payment + days of unbilled work
        Assert.Equal(telemetry.EstimatedDsoDays + Math.Round(100_000m / 118_000m * 365m, 1), bench.ActualWipLockupDays);

        var badValuation = await http.PostAsJsonAsync("/api/practice-health/valuation", new SaveValuationRequest(
            ValuationName: "Negative Revenue Case",
            ValuationDate: today,
            Method: ValuationMethod.BlendedWeight,
            AnnualGrossRevenue: -100m,
            RecurringComplianceRevenue: 0m,
            AdvisoryAndOneOffRevenue: 0m,
            Ebitda: 0m,
            PartnerNormalizedCompensation: 0m,
            NetWorkingCapital: 0m,
            NetTangibleAssets: 0m,
            ProjectedRevenueGrowthRate: 0.10m,
            DiscountRateWacc: 0.14m,
            TerminalGrowthRate: 0.05m,
            ForecastYears: 5,
            RevenueMultipleBase: 1.5m,
            EbitdaMultipleBase: 5.0m,
            AuditFranchiseStickinessPremiumPct: 0m,
            PartnerConcentrationDiscountPct: 0m,
            RecurringRevenuePremiumPct: 0m,
            Notes: null));
        Assert.Equal(HttpStatusCode.BadRequest, badValuation.StatusCode);

        var missingPartnerRes = await http.PostAsJsonAsync("/api/practice-health/partners", new SavePartnerEquityRequest(
            Id: null,
            UserId: Guid.NewGuid(),
            PartnerName: "Missing Partner",
            PartnerEmail: "missing@example.com",
            PartnerMembershipNo: "123456",
            EquityPercentage: 50m,
            CapitalAccountBalance: 100_000m,
            JoiningDate: today.AddYears(-3),
            TargetRetirementDate: null,
            VestingStatus: PartnerVestingStatus.FullyVested,
            VestedPercentage: 100m,
            AnnualDrawShare: 50_000m,
            Role: PartnerTransitionRole.ManagingPartner));
        Assert.Equal(HttpStatusCode.NotFound, missingPartnerRes.StatusCode);

        var sharedPartnerId = Guid.NewGuid();
        var selfTransitionRes = await http.PostAsJsonAsync("/api/practice-health/transitions", new SaveClientTransitionRequest(
            Id: null,
            RetiringPartnerId: sharedPartnerId,
            SuccessorPartnerId: sharedPartnerId,
            ClientId: client.Id,
            AnnualClientFees: 100_000m,
            Stage: TransitionStage.Identified,
            Risk: ClientRetentionRisk.Low,
            TargetHandoverDate: today.AddDays(30),
            HandoverNotes: null));
        Assert.Equal(HttpStatusCode.BadRequest, selfTransitionRes.StatusCode);

        var missingTransitionUserRes = await http.PostAsJsonAsync("/api/practice-health/transitions", new SaveClientTransitionRequest(
            Id: null,
            RetiringPartnerId: Guid.NewGuid(),
            SuccessorPartnerId: Guid.NewGuid(),
            ClientId: client.Id,
            AnnualClientFees: 100_000m,
            Stage: TransitionStage.Identified,
            Risk: ClientRetentionRisk.Low,
            TargetHandoverDate: today.AddDays(30),
            HandoverNotes: null));
        Assert.Equal(HttpStatusCode.NotFound, missingTransitionUserRes.StatusCode);
    }
}
