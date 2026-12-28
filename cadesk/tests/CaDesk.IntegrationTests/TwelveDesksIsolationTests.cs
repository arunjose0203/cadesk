using System.Net;
using System.Net.Http.Json;
using CaDesk.Application.Aqmm;
using CaDesk.Application.Audit;
using CaDesk.Application.BankFeeds;
using CaDesk.Application.Clients;
using CaDesk.Application.ConnectedBanking;
using CaDesk.Application.EsgCsr;
using CaDesk.Application.Ibc;
using CaDesk.Application.LedgerSync;
using CaDesk.Application.Notifications;
using CaDesk.Application.PartnerCompanion;
using CaDesk.Application.PracticeHealth;
using CaDesk.Application.SecurityCompliance;
using CaDesk.Application.TaxLitigation;
using CaDesk.Application.TaxNotices;
using CaDesk.Application.UaeTax;
using CaDesk.Domain.Audit;
using CaDesk.Domain.BankFeeds;
using CaDesk.Domain.ConnectedBanking;
using CaDesk.Domain.EsgCsr;
using CaDesk.Domain.Features;
using CaDesk.Domain.Ibc;
using CaDesk.Domain.LedgerSync;
using CaDesk.Domain.PracticeHealth;
using CaDesk.Domain.TaxLitigation;
using CaDesk.Domain.TaxNotices;
using CaDesk.Domain.UaeTax;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>
/// Sprint 76.5 (H9): Smoke tests multi-tenant Firm A / Firm B isolation across all 12 specialist desks.
/// Features are enabled for BOTH firms first so every test proves PostgreSQL RLS and firm scoping rather
/// than 404 feature-flag gating.
/// </summary>
public class TwelveDesksIsolationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] DeskFeatureKeys =
    [
        FeatureKeys.ConnectedBanking,
        FeatureKeys.Banking,
        FeatureKeys.EInvoicing,
        FeatureKeys.TaxCopilot,
        FeatureKeys.UaeCorporateTax,
        FeatureKeys.PracticeHealth,
        FeatureKeys.LedgerSync,
        FeatureKeys.TaxLitigation,
        FeatureKeys.EsgCsr,
        FeatureKeys.IbcCirp,
        FeatureKeys.Sa505Public,
        FeatureKeys.WhatsAppWebhook,
        FeatureKeys.PortalOtp,
        FeatureKeys.SecurityVault,
    ];

    private async Task<(SignedUp Info, HttpClient Http, ClientDto Client)> CreateFirmWithClientAsync(string name)
    {
        var info = await api.SignUpAsync(name);
        var http = api.WithToken(info.AccessToken);
        foreach (var key in DeskFeatureKeys)
        {
            var res = await http.PostAsJsonAsync($"/api/features/{key}", new { enabled = true });
            res.EnsureSuccessStatusCode();
        }

        var clientRes = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, $"{name} Client", null, null, "Company",
            new Dictionary<string, string> { ["PAN"] = "AAACH7650F" }, null, null, null, null));
        clientRes.EnsureSuccessStatusCode();
        var client = (await clientRes.Content.ReadFromJsonAsync<ClientDto>())!;
        return (info, http, client);
    }

    [Fact]
    public async Task TaxLitigation_FirmB_CannotListReadOrExport_FirmAAppeal()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 TaxLit A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 TaxLit B");

        var createRes = await httpA.PostAsJsonAsync("/api/tax-litigation/appeals", new CreateOrUpdateTaxAppealRequest(
            Id: null,
            ClientId: clientA.Id,
            TaxNoticeId: null,
            NoticeReferenceNumber: "DIN/765/APPEAL",
            Forum: AppealForum.Itat,
            AppealNumber: "ITA 765/DEL/2026",
            AssessmentYear: "2024-25",
            FinancialYear: "2023-24",
            AssessingOfficerWardOrCircle: "NFAC Ward 4(1)",
            ImpugnedOrderSection: "Sec 143(3)",
            ImpugnedOrderNumber: "ITBA/AST/O/765",
            ImpugnedOrderDate: new DateOnly(2026, 1, 15),
            DateOfServiceOfOrder: new DateOnly(2026, 1, 20),
            AssessedTotalIncome: 5_000_000m,
            ReturnedTotalIncome: 2_000_000m,
            TotalDisputedAdditions: 3_000_000m,
            DisputedTaxDemand: 900_000m,
            CondonationReason: null,
            StatementOfFacts: "Firm A confidential statement of facts",
            ReliefSought: "Delete addition u/s 68"));
        createRes.EnsureSuccessStatusCode();
        var appealA = (await createRes.Content.ReadFromJsonAsync<TaxAppealDto>())!;

        Assert.Contains((await httpA.GetFromJsonAsync<List<TaxAppealDto>>("/api/tax-litigation/appeals"))!, a => a.Id == appealA.Id);
        Assert.Equal(HttpStatusCode.OK, (await httpA.GetAsync($"/api/tax-litigation/appeals/{appealA.Id}/dossier")).StatusCode);

        var listB = await httpB.GetFromJsonAsync<List<TaxAppealDto>>("/api/tax-litigation/appeals");
        Assert.DoesNotContain(listB!, a => a.Id == appealA.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/tax-litigation/appeals/{appealA.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/tax-litigation/appeals/{appealA.Id}/dossier")).StatusCode);
    }

    [Fact]
    public async Task EsgCsr_FirmB_CannotListReadOrExport_FirmAReport()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 ESG A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 ESG B");

        var brsrRes = await httpA.PostAsJsonAsync("/api/esg-csr/brsr", new SaveBrsrReportRequest(
            Id: null,
            ClientId: clientA.Id,
            FinancialYear: "2025-26",
            TurnoverInCrores: 1200m,
            DieselConsumedLitres: 5000m,
            NaturalGasConsumedSm3: 1000m,
            GridElectricityPurchasedMwh: 450m,
            TotalWaterWithdrawalKl: 2000m,
            TotalWaterConsumptionKl: 1800m,
            OperatesZeroLiquidDischarge: true,
            TotalEnergyConsumptionGj: 3200m,
            RenewableEnergySharePct: 35m,
            LostTimeInjuryFrequencyRateLtifr: 0.1m,
            FatalitiesCount: 0,
            PoshComplaintsReceived: 0,
            PoshComplaintsResolved: 0,
            MedianRemunerationLakhs: 9.5m,
            TotalPermanentEmployees: 400,
            FemaleEmployeesCount: 140,
            TotalBoardDirectors: 8,
            FemaleBoardDirectors: 3,
            TotalKmpCount: 4,
            FemaleKmpCount: 1,
            AssuranceType: "Reasonable"));
        brsrRes.EnsureSuccessStatusCode();
        var brsrA = (await brsrRes.Content.ReadFromJsonAsync<BrsrCoreReportDto>())!;

        Assert.Equal(HttpStatusCode.OK, (await httpA.GetAsync($"/api/esg-csr/brsr/{brsrA.Id}/dossier")).StatusCode);

        var listB = await httpB.GetFromJsonAsync<List<BrsrCoreReportDto>>("/api/esg-csr/brsr");
        Assert.DoesNotContain(listB!, b => b.Id == brsrA.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/esg-csr/brsr/{brsrA.Id}")).StatusCode);
        Assert.False((await httpB.GetAsync($"/api/esg-csr/brsr/{brsrA.Id}/dossier")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task IbcCirp_FirmB_CannotListReadOrExport_FirmACase()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 IBC A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 IBC B");

        var caseRes = await httpA.PostAsJsonAsync("/api/ibc-cirp/cases", new SaveCirpCaseRequest(
            Id: null,
            ClientId: clientA.Id,
            CorporateDebtorName: "Deccan Forgings Pvt Ltd",
            Cin: "U28910MH2010PTC765111",
            NcltBench: "Mumbai Bench-III",
            CourtOrderNumber: "CP(IB)-765/MB/2026",
            AdmissionDate: new DateOnly(2026, 2, 1),
            IrpName: "K. Subramanian",
            IrpIpRegNumber: "IBBI/IPA-001/IP-P00765/2025-26/10001",
            RpName: "K. Subramanian",
            RpIpRegNumber: "IBBI/IPA-001/IP-P00765/2025-26/10001",
            MoratoriumSection14Declared: true,
            Stage: CirpStage.CocConstituted,
            StatusNote: "Confidential IM preparation"));
        caseRes.EnsureSuccessStatusCode();
        var caseA = (await caseRes.Content.ReadFromJsonAsync<CirpCaseDto>())!;

        Assert.Equal(HttpStatusCode.OK, (await httpA.GetAsync($"/api/ibc-cirp/cases/{caseA.Id}/im-dossier")).StatusCode);

        var listB = await httpB.GetFromJsonAsync<List<CirpCaseDto>>("/api/ibc-cirp/cases");
        Assert.DoesNotContain(listB!, c => c.Id == caseA.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/ibc-cirp/cases/{caseA.Id}")).StatusCode);
        Assert.False((await httpB.GetAsync($"/api/ibc-cirp/cases/{caseA.Id}/im-dossier")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task UaeTax_FirmB_CannotListReadOrExport_FirmAProfileAndReturn()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 UAE A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 UAE B");

        var profRes = await httpA.PostAsJsonAsync("/api/uae-tax/profiles", new CreateOrUpdateTaxProfileRequest(
            ClientId: clientA.Id,
            CorporateTaxTrn: "100456789000003",
            Emirate: "Dubai",
            FreeZoneName: "Mainland",
            Category: UaeTaxpayerCategory.ResidentJuridicalPerson,
            FreeZoneRegime: FreeZoneRegime.Mainland,
            FinancialYearStartMonth: 1,
            IsMneGroupConstituent: false,
            AccountingStandard: "IFRS",
            AuditedFinancialsAvailable: true));
        profRes.EnsureSuccessStatusCode();
        var profileA = (await profRes.Content.ReadFromJsonAsync<UaeTaxProfileDto>())!;

        var retRes = await httpA.PostAsJsonAsync("/api/uae-tax/returns", new SaveUaeCorporateTaxReturnRequest(
            TaxProfileId: profileA.Id,
            ReturnYear: 2025,
            TaxPeriodStart: new DateOnly(2025, 1, 1),
            TaxPeriodEnd: new DateOnly(2025, 12, 31),
            GrossRevenue: 4_500_000m,
            CostOfSales: 2_000_000m,
            OperatingExpenses: 1_000_000m,
            NetAccountingProfitLoss: 1_500_000m,
            SmallBusinessReliefElection: SmallBusinessReliefStatus.NotEligible,
            PriorYear1Revenue: 3_800_000m,
            PriorYear2Revenue: 3_500_000m,
            QualifyingRevenue: 0m,
            NonQualifyingRevenue: 0m,
            ExemptIncome: 0m,
            UnrealizedGainsLossesAdjustment: 0m,
            EntertainmentExpenditureTotal: 20_000m,
            FinesAndPenaltiesDisallowed: 0m,
            RecoverableVatDisallowed: 0m,
            DonationsToUnapprovedEntitiesDisallowed: 0m,
            NetInterestExpense: 0m,
            AdjustedEbitda: 1_600_000m,
            BroughtForwardTaxLosses: 0m,
            ForeignTaxCreditReliefAed: 0m,
            ExchangeRateToInr: 23.0m));
        retRes.EnsureSuccessStatusCode();
        var returnA = (await retRes.Content.ReadFromJsonAsync<UaeCorporateTaxReturnDto>())!;

        Assert.Equal(HttpStatusCode.OK, (await httpA.GetAsync($"/api/uae-tax/returns/{returnA.Id}/export-emaratax")).StatusCode);

        var profilesB = await httpB.GetFromJsonAsync<List<UaeTaxProfileDto>>("/api/uae-tax/profiles");
        Assert.DoesNotContain(profilesB!, p => p.Id == profileA.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/uae-tax/profiles/{profileA.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/uae-tax/returns/{returnA.Id}")).StatusCode);
        Assert.Empty((await httpB.GetFromJsonAsync<List<UaeCorporateTaxReturnDto>>($"/api/uae-tax/profiles/{profileA.Id}/returns"))!);
        Assert.False((await httpB.GetAsync($"/api/uae-tax/returns/{returnA.Id}/export-emaratax")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task PracticeHealth_FirmB_CannotListOrRead_FirmAValuation()
    {
        var (_, httpA, _) = await CreateFirmWithClientAsync("H9 PracticeHealth A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 PracticeHealth B");

        var valRes = await httpA.PostAsJsonAsync("/api/practice-health/valuation", new SaveValuationRequest(
            ValuationName: "FirmA Confidential Valuation FY26",
            ValuationDate: new DateOnly(2026, 3, 31),
            Method: ValuationMethod.BlendedWeight,
            AnnualGrossRevenue: 50_000_000m,
            RecurringComplianceRevenue: 35_000_000m,
            AdvisoryAndOneOffRevenue: 15_000_000m,
            Ebitda: 18_000_000m,
            PartnerNormalizedCompensation: 6_000_000m,
            NetWorkingCapital: 4_000_000m,
            NetTangibleAssets: 2_500_000m,
            ProjectedRevenueGrowthRate: 15m,
            DiscountRateWacc: 14m,
            TerminalGrowthRate: 4m,
            ForecastYears: 5,
            RevenueMultipleBase: 2.2m,
            EbitdaMultipleBase: 6.0m,
            AuditFranchiseStickinessPremiumPct: 10m,
            PartnerConcentrationDiscountPct: 5m,
            RecurringRevenuePremiumPct: 8m,
            Notes: "Partner buyout model"));
        valRes.EnsureSuccessStatusCode();
        var valA = (await valRes.Content.ReadFromJsonAsync<PracticeValuationDto>())!;

        var listB = await httpB.GetFromJsonAsync<List<PracticeValuationDto>>("/api/practice-health/valuation");
        Assert.DoesNotContain(listB!, v => v.Id == valA.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/practice-health/valuation/{valA.Id}")).StatusCode);
    }

    [Fact]
    public async Task LedgerSync_FirmB_CannotListOrGenerateBridgeBundle_ForFirmAAgent()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 LedgerSync A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 LedgerSync B");

        var createRes = await httpA.PostAsJsonAsync("/api/ledger-sync/agents", new CreateOrUpdateAgentConfigRequest(
            Id: null,
            ClientId: clientA.Id,
            AgentName: "FirmA Tally Gateway",
            ErpType: ErpType.TallyPrime,
            HostUrl: "http://localhost:9000",
            CompanyName: "FirmA Books Pvt Ltd",
            SyncFrequencyMinutes: 15,
            SyncDaybook: true,
            SyncMasters: true,
            SyncBankFeeds: false));
        createRes.EnsureSuccessStatusCode();
        var agentA = (await createRes.Content.ReadFromJsonAsync<ErpSyncAgentConfigDto>())!;

        var listB = await httpB.GetFromJsonAsync<List<ErpSyncAgentConfigDto>>("/api/ledger-sync/agents");
        Assert.DoesNotContain(listB!, a => a.Id == agentA.Id);
        Assert.False((await httpB.PostAsync($"/api/ledger-sync/agents/{agentA.Id}/bridge-bundle", null)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task ConnectedBanking_FirmB_CannotListSyncOrSubmit_FirmAAccountAndPayouts()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 Banking A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 Banking B");

        var bankRes = await httpA.PostAsJsonAsync("/api/bank/accounts", new CreateBankAccountRequest(
            clientA.Id, "FirmA Current", "HDFC Bank", "Fort", "502000765111", "HDFC0000001", "Current", 1_000_000m, "INR"));
        bankRes.EnsureSuccessStatusCode();
        var bankA = (await bankRes.Content.ReadFromJsonAsync<BankAccountDto>())!;

        var connRes = await httpA.PostAsJsonAsync("/api/connected-banking/accounts/connect", new ConnectBankRequest(
            BankAccountId: bankA.Id,
            Provider: BankIntegrationProvider.HdfcSmartHub,
            CorporateId: "CORP765A",
            UserId: "MAKER765",
            ApiKey: "key-firm-a",
            ApiSecret: "sec-firm-a",
            WebhookSecret: "wh-sec-a"));
        connRes.EnsureSuccessStatusCode();

        var payoutRes = await httpA.PostAsJsonAsync("/api/connected-banking/payouts", new CreatePayoutBatchRequest(
            BankAccountId: bankA.Id,
            Title: "Vendor Run 765",
            MakerRemarks: "Monthly GST vendor batch",
            ScheduledExecutionDate: null,
            Items:
            [
                new CreatePayoutItemInput(PayoutItemType.VendorInvoice, "Alpha Supplies", "001122334455", "ICIC0000001", "AAACA1111A", 50_000m, PayoutPaymentMode.Neft, "Inv 101", "INV-101")
            ]));
        payoutRes.EnsureSuccessStatusCode();
        var batchA = (await payoutRes.Content.ReadFromJsonAsync<PayoutBatchDto>())!;

        var accountsB = await httpB.GetFromJsonAsync<List<ConnectedBankSummaryDto>>("/api/connected-banking/accounts");
        Assert.DoesNotContain(accountsB!, a => a.BankAccountId == bankA.Id);

        var payoutsB = await httpB.GetFromJsonAsync<List<PayoutBatchDto>>("/api/connected-banking/payouts");
        Assert.DoesNotContain(payoutsB!, b => b.Id == batchA.Id);

        Assert.False((await httpB.PostAsync($"/api/connected-banking/accounts/{bankA.Id}/sync", null)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await httpB.PostAsync($"/api/connected-banking/payouts/{batchA.Id}/submit", null)).StatusCode);
    }

    [Fact]
    public async Task PartnerCompanion_FirmB_DoesNotSeeFirmAPulseAuditOrPin()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 Partner A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 Partner B");

        (await httpA.PostAsJsonAsync("/api/partner-companion/quick-pin/setup", new SetupQuickPinRequest("4829", true))).EnsureSuccessStatusCode();
        var engRes = await httpA.PostAsJsonAsync("/api/audit/engagements", new CreateAuditEngagementRequest(
            clientA.Id, "2025-26", AuditType.Statutory, "H9 Partner Audit A", null, null, null, null, BenchmarkType.Revenue, 5_000_000m));
        engRes.EnsureSuccessStatusCode();
        var engA = (await engRes.Content.ReadFromJsonAsync<AuditEngagementDto>())!;

        var pulseB = await httpB.GetFromJsonAsync<PartnerActionCenterResponse>("/api/partner-companion/pulse");
        Assert.NotNull(pulseB);
        Assert.False(pulseB.Security.HasQuickPin);
        Assert.DoesNotContain(pulseB.PendingAudits, a => a.Id == engA.Id);

        var pinVerifyB = await httpB.PostAsJsonAsync("/api/partner-companion/quick-pin/verify", new VerifyQuickPinRequest("4829"));
        if (pinVerifyB.IsSuccessStatusCode)
        {
            var verifyBody = await pinVerifyB.Content.ReadFromJsonAsync<QuickPinVerificationResult>();
            Assert.False(verifyBody!.Success);
        }

        Assert.Equal(HttpStatusCode.NotFound,
            (await httpB.PostAsJsonAsync($"/api/partner-companion/audit/{engA.Id}/quick-sign",
                new QuickSignAuditRequest("123456", "26123456ABCDEF1234", "Cross-firm test"))).StatusCode);
    }

    [Fact]
    public async Task PartnerCompanion_QuickSign_SignsTheAuditAndLogsAnApproval()
    {
        var (_, http, client) = await CreateFirmWithClientAsync("Quick sign");
        var engRes = await http.PostAsJsonAsync("/api/audit/engagements", new CreateAuditEngagementRequest(
            client.Id, "2025-26", AuditType.Statutory, "Quick sign audit", null, null, null, null, BenchmarkType.Revenue, 5_000_000m));
        engRes.EnsureSuccessStatusCode();
        var eng = (await engRes.Content.ReadFromJsonAsync<AuditEngagementDto>())!;
        (await http.PutAsJsonAsync($"/api/audit/engagements/{eng.Id}/status", new UpdateEngagementStatusRequest(
            Status: EngagementStatus.PartnerSignoff, AuditOpinion: AuditOpinion.Unmodified))).EnsureSuccessStatusCode();

        var res = await http.PostAsJsonAsync($"/api/partner-companion/audit/{eng.Id}/quick-sign",
            new QuickSignAuditRequest("123456", "26123456ABCDEF1234", "Signed on mobile"));
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SecurityCompliance_FirmB_ControlsAndWhitepaper_AreIsolatedFromFirmA()
    {
        var (_, httpA, _) = await CreateFirmWithClientAsync("H9 SecComp A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 SecComp B");

        var controlsA = await httpA.GetFromJsonAsync<List<SecurityControlEvidenceDto>>("/api/security-compliance/controls");
        Assert.NotNull(controlsA);
        Assert.NotEmpty(controlsA);
        var code = controlsA[0].ControlCode;

        const string secretMarker = "FirmA-Confidential-SOC2-Evidence-765";
        const string firmAPartner = "FirmA-Managing-Partner-765";
        (await httpA.PostAsJsonAsync($"/api/security-compliance/controls/{Uri.EscapeDataString(code)}",
            new UpdateControlEvidenceRequest("Compliant", secretMarker))).EnsureSuccessStatusCode();
        (await httpA.PostAsJsonAsync("/api/security-compliance/certify",
            new CertifySecurityAssessmentRequest(firmAPartner, "654321", null))).EnsureSuccessStatusCode();

        var whitepaperA = await httpA.GetStringAsync("/api/security-compliance/whitepaper");
        Assert.Contains(firmAPartner, whitepaperA);

        var controlsB = await httpB.GetFromJsonAsync<List<SecurityControlEvidenceDto>>("/api/security-compliance/controls");
        Assert.DoesNotContain(controlsB!, c => c.EvidenceNotes == secretMarker);

        var whitepaperB = await httpB.GetStringAsync("/api/security-compliance/whitepaper");
        Assert.DoesNotContain(firmAPartner, whitepaperB);
    }

    [Fact]
    public async Task Aqmm_FirmB_ScorecardQuestionsAndDossier_AreIsolatedFromFirmA()
    {
        var (_, httpA, _) = await CreateFirmWithClientAsync("H9 AQMM A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 AQMM B");

        var questionsA = await httpA.GetFromJsonAsync<List<AqmmQuestionResponseDto>>("/api/aqmm/questions");
        Assert.NotNull(questionsA);
        Assert.NotEmpty(questionsA);
        var first = questionsA[0];

        const string aqmmMarker = "FirmA-ICAI-PeerReview-Workpaper-765";
        (await httpA.PostAsJsonAsync("/api/aqmm/responses",
            new UpdateAqmmResponseRequest(first.QuestionCode, first.MaxPoints, "Partner reviewed", aqmmMarker))).EnsureSuccessStatusCode();

        var dossierA = await httpA.GetStringAsync("/api/aqmm/dossier");
        Assert.Contains(aqmmMarker, dossierA);

        var questionsB = await httpB.GetFromJsonAsync<List<AqmmQuestionResponseDto>>("/api/aqmm/questions");
        Assert.DoesNotContain(questionsB!, q => q.EvidenceReference == aqmmMarker);

        var dossierB = await httpB.GetStringAsync("/api/aqmm/dossier");
        Assert.DoesNotContain(aqmmMarker, dossierB);
    }

    [Fact]
    public async Task CommunicationGateway_FirmB_StatusAndOutbox_DoNotSeeFirmADispatches()
    {
        var (_, httpA, _) = await CreateFirmWithClientAsync("H9 CommGW A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 CommGW B");

        var uniqueEmail = $"comm-isolation-{Guid.NewGuid():N}@firma.example";
        var testEmailRes = await httpA.PostAsJsonAsync("/api/communications/gateway/test-email",
            new TestEmailRequest(uniqueEmail, "H9 CommGW Secret Subject", "Confidential Firm A body"));
        testEmailRes.EnsureSuccessStatusCode();

        var overviewA = await httpA.GetFromJsonAsync<CommunicationsOverviewDto>("/api/communications/gateway/status");
        Assert.Contains(overviewA!.RecentDispatches, n => n.ToAddress == uniqueEmail);

        var overviewB = await httpB.GetFromJsonAsync<CommunicationsOverviewDto>("/api/communications/gateway/status");
        Assert.DoesNotContain(overviewB!.RecentDispatches, n => n.ToAddress == uniqueEmail);

        var notifsB = await httpB.GetFromJsonAsync<NotificationPage>("/api/notifications?take=50");
        Assert.DoesNotContain(notifsB!.Items, n => n.ToAddress == uniqueEmail);
    }

    [Fact]
    public async Task TaxCopilot_FirmB_CannotListReadOrExport_FirmADefenseDraft()
    {
        var (_, httpA, clientA) = await CreateFirmWithClientAsync("H9 TaxCopilot A");
        var (_, httpB, _) = await CreateFirmWithClientAsync("H9 TaxCopilot B");

        var noticeRes = await httpA.PostAsJsonAsync("/api/tax-notices", new CreateTaxNoticeRequest(
            ClientId: clientA.Id,
            Authority: TaxAuthority.IncomeTax,
            Category: NoticeCategory.Reassessment148_148A,
            Section: "Sec 148A(b)",
            NoticeNumber: "ITBA/AST/F/148A/765",
            Din: "ITBA/COM/F/17/2025-26/1068834928(1)",
            AssessmentYear: "2024-25",
            FinancialYear: "2023-24",
            IssueDate: new DateOnly(2026, 2, 1),
            DueDate: new DateOnly(2026, 2, 15),
            DemandAmount: 1_200_000m,
            RefundDisallowed: 0m,
            Subject: "Firm A confidential reassessment notice",
            Description: "Reopening notice test",
            AssignedToUserId: null,
            OfficerName: "ITO Ward 1",
            OfficerJurisdiction: "Delhi"));
        noticeRes.EnsureSuccessStatusCode();
        var noticeA = (await noticeRes.Content.ReadFromJsonAsync<TaxNoticeDto>())!;

        var draftRes = await httpA.PostAsJsonAsync("/api/tax-copilot/drafts", new CreateDefenseDraftRequest(
            NoticeId: noticeA.Id,
            Title: "Firm A Sec 148A Objection",
            Subject: "Preliminary objection under Sec 148A",
            AddressedTo: "NFAC Assessing Officer",
            PreliminaryObjections: ["Notice issued beyond limitation period."],
            FactualMatrix: null,
            MeritGrounds: null,
            CitedPrecedents: null,
            PrayerForRelief: "Drop proceedings u/s 148A(d).",
            AnnexureIndex: null));
        draftRes.EnsureSuccessStatusCode();
        var draftA = (await draftRes.Content.ReadFromJsonAsync<TaxDefenseDraftDto>())!;

        Assert.Equal(HttpStatusCode.OK, (await httpA.GetAsync($"/api/tax-copilot/drafts/{draftA.Id}/export-html")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await httpB.GetAsync($"/api/tax-copilot/drafts/{draftA.Id}")).StatusCode);
        Assert.Empty((await httpB.GetFromJsonAsync<List<TaxDefenseDraftDto>>($"/api/tax-copilot/notices/{noticeA.Id}/drafts"))!);
        Assert.False((await httpB.GetAsync($"/api/tax-copilot/drafts/{draftA.Id}/export-html")).IsSuccessStatusCode);
    }
}
