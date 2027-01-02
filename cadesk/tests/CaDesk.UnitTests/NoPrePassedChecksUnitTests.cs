using CaDesk.Domain.Audit;
using CaDesk.Domain.BranchAudit;
using CaDesk.Domain.CostAudit;
using CaDesk.Domain.Engagements;
using CaDesk.Domain.EsgCsr;
using CaDesk.Domain.ForeignRemittance;
using CaDesk.Domain.Ibc;
using CaDesk.Domain.InternalAudit;
using CaDesk.Domain.Mca;
using CaDesk.Domain.RelatedParty;
using CaDesk.Domain.SecretarialAudit;
using CaDesk.Domain.TaxLitigation;
using CaDesk.Domain.TransferPricing;
using CaDesk.Domain.UaeTax;

namespace CaDesk.UnitTests;

/// <summary>Anything a person has to check or hold a document for starts as "no".</summary>
public class NoPrePassedChecksUnitTests
{
    public static TheoryData<Type, string> Checks() => new()
    {
        { typeof(ClientKycRecord), "SanctionsCheckCleared" }, { typeof(ClientKycRecord), "AdverseMediaCheckCleared" },
        { typeof(IndependentAuditorReport), "Clause143_3_a_InformationObtained" }, { typeof(IndependentAuditorReport), "Clause143_3_b_ProperBooksKept" },
        { typeof(IndependentAuditorReport), "Clause143_3_c_AgreementWithBooks" }, { typeof(IndependentAuditorReport), "Clause143_3_d_ComplianceWithAS" },
        { typeof(ForeignRemittanceAssessment), "HasTrc" }, { typeof(ForeignRemittanceAssessment), "HasForm10F" }, { typeof(ForeignRemittanceAssessment), "NoPeDeclaration" },
        { typeof(ForeignRemittanceAssessment), "BeneficialOwnershipConfirmed" }, { typeof(ForeignRemittanceAssessment), "MliPptPassed" },
        { typeof(BranchAuditOffice), "AccountingPoliciesConsistent" }, { typeof(BranchAuditOffice), "RelatedPartyTransactionsDisclosed" }, { typeof(BranchAuditOffice), "InternalControlsCommensurate" },
        { typeof(CostAuditEngagement), "AuditCommitteeRecommended" }, { typeof(BoardMeetingAuditRecord), "SecretarialStandardComplied" },
        { typeof(BoardResolution), "PassedUnanimously" },
        { typeof(BrsrCoreReport), "OperatesZeroLiquidDischarge" }, { typeof(PaperBookDocument), "IsCertified" },
        { typeof(TransferPricingStudy), "Rule10DDocumentationMaintained" }, { typeof(UaeTaxProfile), "AuditedFinancialsAvailable" },
        { typeof(CirpCase), "MoratoriumSection14Declared" }, { typeof(RelatedPartyTransaction), "IsOrdinaryCourseOfBusiness" },
    };

    [Theory]
    [MemberData(nameof(Checks))]
    public void A_new_record_does_not_start_with_the_check_passed(Type type, string check) =>
        Assert.Equal(false, type.GetProperty(check)!.GetValue(Activator.CreateInstance(type)));

    [Fact]
    public void No_place_is_assumed()
    {
        Assert.Equal("", new IndependentAuditorReport().PlaceOfSignature);
        Assert.Equal("", new CirpCase().NcltBench);
        Assert.Equal("", new CompanyMaster().RocJurisdiction);
        Assert.Equal("Pending", new DirectorDinRecord().Dir3KycStatus);
    }

    [Fact]
    public void The_audit_trail_finding_starts_empty()
    {
        Assert.Equal("NotReviewed", new IndependentAuditorReport().Rule11_g_AuditTrailStatus);
        Assert.Equal("", new IndependentAuditorReport().Rule11_g_AuditTrailRemarks);
    }

    [Fact]
    public void Template_controls_are_not_tested_and_give_no_health_score()
    {
        var controls = InternalAuditEngine.GenerateStandardRcmTemplate(Guid.NewGuid(), Guid.NewGuid());
        Assert.All(controls, c =>
        {
            Assert.False(c.WalkthroughPerformed);
            Assert.Null(c.WalkthroughDate);
            Assert.Equal("NotTested", c.DesignEffectiveness);
            Assert.Equal("NotTested", c.OperatingEffectiveness);
            Assert.Equal(0, c.SampleSize);
            Assert.Equal(c.InherentRiskRating, c.ResidualRiskRating);
        });
        Assert.Equal(0m, InternalAuditEngine.CalculateHealthScore(controls));
        var report = InternalAuditEngine.GenerateExecutiveReport(new InternalAuditEngagement { Controls = controls, FinancialYear = "2025-26" }, "Malabar Spices Pvt Ltd");
        Assert.Contains("Not tested yet", report);
        Assert.DoesNotContain("We have completed", report);
        Assert.DoesNotContain("No significant internal control deficiencies", report);
    }

    [Fact]
    public void A_new_branch_has_no_audit_report_yet() => Assert.Equal("Pending", new BranchAuditOffice().BranchReportType);

    [Fact]
    public void The_sa600_paragraph_has_no_made_up_registration_numbers()
    {
        var text = Sa600Engine.GenerateSa600OtherMatterParagraph(new BranchAuditEngagement(), []);
        Assert.DoesNotContain("000000", text);
        Assert.DoesNotContain("were unmodified (Clean)", text);
    }
}
