using CaDesk.Application.Abstractions;
using CaDesk.Application.Tax;
using CaDesk.Domain.AdvanceTax;
using CaDesk.Domain.Clients;
using CaDesk.Domain.CostAudit;
using CaDesk.Domain.RelatedParty;
using CaDesk.Domain.SecretarialAudit;
using CaDesk.Domain.Tax;
using Xunit;

namespace CaDesk.UnitTests;

/// <summary>Reports and returns must state only what was entered or checked.</summary>
public class NoUnprovenClaimsUnitTests
{
    // ---- audit checklists ----
    [Fact]
    public void A_new_secretarial_checklist_is_not_reviewed_and_carries_no_audit_remark()
    {
        var items = SecretarialAuditEngine.SeedBaselineChecklist(Guid.NewGuid(), Guid.NewGuid(), isListed: true);
        Assert.All(items, i => Assert.Equal("NotReviewed", i.ComplianceStatus));
        Assert.All(items, i => Assert.Equal("", i.AuditorRemarks));
    }

    [Fact]
    public void Mr3_gives_no_clean_opinion_while_an_item_is_not_reviewed()
    {
        var eng = new SecretarialAuditEngagement
        {
            FinancialYear = "2025-26",
            ChecklistItems = [new() { ComplianceStatus = "Complied" }, new() { ComplianceStatus = "NotReviewed" }],
        };
        SecretarialAuditEngine.RecalculateSummary(eng);
        var draft = SecretarialAuditEngine.GenerateFormMR3(eng, "Acme Ltd", "1 MG Road, Kochi");
        Assert.Contains("DRAFT", draft);
        Assert.Contains("1 of 2 checklist items", draft);
        Assert.DoesNotContain("were observed", draft);
        Assert.DoesNotContain("New Delhi", draft);

        eng.ChecklistItems[1].ComplianceStatus = "Complied";
        SecretarialAuditEngine.RecalculateSummary(eng);
        var final = SecretarialAuditEngine.GenerateFormMR3(eng, "Acme Ltd", "1 MG Road, Kochi");
        Assert.DoesNotContain("DRAFT", final);
        Assert.Contains("were observed", final);
    }

    [Theory]
    [InlineData("2025-26", "31ST MARCH, 2026")]
    public void Mr3_writes_the_year_end_in_full(string fy, string expected) =>
        Assert.Contains(expected, SecretarialAuditEngine.GenerateFormMR3(new SecretarialAuditEngagement { FinancialYear = fy }, "Acme Ltd", ""));

    [Fact]
    public void New_cost_record_heads_are_not_reviewed_and_cra3_gives_no_opinion_until_they_are()
    {
        var eng = new CostAuditEngagement { RecordHeads = CostAuditEngine.GetStandardCostRecordHeads(Guid.NewGuid(), Guid.NewGuid()) };
        Assert.All(eng.RecordHeads, h => Assert.Equal("NotReviewed", h.Status));
        Assert.All(eng.RecordHeads, h => Assert.Equal("", h.RecordMaintenanceSystem));
        CostAuditEngine.RecalculateEngagementSummary(eng);
        var draft = CostAuditEngine.GenerateFormCra3Report(eng, null);
        Assert.Contains("DRAFT", draft);
        Assert.DoesNotContain("give a true and fair view", draft);

        eng.RecordHeads.ForEach(h => h.Status = "Compliant");
        CostAuditEngine.RecalculateEngagementSummary(eng);
        Assert.Equal(100m, eng.RecordsComplianceScorePct);
        Assert.Contains("give a true and fair view", CostAuditEngine.GenerateFormCra3Report(eng, null));
    }

    // ---- related parties ----
    [Fact]
    public void A_deal_with_no_benchmark_is_not_called_arms_length()
    {
        var tx = new RelatedPartyTransaction
        {
            TransactionType = "PurchaseOfGoods", TransactionAmount = 20_000_000m, BenchmarkArmLengthPrice = 0m, IsOrdinaryCourseOfBusiness = true,
        };
        RelatedPartyEngine.EvaluateTransaction(tx, 100_000_000m, 50_000_000m);
        Assert.False(tx.IsArmLength);
        Assert.False(tx.Section40A2bRisk); // untested is not the same as excessive
        Assert.True(tx.RequiresShareholderApproval); // the arm's length exemption has not been shown
        Assert.Contains("NOT TESTED", RelatedPartyEngine.GenerateMbp4Register([tx], "Acme Ltd", "2025-26"));
        Assert.DoesNotContain("have been verified", RelatedPartyEngine.GenerateMbp4Register([tx], "Acme Ltd", "2025-26"));
    }

    // ---- AIS ----
    private static ParsedAisResult Ais(string body) =>
        AnnualInformationStatementParser.Parse($$"""{ "pan": "ABCDE1234F", "financialYear": "2025-26", {{body}} }""");

    private static ParsedAisResult Sft(string code, string description, string extra = "") =>
        Ais($$"""
            "sftDetails": [ { "infoCode": "{{code}}", "description": "{{description}}", "amount": 1000000 {{extra}} } ]
            """);

    // Form 61A codes: 005 time deposit made, 006 card bill paid, 015 dividend, 016 interest, 017 securities, 018 fund units
    [Theory]
    [InlineData("SFT-005", "Time deposits", 0, 0, 0)]
    [InlineData("SFT-006", "Payment of credit card bills", 0, 0, 0)]
    [InlineData("SFT-004", "Cash deposits in savings account", 0, 0, 0)]
    [InlineData("SFT-012", "Purchase of immovable property", 0, 0, 0)]
    [InlineData("SFT-015", "Dividend income", 0, 0, 1000000)]
    [InlineData("SFT-016(SB)", "Interest income", 1000000, 0, 0)]
    [InlineData("SFT-016(TD)", "Interest income", 0, 1000000, 0)]
    [InlineData("SFT-018(EMF)", "Sale of units of mutual fund", 0, 0, 0)]
    [InlineData("", "Interest from savings bank", 1000000, 0, 0)]
    [InlineData("", "Interest from fixed deposit", 0, 1000000, 0)]
    public void Only_income_codes_count_as_income(string code, string description, int savings, int deposits, int dividend)
    {
        var r = Sft(code, description);
        Assert.Equal((savings, deposits, dividend), (r.SavingsInterest, r.FixedDepositInterest, r.DividendIncome));
    }

