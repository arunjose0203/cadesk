using CaDesk.Application.Billing;
using CaDesk.Application.Notifications;
using CaDesk.Domain.Audit;
using CaDesk.Domain.Billing;
using CaDesk.Domain.Clients;
using CaDesk.Domain.Common;
using CaDesk.Domain.EsgCsr;
using CaDesk.Domain.Firms;
using CaDesk.Domain.ForeignRemittance;
using CaDesk.Domain.Ibc;
using CaDesk.Domain.TaxLitigation;
using Xunit;

namespace CaDesk.UnitTests;

/// <summary>
/// Sprint 73.2 (Close B2 server side): proves user/domain strings interpolated into server-generated
/// HTML builders are HTML-encoded so payloads like &lt;img src=x onerror=alert(1)&gt; cannot execute scripts.
/// </summary>
public class HtmlEncodingXssUnitTests
{
    private const string Payload = "<img src=x onerror=alert(1)>";

    private static T FillAllWritableStrings<T>(T target, string value)
    {
        foreach (var prop in typeof(T).GetProperties())
        {
            if (prop.CanWrite && prop.PropertyType == typeof(string) && prop.GetIndexParameters().Length == 0)
            {
                prop.SetValue(target, value);
            }
        }
        return target;
    }

    private static void AssertEscapedHtml(string html, string builderName)
    {
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;img", html, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(html), $"{builderName} produced empty HTML.");
    }

    [Fact]
    public void HtmlHelper_EscapesDangerousMarkupAndHandlesNull()
    {
        Assert.Equal(string.Empty, Html.E(null));
        Assert.Equal("&lt;img src=x onerror=alert(1)&gt;", Html.E(Payload));
        Assert.Equal("A &amp; B&#39;s &quot;Co&quot;", Html.E("A & B's \"Co\""));
    }

    [Fact]
    public void AuditorReportAndNotesHtmlBuilders_EscapeAllStringFields()
    {
        var report = FillAllWritableStrings(new IndependentAuditorReport
        {
            ReportDate = new DateOnly(2025, 9, 30),
            HasCaro2020Annexure = true,
            IncludeKeyAuditMatters = true,
            KeyAuditMatters =
            [
                FillAllWritableStrings(new KeyAuditMatterItem(), Payload)
            ]
        }, Payload);

        var reportHtml = AuditorReportEngine.GenerateFullAuditorReportHtml(report, Payload, Payload, "2024-25");
        AssertEscapedHtml(reportHtml, nameof(AuditorReportEngine.GenerateFullAuditorReportHtml));

        var notes = FillAllWritableStrings(new NotesToAccountsMaster(), Payload);
        var notesHtml = AuditorReportEngine.GenerateNotesToAccountsHtml(notes, Payload, "2024-25");
        AssertEscapedHtml(notesHtml, nameof(AuditorReportEngine.GenerateNotesToAccountsHtml));
    }

    [Fact]
    public void ConfirmationDeskHtmlBuilders_EscapeAllStringFields()
    {
        var req = FillAllWritableStrings(new ExternalConfirmationRequest
        {
            AsOfDate = new DateOnly(2025, 3, 31),
            TokenExpiresAt = new DateTime(2025, 4, 30, 0, 0, 0, DateTimeKind.Utc),
            BookBalanceAmount = 100_000m,
            ConfirmedBalanceAmount = 90_000m,
            VarianceAmount = 10_000m,
        }, Payload);
        req.ConfirmationType = ConfirmationType.PositiveStatedBalance;

        var letterHtml = ConfirmationDeskEngine.GenerateConfirmationLetterHtml(req, Payload, Payload);
        AssertEscapedHtml(letterHtml, nameof(ConfirmationDeskEngine.GenerateConfirmationLetterHtml));

        var campaign = FillAllWritableStrings(new ConfirmationCampaign { AsOfDate = new DateOnly(2025, 3, 31) }, Payload);
        var summaryHtml = ConfirmationDeskEngine.GenerateSa505SummaryHtml(campaign, [req], Payload, Payload);
        AssertEscapedHtml(summaryHtml, nameof(ConfirmationDeskEngine.GenerateSa505SummaryHtml));
    }

    [Fact]
    public void GstAndGatewayTaxInvoiceHtmlBuilders_EscapeAllStringFields()
    {
        var firm = FillAllWritableStrings(new Firm(), Payload);
        var client = FillAllWritableStrings(new Client(), Payload);
        var item = FillAllWritableStrings(new InvoiceItem { Quantity = 1, UnitPrice = 1000m, Amount = 1000m, TotalAmount = 1180m }, Payload);
        var invoice = FillAllWritableStrings(new Invoice
        {
            IssueDate = new DateOnly(2025, 4, 1),
            DueDate = new DateOnly(2025, 4, 15),
            Subtotal = 1000m,
            TotalAmount = 1180m,
            Items = [item],
        }, Payload);

        var rule46Html = GstInvoiceEngine.GenerateRule46TaxInvoiceHtml(invoice, firm, client);
        AssertEscapedHtml(rule46Html, nameof(GstInvoiceEngine.GenerateRule46TaxInvoiceHtml));

        var gatewayHtml = CommunicationGatewayService.GenerateTaxInvoiceHtml(Payload, Payload, invoice);
        AssertEscapedHtml(gatewayHtml, nameof(CommunicationGatewayService.GenerateTaxInvoiceHtml));
    }

