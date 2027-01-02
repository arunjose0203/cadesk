using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace CaDesk.Application.Tax;

public record AisTdsEntry(
    string Section,
    string InfoCode,
    string DeductorName,
    string DeductorTan,
    decimal AmountCredited,
    decimal TaxDeducted
);

public record AisSftEntry(
    string InfoCode, // Form 61A code, such as SFT-015 (dividend) or SFT-017 (sale of securities)
    string Description,
    string ReportingEntity,
    decimal Amount,
    decimal? CostOfAcquisition
);

public record AisTaxPaymentEntry(
    string ChallanType, // "AdvanceTax" (100), "SelfAssessmentTax" (300)
    string BsrCode,
    string ChallanNumber,
    DateOnly? TenderDate, // null when the file gives no readable date
    decimal Amount
);

public record ParsedAisResult(
    string Pan,
    string? TaxpayerName,
    string FinancialYear,
    string AssessmentYear,
    decimal GrossSalary,
    decimal SavingsInterest,
    decimal FixedDepositInterest,
    decimal DividendIncome,
    decimal CapitalGainsStcg,
    decimal CapitalGainsLtcg,
    decimal TotalTds,
    decimal TotalTcs,
    decimal TotalAdvanceTaxPaid,
    decimal TotalSelfAssessmentTaxPaid,
    List<AisTdsEntry> TdsEntries,
    List<AisSftEntry> SftEntries,
    List<AisTaxPaymentEntry> TaxPayments,
    IReadOnlyList<string> Warnings // what the file does not say, for a person to complete
);

