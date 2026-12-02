using CaDesk.Domain.Mca;
using CaDesk.Domain.Tax;
using CaDesk.Domain.Tds;

namespace CaDesk.UnitTests;

/// <summary>Form 121 / 15G / 15H, ITR-U, LLP Forms 8 / 11 and trust audit reports: the rules, checked against the law.</summary>
public class ComplianceModulesUnitTests
{
    // ------------------------------------------------------------ nil-TDS declarations

    private static NilTdsDeclarationAssessment Declare(int year, string status = DeclarantStatus.Individual, bool resident = true,
        DateOnly? dob = null, string? pan = "ABCPK1234F", decimal income = 300_000, decimal tax = 0, decimal covered = 300_000) =>
        NilTdsDeclarationRules.Assess(new(year, status, resident, dob ?? new DateOnly(1990, 1, 1), pan, income, tax, covered));

    [Fact]
    public void Form121_replaces_15G_and_15H_from_tax_year_2026_27()
    {
        Assert.Equal(NilTdsForm.Form15G, Declare(2025).Form);
        Assert.Equal(NilTdsForm.Form15H, Declare(2025, dob: new DateOnly(1960, 1, 1)).Form);
        Assert.Equal(NilTdsForm.Form121, Declare(2026).Form);
        Assert.Equal(NilTdsForm.Form121, Declare(2026, dob: new DateOnly(1950, 1, 1)).Form);
        Assert.Contains("393(6)", Declare(2026).LawReference);
    }

    [Fact]
    public void Companies_firms_non_residents_and_missing_PAN_are_refused()
    {
        Assert.False(Declare(2026, status: DeclarantStatus.Company).Eligible);
        Assert.False(Declare(2026, status: DeclarantStatus.Firm).Eligible);
        Assert.False(Declare(2026, resident: false).Eligible);
        Assert.False(Declare(2026, pan: null).Eligible);
        Assert.False(Declare(2026, pan: "BAD").Eligible);
        Assert.False(Declare(2026, tax: 1).Eligible);
        Assert.True(Declare(2026, status: DeclarantStatus.Huf).Eligible);
    }

    [Fact]
    public void Below_60_the_income_covered_must_stay_within_the_basic_exemption_limit()
    {
        Assert.False(Declare(2025, covered: 450_000).Eligible);                                   // ₹4 lakh limit from 2025-26
        Assert.True(Declare(2025, covered: 400_000).Eligible);
        Assert.True(Declare(2025, dob: new DateOnly(1955, 6, 1), covered: 900_000).Eligible);     // 15H: no such limit
        Assert.Equal(60, NilTdsDeclarationRules.AgeDuringYear(new DateOnly(1966, 3, 15), 2025));   // turns 60 during the year
    }

    [Fact]
    public void Statement_due_dates_and_UIN_follow_the_rules()
    {
        Assert.Equal(new DateOnly(2025, 7, 15), NilTdsDeclarationRules.StatementDueDate("15G", new DateOnly(2025, 5, 10)));
        Assert.Equal(new DateOnly(2026, 1, 15), NilTdsDeclarationRules.StatementDueDate("15H", new DateOnly(2025, 12, 31)));
        Assert.Equal(new DateOnly(2026, 4, 30), NilTdsDeclarationRules.StatementDueDate("15G", new DateOnly(2026, 2, 1)));
        Assert.Equal(new DateOnly(2027, 1, 7), NilTdsDeclarationRules.StatementDueDate("121", new DateOnly(2026, 12, 20)));
        Assert.Equal("G000000001/2025-26/MUMK12345B", NilTdsDeclarationRules.Uin("15G", 1, 2025, "mumk12345b"));
        Assert.Equal("H000000042", NilTdsDeclarationRules.UinSequence("15H", 42));
    }

    // ------------------------------------------------------------ updated return (ITR-U)

    private static UpdatedReturnResult ItrU(int ay, DateOnly filed, bool notice = false, bool assessed = false) =>
        UpdatedReturnRules.Evaluate(new(ay, filed, true, 100_000, 10_000, 0, 20_000, 0, 0,
            InResponseToReassessmentNotice: notice, AssessmentPendingOrCompleted: assessed));

    [Theory]
    [InlineData(2025, 0.25)] // AY 2025-26 on 2 Dec 2026: within 12 months
    [InlineData(2024, 0.50)]
    [InlineData(2023, 0.60)]
    [InlineData(2022, 0.70)] // last date 31 Mar 2027
    public void Additional_tax_rate_follows_the_48_month_bands(int ay, double rate) =>
        Assert.Equal((decimal)rate, ItrU(ay, new DateOnly(2026, 12, 2)).AdditionalTaxRate);

    [Fact]
    public void Additional_tax_is_on_tax_and_interest_still_payable()
    {
        var r = ItrU(2025, new DateOnly(2026, 12, 2));
        Assert.Equal(90_000m, r.AggregateTaxAndInterest);   // (100,000 - 20,000 paid) + 10,000 interest
        Assert.Equal(22_500m, r.AdditionalIncomeTax);
        Assert.Equal(112_500m, r.TotalPayable);
        Assert.True(r.CanFile);
    }

