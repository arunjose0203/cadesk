using System.Text.Json.Nodes;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Tax;
using CaDesk.Application.Tds;
using CaDesk.Domain.Clients;
using CaDesk.Domain.Tax;
using Xunit;

namespace CaDesk.UnitTests;

/// <summary>
/// An imported file that does not say which year it is for must be refused or use the year the user chose, never a
/// year built into the program. An employer's missing address must never be filled with the taxpayer's own.
/// </summary>
public class ImportYearAndEmployerUnitTests
{
    private static string Ais(string years, string payment = "") =>
        $$"""{ "pan": "ABCPV2222K", {{years}} "taxPayments": [{{payment}}] }""";

    [Fact]
    public void Ais_without_a_year_is_refused()
    {
        var ex = Assert.Throws<RequestValidationException>(() => AnnualInformationStatementParser.Parse(Ais("")));
        Assert.Contains("financialYear", ex.Errors.Keys);
    }

    [Fact]
    public void Ais_without_a_year_uses_the_year_the_user_chose()
    {
        var r = AnnualInformationStatementParser.Parse(Ais(""), "2026-27");
        Assert.Equal(("2026-27", "2027-28"), (r.FinancialYear, r.AssessmentYear));
    }

    [Theory]
    [InlineData("\"financialYear\": \"2025-26\",")]
    [InlineData("\"assessmentYear\": \"2026-27\",")]
    [InlineData("\"financialYear\": \"2025-26\", \"assessmentYear\": \"2026-27\",")]
    public void Ais_year_in_the_file_wins_and_gives_the_other_year(string years)
    {
        var r = AnnualInformationStatementParser.Parse(Ais(years), "2023-24");
        Assert.Equal(("2025-26", "2026-27"), (r.FinancialYear, r.AssessmentYear));
    }

    [Theory]
    [InlineData("\"tenderDate\": \"14/06/2025\",", "2025-06-14")]
    [InlineData("\"tenderDate\": \"05-09-2025\",", "2025-09-05")]
    [InlineData("\"tenderDate\": \"2025-12-10\",", "2025-12-10")]
    [InlineData("", null)]
    public void Ais_challan_dates_are_read_day_first_and_never_made_up(string date, string? expected)
    {
        var r = AnnualInformationStatementParser.Parse(Ais("\"financialYear\": \"2025-26\",", $$"""{ {{date}} "amount": 50000 }"""));
        Assert.Equal(expected, r.TaxPayments[0].TenderDate?.ToString("yyyy-MM-dd"));
    }

    private const string CsvWithoutYear = "Quarter,Deductee PAN,Deductee Name,Section,Payment Date,Amount Paid,TDS Amount\nQ1,AAACP1234D,Kochi Contractors,194C_company,2026-05-15,250000,5000";
    private const string TextWithoutYear = "FORM NO. 16A\nTAN of Deductor: MUMN77777A\nPAN of the Deductee: ABCDE1234F\nSection 194J\nAmount paid/credited: 150,000.00\nTotal Tax Deposited: 15,000.00";

    [Theory]
    [InlineData(CsvWithoutYear)]
    [InlineData(TextWithoutYear)]
    public void Form16_without_a_year_asks_for_one(string content)
    {
        var r = Form16Importer.Parse(content);
        Assert.Contains(r.Errors, e => e.Contains("choose the year", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(r.Deductions, d => d.FinancialYear == "2026-27");

        var chosen = Form16Importer.Parse(content, defaultFinancialYear: "2025-26");
        Assert.Empty(chosen.Errors);
        Assert.Equal("2025-26", Assert.Single(chosen.Deductions).FinancialYear);
    }

    [Theory]
    [InlineData("Tax Year: 2026-27")]
    [InlineData("Financial Year 2026-27")]
    [InlineData("Assessment Year: 2027-28")]
    public void Form16_text_reads_the_year_however_it_is_named(string line) =>
        Assert.Equal("2026-27", Assert.Single(Form16Importer.Parse(TextWithoutYear + "\n" + line).Deductions).FinancialYear);

    [Fact]
    public void Form16_rpu_text_without_a_year_asks_for_one()
    {
        var f = new string[48];
        Array.Fill(f, "");
        f[1] = "DD"; f[3] = "1"; f[9] = "AAACP1234D"; f[12] = "Kochi Contractors"; f[16] = "5000"; f[21] = "250000"; f[22] = "15052026";
        var line = string.Join('^', f);
        Assert.Contains(Form16Importer.Parse(line).Errors, e => e.Contains("choose the year", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("2025-26", Assert.Single(Form16Importer.Parse(line, defaultFinancialYear: "2025-26").Deductions).FinancialYear);
    }

    private static IncomeTaxJsonExportResult ExportItr2(params SalaryEmployerInput[] employers)
    {
        var client = new Client { Id = Guid.NewGuid(), Name = "Vikram Menon", EntityType = "Individual", TaxIds = new() { ["PAN"] = "ABCPV2222K" } };
        var ext = PersonalTaxExtendedEngine.Compute(new CalculatePersonalExtendedTaxRequest(
            ClientId: client.Id, AssessmentYear: "2026-27", FinancialYear: "2025-26", ReturnFormType: "ITR-2",
            TaxpayerCategory: TaxpayerCategory.Individual, OptedRegime: "new", Employers: [.. employers]));
        var comp = new TaxComputation
        {
            ClientId = client.Id, AssessmentYear = "2026-27", FinancialYear = "2025-26",
            TaxpayerCategory = TaxpayerCategory.Individual, OptedRegime = "new",
        };
        return Itr2JsonBuilder.Build(comp, client, ext, new ExportItrJsonRequest(
            City: "Thrissur", PinCode: "680001", StateCode: "16", LocalityOrArea: "Taxpayer's Own Street"));
    }

    private static JsonNode EmployerAddress(IncomeTaxJsonExportResult r) =>
        JsonNode.Parse(r.JsonContent)!["ITR"]!["ITR2"]!["ScheduleS"]!["Salaries"]![0]!["AddressDetail"]!;

    [Fact]
    public void Itr2_uses_the_employers_own_address()
    {
        var r = ExportItr2(new SalaryEmployerInput("Infosys Ltd", "BLRI01234A", "OTH", 2_800_000m, 420_000m, "Electronic City", "Bengaluru", "15", "560100"));
        var a = EmployerAddress(r);
        Assert.Equal("Electronic City", a["AddrDetail"]!.GetValue<string>());
        Assert.Equal("Bengaluru", a["CityOrTownOrDistrict"]!.GetValue<string>());
        Assert.Equal("15", a["StateCode"]!.GetValue<string>());
        Assert.Equal(560100L, a["PinCode"]!.GetValue<long>());
        Assert.DoesNotContain(r.Issues, i => i.Message.Contains("Infosys"));
    }

    [Fact]
    public void Itr2_never_gives_the_employer_the_taxpayers_address_and_says_what_is_missing()
    {
        var r = ExportItr2(new SalaryEmployerInput("Infosys Ltd", "BLRI01234A", "OTH", 2_800_000m, 420_000m));
        var a = EmployerAddress(r).ToJsonString();
        Assert.DoesNotContain("Thrissur", a);
        Assert.DoesNotContain("680001", a);
        Assert.DoesNotContain("Own Street", a);
        foreach (var what in new[] { "address", "city", "state", "PIN" })
            Assert.Contains(r.Issues, i => i.Message.Contains("Infosys Ltd") && i.Message.Contains(what));
        Assert.Equal(0, r.SchemaErrorCount);
    }
}