public static class AnnualInformationStatementParser
{
    /// <summary>
    /// Refuses an AIS that belongs to someone else or to another year: an AIS is the taxpayer's own statement, and
    /// importing the wrong one would put another person's income and tax credits into this client's figures.
    /// </summary>
    public static void EnsureBelongsTo(ParsedAisResult ais, IReadOnlyDictionary<string, string> clientTaxIds, string? expectedFinancialYear)
    {
        if (string.IsNullOrWhiteSpace(ais.Pan))
            throw new CaDesk.Application.Abstractions.BusinessRuleException("This AIS file has no PAN, so it can't be matched to the client.", 400);
        if (!clientTaxIds.TryGetValue("PAN", out var clientPan) || string.IsNullOrWhiteSpace(clientPan))
            throw new CaDesk.Application.Abstractions.BusinessRuleException("Add the client's PAN before importing an AIS, so the file can be checked against it.", 400);
        if (!string.Equals(ais.Pan.Trim(), clientPan.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new CaDesk.Application.Abstractions.BusinessRuleException(
                $"This AIS is for PAN {ais.Pan}, but the client's PAN is {clientPan}. Import the client's own AIS.", 400);
        if (!string.IsNullOrWhiteSpace(expectedFinancialYear) && !string.IsNullOrWhiteSpace(ais.FinancialYear)
            && !string.Equals(ais.FinancialYear.Trim(), expectedFinancialYear.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new CaDesk.Application.Abstractions.BusinessRuleException(
                $"This AIS is for FY {ais.FinancialYear}, but this plan is for FY {expectedFinancialYear}.", 400);
    }

    /// <param name="financialYear">The year the user chose. Used only when the file does not name one.</param>
    public static ParsedAisResult Parse(string jsonContent, string? financialYear = null)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
            throw new ArgumentException("AIS JSON content cannot be empty.");

        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            var root = doc.RootElement;

            var warnings = new List<string>();
            string pan = GetStringProp(root, "pan", "PAN", "panNumber") ?? "";
            string? name = GetStringProp(root, "taxpayerName", "name", "assesseeName");
            string? fileFy = NullIfBlank(GetStringProp(root, "financialYear", "fy", "financial_year"));
            string? fileAy = NullIfBlank(GetStringProp(root, "assessmentYear", "ay", "assessment_year"));
            string fy = fileFy ?? ShiftYear(fileAy, -1) ?? (fileAy is null ? NullIfBlank(financialYear) : null)
                ?? throw new CaDesk.Application.Abstractions.RequestValidationException("financialYear",
                    "This AIS file does not say which year it is for. Choose the financial year and import it again.");
            string ay = fileAy ?? ShiftYear(fy, 1)
                ?? throw new CaDesk.Application.Abstractions.RequestValidationException("financialYear",
                    $"'{fy}' is not a financial year. Write it like 2026-27.");
            if (fy != ShiftYear(fy, 0))
                throw new CaDesk.Application.Abstractions.RequestValidationException("financialYear", $"'{fy}' is not a financial year. Write it like 2026-27.");
            if (ay != ShiftYear(fy, 1))
                throw new CaDesk.Application.Abstractions.RequestValidationException("financialYear",
                    $"This file gives financial year {fy} but assessment year {ay}, which don't belong together. Check the file.");

            var tdsList = new List<AisTdsEntry>();
            var sftList = new List<AisSftEntry>();
            var paymentsList = new List<AisTaxPaymentEntry>();

            decimal grossSalary = 0m;
            decimal savingsInterest = 0m;
            decimal fdInterest = 0m;
            decimal dividendIncome = 0m;
            decimal stcg = 0m;
            decimal ltcg = 0m;
            decimal totalTds = 0m;
            decimal totalTcs = 0m;
            decimal advanceTaxPaid = 0m;
            decimal satPaid = 0m;

            decimal salaryFromTds = 0m;

            // 1. Parse TDS/TCS (Part B1 / "tdsTcsDetails" / "tdsDetails" / "taxCreditStatements")
            if (TryGetArray(root, out var tdsArray, "tdsTcsDetails", "tdsDetails", "tds_details", "taxCreditStatements"))
            {
                foreach (var el in tdsArray.EnumerateArray())
                {
                    var sec = GetStringProp(el, "section", "sec", "secCode") ?? "194C";
                    var code = GetStringProp(el, "infoCode", "informationCode", "code") ?? $"TDS-{sec}";
                    var deductor = GetStringProp(el, "deductorName", "tanName", "employerName") ?? "Deductor";
                    var tan = GetStringProp(el, "deductorTan", "tan", "deductorTAN") ?? "";
                    var credited = GetDecimalProp(el, "amountCredited", "grossAmount", "totalAmountPaidOrCredited", "amountPaid");
                    var deducted = GetDecimalProp(el, "taxDeducted", "totalTaxDeducted", "tdsAmount", "tdsClaimed", "tdsDeducted");

                    if (sec.Equals("192", StringComparison.OrdinalIgnoreCase) || code.Contains("192"))
                    {
                        salaryFromTds += credited;
                    }

                    if (sec.StartsWith("206C", StringComparison.OrdinalIgnoreCase))
                    {
                        totalTcs += deducted;
                    }
                    else
                    {
                        totalTds += deducted;
                    }

                    tdsList.Add(new AisTdsEntry(sec, code, deductor, tan, credited, deducted));
                }
            }

            // Direct salary array
            if (TryGetArray(root, out var salArray, "salary", "salaries"))
            {
                foreach (var el in salArray.EnumerateArray())
                {
                    var sal = GetDecimalProp(el, "grossSalary", "salary", "amount");
                    grossSalary += sal;
                    var employer = GetStringProp(el, "employerName", "name") ?? "Employer";
                    var tan = GetStringProp(el, "tan") ?? "";
                    var tds = GetDecimalProp(el, "tdsDeducted", "tds", "taxDeducted");
                    if (tds > 0 && !tdsList.Any(t => t.TaxDeducted == tds && (t.DeductorTan == tan || t.DeductorName.Equals(employer, StringComparison.OrdinalIgnoreCase) || t.Section == "192")))
                    {
                        totalTds += tds;
                        tdsList.Add(new AisTdsEntry("192", "TDS-192", employer, tan, sal, tds));
                    }
                }
            }

            if (grossSalary == 0m && salaryFromTds > 0m)
            {
                grossSalary = salaryFromTds;
            }

            // Direct savings interest array
            if (TryGetArray(root, out var savArray, "savingsInterest", "savings"))
            {
                foreach (var el in savArray.EnumerateArray())
                {
                    savingsInterest += GetDecimalProp(el, "amount", "interestAmount");
                }
            }

            // Direct fixed deposit interest array
            if (TryGetArray(root, out var fdArray, "fixedDepositInterest", "timeDeposits"))
            {
                foreach (var el in fdArray.EnumerateArray())
                {
                    fdInterest += GetDecimalProp(el, "amount", "interestAmount");
                }
            }

            // Direct dividend array
            if (TryGetArray(root, out var divArray, "dividend", "dividends"))
            {
                foreach (var el in divArray.EnumerateArray())
                {
                    dividendIncome += GetDecimalProp(el, "amount", "dividendAmount");
                }
            }

            // Direct securities array
            if (TryGetArray(root, out var secArray, "securities", "shares"))
            {
                foreach (var el in secArray.EnumerateArray())
                {
                    var sale = GetDecimalProp(el, "saleValue", "amount", "consideration");
                    if (GetOptionalDecimalProp(el, "purchaseValue", "cost", "costOfAcquisition") is not { } buy)
                    {
                        warnings.Add(NoCost(sale));
                        continue;
                    }
                    var isLt = GetStringProp(el, "isLongTerm", "type")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true
                               || (el.TryGetProperty("isLongTerm", out var ltProp) && ltProp.ValueKind == JsonValueKind.True);
                    decimal gain = sale - buy;
                    if (gain > 0)
                    {
                        if (isLt) ltcg += gain;
                        else stcg += gain;
                    }
                    else if (gain < 0) warnings.Add(Loss(-gain));
                }
            }

            // 2. Parse SFT (Part B2 / "sftDetails" / "sft_details" / "specifiedFinancialTransactions")
            if (TryGetArray(root, out var sftArray, "sftDetails", "sft_details", "sftTransactions"))
            {
                foreach (var el in sftArray.EnumerateArray())
                {
                    var code = GetStringProp(el, "infoCode", "sftCode", "code") ?? "";
                    var desc = GetStringProp(el, "description", "narrative", "sftDescription") ?? "";
                    var entity = GetStringProp(el, "reportingEntity", "reportingParty", "bankName") ?? "";
                    var amt = GetDecimalProp(el, "amount", "transactionValue", "aggregateAmount");
                    var cost = GetOptionalDecimalProp(el, "costOfAcquisition", "cost");

                    switch (KindOf(code, desc))
                    {
                        case SftKind.SavingsInterest: savingsInterest += amt; break;
                        case SftKind.DepositInterest: fdInterest += amt; break;
                        case SftKind.Dividend: dividendIncome += amt; break;
                        case SftKind.Sale when cost is null: warnings.Add(NoCost(amt)); break;
                        case SftKind.Sale when amt < cost: warnings.Add(Loss(cost.Value - amt)); break;
                        case SftKind.Sale:
                            stcg += amt - cost!.Value;
                            warnings.Add($"A sale of Rs {amt:N0} is taken as short-term, because the AIS does not say how long it was held. Correct it if it was long-term.");
                            break;
                    }

                    sftList.Add(new AisSftEntry(code, desc, entity, amt, cost));
                }
            }

            // 3. Parse Tax Payments (Part B3 / "taxPayments" / "challanDetails" / "advanceTaxChallans")
            if (TryGetArray(root, out var payArray, "taxPayments", "challanDetails", "advanceTaxChallans", "challans"))
            {
                foreach (var el in payArray.EnumerateArray())
                {
                    var typ = GetStringProp(el, "challanType", "minorHead", "type") ?? "AdvanceTax";
                    var bsr = GetStringProp(el, "bsrCode", "bsr", "bankBSRCode") ?? "";
                    var challanNo = GetStringProp(el, "challanNumber", "challanNo", "serialNo") ?? "";
                    var dateStr = GetStringProp(el, "tenderDate", "challanDate", "date") ?? "";
                    var amt = GetDecimalProp(el, "amount", "taxPaid", "totalAmount");

                    var tenderDate = ParseIndianDate(dateStr);

                    if (!IsAdvanceTax(typ))
                    {
                        satPaid += amt;
                    }
                    else
                    {
                        advanceTaxPaid += amt;
                    }

                    paymentsList.Add(new AisTaxPaymentEntry(typ, bsr, challanNo, tenderDate, amt));
                }
            }

            return new ParsedAisResult(
                pan,
                name,
                fy,
                ay,
                grossSalary,
                savingsInterest,
                fdInterest,
                dividendIncome,
                stcg,
                ltcg,
                totalTds,
                totalTcs,
                advanceTaxPaid,
                satPaid,
                tdsList,
                sftList,
                paymentsList,
                warnings
            );
        }
        catch (Exception ex) when (ex is not CaDesk.Application.Abstractions.RequestValidationException)
        {
            throw new ArgumentException($"Failed to parse AIS JSON: {ex.Message}", ex);
        }
    }

    /// <summary>Only minor head 100 is advance tax; self-assessment (300) and regular assessment tax (400) are not.</summary>
    public static bool IsAdvanceTax(string challanType) =>
        !(challanType.Contains("Self", StringComparison.OrdinalIgnoreCase) || challanType.Contains("Regular", StringComparison.OrdinalIgnoreCase)
          || challanType.Contains("300") || challanType.Contains("400"));

    private static string NoCost(decimal sale) =>
        $"The AIS gives no cost for a sale of Rs {sale.ToString("N0", CultureInfo.InvariantCulture)}, so no capital gain is included for it. Enter the cost by hand.";

    private static string Loss(decimal loss) =>
        $"A loss of Rs {loss.ToString("N0", CultureInfo.InvariantCulture)} on a sale is not set off. Enter it by hand if it can be claimed.";

    private enum SftKind { NotIncome, SavingsInterest, DepositInterest, Dividend, Sale }

    /// <summary>
    /// Form 61A codes. Only 015 (dividend), 016 (interest), 017 (securities) and 018 (fund units) report income or a sale.
    /// The others report money moved, such as 005 (deposit made) and 006 (card bill paid), and are never income.
    /// The description decides only when there is no code.
    /// </summary>
    private static SftKind KindOf(string code, string description)
    {
        bool Says(string word) => description.Contains(word, StringComparison.OrdinalIgnoreCase);
        var number = System.Text.RegularExpressions.Regex.Match(code, @"SFT\s*-?\s*0*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m
            ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        var interest = code.Contains("SB", StringComparison.OrdinalIgnoreCase) || Says("saving") ? SftKind.SavingsInterest : SftKind.DepositInterest;
        var purchase = code.Contains("Pur", StringComparison.OrdinalIgnoreCase) || Says("purchase");
        return number switch
        {
            15 => SftKind.Dividend,
            16 => interest,
            17 or 18 => purchase ? SftKind.NotIncome : SftKind.Sale,
            > 0 => SftKind.NotIncome,
            _ when Says("dividend") => SftKind.Dividend,
            _ when Says("interest") => interest,
            _ when Says("sale") && (Says("share") || Says("securities") || Says("mutual fund")) => SftKind.Sale,
            _ => SftKind.NotIncome,
        };
    }

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>"2025-26" moved by one year → "2026-27"; null when it is not a year.</summary>
    private static string? ShiftYear(string? year, int by) =>
        year is { Length: >= 4 } && int.TryParse(year[..4], out var start)
            ? $"{start + by:D4}-{(start + by + 1) % 100:D2}"
            : null;

    private static readonly string[] DateFormats =
        ["yyyy-MM-dd", "dd/MM/yyyy", "dd-MM-yyyy", "d/M/yyyy", "d-M-yyyy", "dd-MMM-yyyy", "dd MMM yyyy", "dd.MM.yyyy"];

    /// <summary>Indian statements write the day first, so "05/09/2025" is 5 September.</summary>
    private static DateOnly? ParseIndianDate(string raw)
    {
        var s = raw.Trim();
        if (s.Length > 10 && s[10] == 'T') s = s[..10];
        return DateOnly.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static string? GetStringProp(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var val))
            {
                if (val.ValueKind == JsonValueKind.String) return val.GetString();
                if (val.ValueKind == JsonValueKind.True) return "true";
                if (val.ValueKind == JsonValueKind.False) return "false";
                return val.ToString();
            }
        }
        return null;
    }

    private static decimal GetDecimalProp(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var val))
            {
                if (val.ValueKind == JsonValueKind.Number) return val.GetDecimal();
                if (val.ValueKind == JsonValueKind.String && decimal.TryParse(val.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var d))
                    return d;
            }
        }
        return 0m;
    }

    private static decimal? GetOptionalDecimalProp(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var val))
            {
                if (val.ValueKind == JsonValueKind.Number) return val.GetDecimal();
                if (val.ValueKind == JsonValueKind.String && decimal.TryParse(val.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var d))
                    return d;
            }
        }
        return null;
    }

    private static bool TryGetArray(JsonElement el, out JsonElement arrayEl, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out arrayEl) && arrayEl.ValueKind == JsonValueKind.Array)
            {
                return true;
            }
        }
        arrayEl = default;
        return false;
    }
}