    [Theory]
    [InlineData("SFT-017(LES)")]
    [InlineData("SFT-018(EMF)")]
    public void A_sale_with_no_cost_gives_no_gain_and_a_warning(string code)
    {
        var r = Sft(code, "Sale of securities");
        Assert.Equal(0m, r.CapitalGainsStcg + r.CapitalGainsLtcg);
        Assert.Contains(r.Warnings, w => w.Contains("cost") && w.Contains("1,000,000"));
        var known = Sft(code, "Sale of securities", ", \"costOfAcquisition\": 600000");
        Assert.Equal(400000m, known.CapitalGainsStcg);
    }

    [Fact]
    public void A_purchase_is_not_a_sale() => Assert.Empty(Sft("SFT-017(Pur)", "Purchase of securities").Warnings);

    [Fact]
    public void A_listed_share_sale_with_no_cost_is_not_all_gain()
    {
        var r = Ais("\"securities\": [ { \"scripName\": \"X\", \"saleValue\": 250000, \"isLongTerm\": true } ]");
        Assert.Equal(0m, r.CapitalGainsLtcg);
        Assert.Single(r.Warnings);
    }

    [Theory]
    [InlineData("\"financialYear\": \"abcd\"")]
    [InlineData("\"financialYear\": \"2025-27\"")]
    [InlineData("\"financialYear\": \"2025-26\", \"assessmentYear\": \"2025-26\"")]
    public void A_year_that_cannot_be_right_is_refused(string years) =>
        Assert.Throws<RequestValidationException>(() => AnnualInformationStatementParser.Parse($$"""{ "pan": "ABCDE1234F", {{years}} }"""));

    // ---- section 234C counts tax by the day it was paid ----
    [Fact]
    public void Tax_paid_after_the_due_date_does_not_count_for_that_instalment()
    {
        var inst = AdvanceTaxInterestEngine.GenerateInstallmentSchedule(Guid.NewGuid(), "2025-26", 100_000m, false);
        inst[0].AmountPaid = 15_000m;
        inst[0].ChallanDate = new DateOnly(2025, 7, 20); // due 15 June
        AdvanceTaxInterestEngine.RecalculateSection234C(inst, 100_000m, false);
        Assert.Equal(450m, inst[0].Interest234c); // 15,000 x 1% x 3 months
        Assert.Equal(900m, inst[1].Interest234c); // (45,000 - 15,000) x 1% x 3 months: counts from July
    }

    [Fact]
    public void Presumptive_tax_paid_after_15_March_carries_one_month()
    {
        var inst = AdvanceTaxInterestEngine.GenerateInstallmentSchedule(Guid.NewGuid(), "2025-26", 100_000m, true);
        inst[0].AmountPaid = 100_000m;
        inst[0].ChallanDate = new DateOnly(2026, 3, 25);
        AdvanceTaxInterestEngine.RecalculateSection234C(inst, 100_000m, true);
        Assert.Equal(1_000m, inst[0].Interest234c);
    }

    // ---- return files say when a figure is a placeholder ----
    private static IncomeTaxJsonExportResult ExportItr2(CalculatePersonalExtendedTaxRequest req)
    {
        var client = new Client { Id = req.ClientId, Name = "Vikram Menon", EntityType = "Individual", TaxIds = new() { ["PAN"] = "ABCPV2222K" } };
        var ext = PersonalTaxExtendedEngine.Compute(req);
        var comp = new TaxComputation
        {
            ClientId = client.Id, AssessmentYear = "2026-27", FinancialYear = "2025-26", TaxpayerCategory = TaxpayerCategory.Individual, OptedRegime = "old",
            AdvanceTaxPaid = req.AdvanceTaxPaid,
        };
        return Itr2JsonBuilder.Build(comp, client, ext, new ExportItrJsonRequest(City: "Thrissur", PinCode: "680001", StateCode: "16"));
    }

    private static CalculatePersonalExtendedTaxRequest Itr2Request() => new(
        ClientId: Guid.NewGuid(), AssessmentYear: "2026-27", FinancialYear: "2025-26", ReturnFormType: "ITR-2",
        TaxpayerCategory: TaxpayerCategory.Individual, OptedRegime: "old");

    [Fact]
    public void Crypto_dates_that_were_not_entered_are_flagged()
    {
        var r = ExportItr2(Itr2Request() with { VdaConsideration = 500_000m, VdaCostOfAcquisition = 200_000m });
        Assert.Contains("ScheduleVDA", r.JsonContent);
        Assert.Contains(r.Issues, i => i.Code == "CBDT-DATE" && i.Message.Contains("virtual digital asset"));
    }

    [Fact]
    public void Tax_paid_without_a_challan_is_flagged()
    {
        var r = ExportItr2(Itr2Request() with { Employers = [new SalaryEmployerInput("Infosys Ltd", "BLRI01234A", "OTH", 2_800_000m, 420_000m)], AdvanceTaxPaid = 50_000m });
        Assert.Contains("0002430", r.JsonContent);
        Assert.Contains(r.Issues, i => i.Code == "CBDT-CHALLAN");
    }
}