    [Fact]
    public void EsgCsrHtmlBuilder_EscapesAllStringFields()
    {
        var client = new Client { Name = Payload, Code = Payload };
        var csr = FillAllWritableStrings(new CsrAssessment { Client = client, IsCsrApplicable = true }, Payload);
        csr.FinancialYear = "2024-25";
        var brsr = FillAllWritableStrings(new BrsrCoreReport(), Payload);
        brsr.FinancialYear = "2024-25";
        var projects = new List<CsrProjectItem> { FillAllWritableStrings(new CsrProjectItem { IsAspirationalDistrict = true }, Payload) };

        var html = BrsrCoreCalculationEngine.GenerateAssuranceDossierHtml(csr, brsr, projects);
        AssertEscapedHtml(html, nameof(BrsrCoreCalculationEngine.GenerateAssuranceDossierHtml));
    }

    [Fact]
    public void FemaAndFlaHtmlBuilders_EscapeAllStringFields()
    {
        var filing = FillAllWritableStrings(new FemaFirmsFiling
        {
            DateOfAllotmentOrTransfer = new DateTime(2025, 1, 10, 0, 0, 0, DateTimeKind.Utc),
            StatutoryFilingDeadline = new DateTime(2025, 2, 9, 0, 0, 0, DateTimeKind.Utc),
            PricingGuidelinesMet = true,
            IsLateSubmission = true,
        }, Payload);

        var certHtml = FemaFirmsEngine.GenerateComplianceCertificateHtml(filing);
        AssertEscapedHtml(certHtml, nameof(FemaFirmsEngine.GenerateComplianceCertificateHtml));

        var fla = FillAllWritableStrings(new RbiAnnualFlaReturn
        {
            AccountClosingDate = new DateTime(2025, 3, 31, 0, 0, 0, DateTimeKind.Utc),
            StatutoryFilingDeadline = new DateTime(2025, 7, 15, 0, 0, 0, DateTimeKind.Utc),
            HasOdi = true,
            IsMandatoryFiling = true,
        }, Payload);

        var flaHtml = RbiFlaEngine.GenerateFlaReturnHtml(fla);
        AssertEscapedHtml(flaHtml, nameof(RbiFlaEngine.GenerateFlaReturnHtml));
    }

    [Fact]
    public void IbcCirpHtmlBuilder_EscapesAllStringFields()
    {
        var cirp = FillAllWritableStrings(new CirpCase { AdmissionDate = new DateOnly(2025, 1, 1) }, Payload);
        var coc = new List<CocMember> { FillAllWritableStrings(new CocMember { IsRelatedParty = true }, Payload) };
        var vals = new List<AssetValuationItem> { FillAllWritableStrings(new AssetValuationItem(), Payload) };
        var pufe = new List<PufeTransactionItem> { FillAllWritableStrings(new PufeTransactionItem { TransactionDate = new DateOnly(2024, 12, 1), IsRelatedParty = true }, Payload) };

        var html = IbcCirpEngine.GenerateInformationMemorandumHtml(cirp, coc, vals, pufe);
        AssertEscapedHtml(html, nameof(IbcCirpEngine.GenerateInformationMemorandumHtml));
    }

    [Fact]
    public void TaxLitigationHtmlBuilder_EscapesAllStringFields()
    {
        var appeal = FillAllWritableStrings(new TaxAppeal
        {
            Forum = AppealForum.Itat,
            Client = new Client { Name = Payload, TaxIds = new Dictionary<string, string> { ["PAN"] = Payload } },
            ImpugnedOrderDate = new DateOnly(2025, 1, 5),
            DateOfServiceOfOrder = new DateOnly(2025, 1, 10),
            StatutoryFilingDeadline = new DateOnly(2025, 3, 11),
            DelayCondonationRequired = true,
            DaysOfDelay = 5,
        }, Payload);

        var grounds = new List<AppealGroundItem> { FillAllWritableStrings(new AppealGroundItem { DisputedAdditionAmount = 1000m }, Payload) };
        var docs = new List<PaperBookDocument> { FillAllWritableStrings(new PaperBookDocument { DocumentDate = new DateOnly(2025, 1, 5) }, Payload) };
        var cites = new List<AppealJudicialCitation> { FillAllWritableStrings(new AppealJudicialCitation(), Payload) };

        var html = ItatRule18PaperBookEngine.CompileAppealDossierHtml(appeal, grounds, docs, cites);
        AssertEscapedHtml(html, nameof(ItatRule18PaperBookEngine.CompileAppealDossierHtml));
    }
}
