using System.Text;
using System.Text.Json;
using CaDesk.Application.Clients;
using CaDesk.Application.ConnectedBanking;
using CaDesk.Application.EInvoicing;
using CaDesk.Domain.EInvoicing;

namespace CaDesk.UnitTests;

/// <summary>The files given to the e-invoice and e-way bill portals, and what is read back from them.</summary>
public class PortalFilesTests
{
    private static readonly DateOnly Today = new(2026, 12, 31);

    private static string Gstin(string body)
    {
        foreach (var c in "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ")
            if (TaxIdRules.GstinCheckDigitOk(body + c)) return body + c;
        throw new InvalidOperationException();
    }

    private static readonly string Kerala = Gstin("32AABCK1234M1Z");
    private static readonly string Karnataka = Gstin("29AAFCB5678N1Z");

    private static PartyDetails Party(string gstin, string state, int pin) =>
        new(gstin, "Sample Traders Private Limited", null, "12 MG Road", null, "Kochi", pin, state);

    private static readonly DocumentItem Goods = new("Black pepper", false, "090411", 2m, "KGS", 500.25m, 0.5m, 5m);

    private static PrepareEInvoiceRequest Invoice(params DocumentItem[] items) => new(
        Guid.NewGuid(), null, EInvoiceDocType.INV, "KS/26-27/0412", new DateOnly(2026, 12, 30), EInvoiceSupplyType.B2B, false,
        Party(Kerala, "32", 682001), Party(Karnataka, "29", 560001), "29", items.Length == 0 ? [Goods] : [.. items]);

    private static PrepareEWayBillRequest Bill() => new(
        Guid.NewGuid(), null, EwbSupplyType.Outward, EwbSubSupplyType.Supply, null, "INV", "KS/26-27/0412", new DateOnly(2026, 12, 30),
        Party(Kerala, "32", 682001), Party(Karnataka, "29", 560001), null, null, null, [Goods], 0m, 550,
        EwbTransportMode.Road, EwbVehicleType.Regular, "KL 07 AB 1234", null, null, null, null);

    [Fact]
    public void EInvoice_FollowsSchema11()
    {
        var r = Invoice();
        Assert.Empty(PortalFiles.Check(r, Today));
        using var doc = JsonDocument.Parse(PortalFiles.EInvoiceFile([r]));
        var e = doc.RootElement[0];
        Assert.Equal("1.1", e.GetProperty("Version").GetString());
        Assert.Equal("30/12/2026", e.GetProperty("DocDtls").GetProperty("Dt").GetString());
        Assert.Equal("29", e.GetProperty("BuyerDtls").GetProperty("Pos").GetString());
        Assert.False(e.GetProperty("SellerDtls").TryGetProperty("Pos", out _));
        Assert.False(e.GetProperty("SellerDtls").TryGetProperty("Addr2", out _)); // blanks are left out, not sent as ""
        Assert.False(e.TryGetProperty("RefDtls", out _));
        var item = e.GetProperty("ItemList")[0];
        Assert.Equal("1", item.GetProperty("SlNo").GetString());
        Assert.Equal(1000.50m, item.GetProperty("TotAmt").GetDecimal());
        Assert.Equal(1000.00m, item.GetProperty("AssAmt").GetDecimal());
        Assert.Equal(50.00m, item.GetProperty("IgstAmt").GetDecimal());
        Assert.Equal(1050.00m, e.GetProperty("ValDtls").GetProperty("TotInvVal").GetDecimal());
        Assert.False(e.TryGetProperty("Irn", out _)); // the portal issues it
    }