    [Fact]
    public void Updated_return_is_refused_outside_the_window_or_when_nothing_is_payable()
    {
        Assert.False(ItrU(2021, new DateOnly(2026, 1, 10)).CanFile);   // closed before the 48-month extension
        Assert.False(ItrU(2026, new DateOnly(2026, 12, 2)).CanFile);   // revised / belated return still possible
        Assert.False(ItrU(2024, new DateOnly(2026, 12, 2), assessed: true).CanFile);
        var none = UpdatedReturnRules.Evaluate(new(2025, new DateOnly(2026, 12, 2), true, 20_000, 0, 0, 20_000, 0, 0));
        Assert.False(none.CanFile);
    }

    [Fact]
    public void After_a_reassessment_notice_a_further_10_percent_applies()
    {
        var r = ItrU(2024, new DateOnly(2026, 12, 2), notice: true, assessed: true);
        Assert.True(r.CanFile);
        Assert.Equal(0.10m, r.ReassessmentSurchargeRate);
        Assert.Equal(54_000m, r.AdditionalIncomeTax);       // 60% of 90,000
    }

    // ------------------------------------------------------------ LLP Forms 8 / 11

    [Fact]
    public void LLP_fees_due_dates_and_tests()
    {
        Assert.Equal(400m, LlpCompliance.NormalFee(3_000_000m));
        Assert.Equal(50m, LlpCompliance.NormalFee(100_000m));
        Assert.Equal(3_200m, LlpCompliance.AdditionalFee(400m, 45, smallLlp: false).AdditionalFee);  // 8x
        Assert.Equal(1_600m, LlpCompliance.AdditionalFee(400m, 20, smallLlp: false).AdditionalFee);  // 4x
        Assert.Equal(1_150m, LlpCompliance.AdditionalFee(50m, 400, smallLlp: true).AdditionalFee);   // 15x + ₹10 x 40 days
        Assert.Equal(0m, LlpCompliance.AdditionalFee(400m, 0, smallLlp: false).AdditionalFee);
        Assert.Equal(new DateOnly(2026, 5, 30), LlpCompliance.DueDate(LlpCompliance.Form11, 2025));
        Assert.Equal(new DateOnly(2026, 10, 30), LlpCompliance.DueDate(LlpCompliance.Form8, 2025));
        Assert.True(LlpCompliance.AuditRequired(3_000_000m, 5_000_000m));
        Assert.False(LlpCompliance.AuditRequired(3_000_000m, 3_000_000m));
        Assert.True(LlpCompliance.IsSmallLlp(2_000_000m, 3_000_000m));
        Assert.True(LlpCompliance.Form11NeedsCsCertificate(6_000_000m, 1m));
        Assert.True(LlpCompliance.IsValidLlpin("aab-1234"));
        Assert.False(LlpCompliance.IsValidLlpin("U72200MH2021PTC123456"));
    }

    // ------------------------------------------------------------ trust / NPO audit report

    [Fact]
    public void Form_10B_or_10BB_up_to_2025_26_and_Form_112_after()
    {
        var tenBB = NpoAuditRules.Evaluate(new(2025, 10_000_000m, 10_000_000m, 0, 0, 8_500_000m, 0, 2_000_000m, 50_000m));
        Assert.Equal("10BB", tenBB.Form);
        Assert.Equal(new DateOnly(2026, 9, 30), tenBB.DueDate);
        Assert.Equal(0m, tenBB.ApplicationShortfall);

        var tenB = NpoAuditRules.Evaluate(new(2025, 10_000_000m, 10_000_000m, 5_000m, 0, 8_000_000m, 0, 2_000_000m, 250_000m));
        Assert.Equal("10B", tenB.Form);                       // any foreign contribution
        Assert.Equal(500_000m, tenB.ApplicationShortfall);
        Assert.Equal(45_000m, tenB.TaxOnAnonymousDonations);  // 30% of (2.5 lakh - 1 lakh)

        Assert.Equal("Small NPO", NpoAuditRules.Evaluate(new(2026, 10_000_000m, 10_000_000m, 800_000m, 0, 9_000_000m, 0, 0, 0)).Size);
        Assert.Equal("Large NPO", NpoAuditRules.Evaluate(new(2026, 60_000_000m, 60_000_000m, 0, 0, 55_000_000m, 0, 0, 0)).Size);
        Assert.False(NpoAuditRules.Evaluate(new(2026, 100_000m, 100_000m, 0, 0, 100_000m, 0, 0, 0)).AuditRequired);
        Assert.Equal(0m, NpoAuditRules.Evaluate(new(2025, 1m, 1m, 0, 0, 0, 0, 1_000_000m, 300_000m, WhollyReligious: true)).AnonymousDonationsTaxable);
    }
}