    [Fact]
    public void EInvoice_TaxFollowsPlaceOfSupplyAndSupplyType()
    {
        var intra = PortalFiles.Amounts(Invoice() with { PlaceOfSupply = "32" });
        Assert.Equal((0m, 25m, 25m), (intra.Igst, intra.Cgst, intra.Sgst));
        var sez = PortalFiles.Amounts(Invoice() with { PlaceOfSupply = "32", SupplyType = EInvoiceSupplyType.SEZWP });
        Assert.Equal((50m, 0m), (sez.Igst, sez.Cgst));
        var export = Invoice() with
        {
            SupplyType = EInvoiceSupplyType.EXPWOP, PlaceOfSupply = "96", Buyer = Party("URP", "96", 999999),
            Export = new ExportDetails("1234567", new DateOnly(2026, 12, 30), "INCOK1", "USD", "AE"),
        };
        Assert.Empty(PortalFiles.Check(export, Today));
        Assert.Equal(1000m, PortalFiles.Amounts(export).Total);
        Assert.Contains("\"ShipBNo\":\"1234567\"", PortalFiles.EInvoiceFile([export]));
    }

    [Fact]
    public void EInvoice_MistakesAreNamed()
    {
        string Problems(PrepareEInvoiceRequest r) => string.Join("|", PortalFiles.Check(r, Today));
        Assert.Contains("cannot start with 0", Problems(Invoice() with { DocNumber = "0123" }));
        Assert.Contains("future", Problems(Invoice() with { DocDate = Today.AddDays(1) }));
        Assert.Contains("belongs to state 32", Problems(Invoice() with { Seller = Party(Kerala, "29", 682001) }));
        Assert.Contains("not valid", Problems(Invoice() with { Buyer = Party("29AAFCB5678N1ZZ", "29", 560001) }));
        Assert.Contains("PIN", Problems(Invoice() with { Buyer = Party(Karnataka, "29", 5600) }));
        Assert.Contains("starting with 99", Problems(Invoice(Goods with { HsnCode = "998311" })));
        Assert.Contains("not a GST rate", Problems(Invoice(Goods with { GstRate = 17m })));
        Assert.Contains("discount", Problems(Invoice(Goods with { Discount = 5000m })));
        Assert.Contains("at most 3 decimals", Problems(Invoice(Goods with { UnitPrice = 12.3456m })));
        Assert.Contains("at least one item", Problems(Invoice() with { Items = [] }));
    }

    [Fact]
    public void EWayBill_FollowsBulkFormat()
    {
        Assert.Empty(PortalFiles.Check(Bill(), Today));
        using var doc = JsonDocument.Parse(PortalFiles.EWayBillFile([Bill() with { ShipToStateCode = "33" }]));
        Assert.Equal("1.0.0621", doc.RootElement.GetProperty("version").GetString());
        var b = doc.RootElement.GetProperty("billLists")[0];
        Assert.Equal(Kerala, b.GetProperty("userGstin").GetString());
        Assert.Equal(("O", 1, 2), (b.GetProperty("supplyType").GetString(), b.GetProperty("subSupplyType").GetInt32(), b.GetProperty("transType").GetInt32()));
        Assert.Equal((29, 33), (b.GetProperty("toStateCode").GetInt32(), b.GetProperty("actualToStateCode").GetInt32()));
        Assert.Equal("KL07AB1234", b.GetProperty("vehicleNo").GetString());
        Assert.Equal(1050m, b.GetProperty("totInvValue").GetDecimal());
        Assert.Equal((5m, 0m), (b.GetProperty("itemList")[0].GetProperty("igstRate").GetDecimal(), b.GetProperty("itemList")[0].GetProperty("cgstRate").GetDecimal()));

        // transporter only: Part A, so no transport mode or vehicle
        var partA = Bill() with { VehicleNumber = null, TransporterId = Karnataka };
        Assert.Empty(PortalFiles.Check(partA, Today));
        using var a = JsonDocument.Parse(PortalFiles.EWayBillFile([partA]));
        Assert.False(a.RootElement.GetProperty("billLists")[0].TryGetProperty("transMode", out _));
    }

    [Fact]
    public void EWayBill_ExportUsesTheEwbCodeForOtherCountries()
    {
        var export = Bill() with { SubSupplyType = EwbSubSupplyType.Export, To = Party("URP", "96", 999999), ShipToStateCode = "32" };
        Assert.Empty(PortalFiles.Check(export, Today));
        using var doc = JsonDocument.Parse(PortalFiles.EWayBillFile([export]));
        Assert.Equal(99, doc.RootElement.GetProperty("billLists")[0].GetProperty("toStateCode").GetInt32());
        Assert.Contains(PortalFiles.Check(export with { ShipToStateCode = null }, Today), p => p.Contains("port"));
    }

    [Theory]
    [InlineData("KL07AB1234", true)]
    [InlineData("KA123456", true)]
    [InlineData("KAR1234", true)]
    [InlineData("KA123K1234", true)]
    [InlineData("KA12KAR1234", true)]
    [InlineData("22BH1234AA", true)]
    [InlineData("LORRY", false)]
    [InlineData("1234", false)]
    public void EWayBill_VehicleNumbers(string number, bool ok)
    {
        var problems = new List<string>();
        PortalFiles.CheckVehicle(number, problems);
        Assert.Equal(ok, problems.Count == 0);
    }

    [Fact]
    public void EWayBill_MistakesAreNamed()
    {
        string Problems(PrepareEWayBillRequest r) => string.Join("|", PortalFiles.Check(r, Today));
        Assert.Contains("vehicle number, or the transporter", Problems(Bill() with { VehicleNumber = null }));
        Assert.Contains("airway bill", Problems(Bill() with { VehicleNumber = null, TransportMode = EwbTransportMode.Air }));
        Assert.Contains("Allowed: CHL", Problems(Bill() with { SubSupplyType = EwbSubSupplyType.JobWork }));
        Assert.Contains("not available for this direction", Problems(Bill() with { SubSupplyType = EwbSubSupplyType.Import }));
        Assert.Contains("goods", Problems(Bill() with { Items = [Goods with { IsService = true, HsnCode = "998311" }] }));
    }

    private const string Entry = """{"AckNo":112010000002315,"AckDt":"2026-12-30 15:18:00","Irn":"AB","SignedQRCode":"x","Status":"ACT","EwbNo":null}""";

    [Theory]
    [InlineData(Entry)]
    [InlineData("[" + Entry + "]")]
    [InlineData("""{"Status":"1","Data":""" + Entry + "}")]
    public void PortalResponse_IsFoundHoweverItIsWrapped(string json)
    {
        var e = Assert.Single(PortalFiles.ReadIrpResponse(json));
        Assert.Equal(("ab", "112010000002315"), (e.Irn, e.AckNo));
        Assert.Equal(new DateTimeOffset(2026, 12, 30, 9, 48, 0, TimeSpan.Zero), e.AckDate.ToUniversalTime()); // Indian time
    }

    [Fact]
    public void PortalResponse_DataAsText_AndRubbish()
    {
        Assert.Single(PortalFiles.ReadIrpResponse(JsonSerializer.Serialize(new { Status = "1", Data = Entry })));
        Assert.Empty(PortalFiles.ReadIrpResponse("""{"Status":"0","ErrorDetails":[{"ErrorCode":"2150"}]}"""));
        Assert.Throws<ArgumentException>(() => PortalFiles.ReadIrpResponse("not json"));
    }

    [Fact]
    public void SignedQr_IsRead_AndPlainTextIsRefused()
    {
        var payload = JsonSerializer.Serialize(new { data = JsonSerializer.Serialize(new { SellerGstin = Kerala, DocNo = "A1", Irn = "ff" }), iss = "NIC" });
        var token = "e30." + Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + "." + new string('a', 342);
        Assert.Equal(new PortalFiles.SignedQr(Kerala, "A1", "ff"), PortalFiles.ReadSignedQr(token));
        Assert.Null(PortalFiles.ReadSignedQr("""{"data":{},"sig":"NIC-IRP-SIG-1234"}"""));
    }

    [Theory]
    [InlineData("=HYPERLINK(1) Traders", "HYPERLINK(1) Traders")]
    [InlineData("-Rao, Sons & Co.", "Rao Sons & Co.")]
    [InlineData("Naïve  \"Co\"", "Na ve Co")]
    public void BankFileText_IsPlain(string input, string expected) => Assert.Equal(expected, ConnectedBankingService.BankText(input, 60));
}
