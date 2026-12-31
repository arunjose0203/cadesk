using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CaDesk.Application.Clients;
using CaDesk.Domain.EInvoicing;

namespace CaDesk.Application.EInvoicing;

public record ItemAmounts(decimal Gross, decimal Taxable, decimal Igst, decimal Cgst, decimal Sgst, decimal Cess, decimal Total);

public record DocumentAmounts(IReadOnlyList<ItemAmounts> Items, decimal Taxable, decimal Igst, decimal Cgst, decimal Sgst, decimal Cess, decimal Total);

/// <summary>
/// Builds and checks the JSON files the portals accept: NIC e-invoice schema 1.1 and the
/// e-way bill bulk format 1.0.0621. Pure functions, unit-tested.
/// </summary>
public static partial class PortalFiles
{
    public const string EInvoiceSchemaVersion = "1.1";
    public const string EwbSchemaVersion = "1.0.0621";
    public const string OverseasState = "96"; // e-invoice code; the e-way bill portal uses 99
    public const int OverseasPincode = 999999;

    private static readonly decimal[] GstRates = [0m, 0.1m, 0.25m, 1m, 1.5m, 3m, 5m, 6m, 7.5m, 12m, 18m, 28m, 40m];
    private static readonly HashSet<string> States =
        [.. Enumerable.Range(1, 38).Where(n => n is not (25 or 28)).Select(n => n.ToString("00")), "97"];
    private static readonly HashSet<string> Units =
    [
        "BAG", "BAL", "BDL", "BKL", "BOU", "BOX", "BTL", "BUN", "CAN", "CBM", "CCM", "CMS", "CTN", "DOZ", "DRM", "GGK", "GMS", "GRS",
        "GYD", "KGS", "KLR", "KME", "LTR", "MLT", "MTR", "MTS", "NOS", "OTH", "PAC", "PCS", "PRS", "QTL", "ROL", "SET", "SQF", "SQM",
        "SQY", "TBS", "TGM", "THD", "TON", "TUB", "UGS", "UNT", "YDS",
    ];

    [GeneratedRegex("^[a-zA-Z1-9][a-zA-Z0-9/-]{0,15}$")] private static partial Regex DocNumberPattern();
    [GeneratedRegex("^([0-9]{4}|[0-9]{6}|[0-9]{8})$")] private static partial Regex HsnPattern();
    [GeneratedRegex("^([A-Z]{2}[0-9]{1,3}[A-Z]{0,3}[0-9]{4}|[0-9]{2}BH[0-9]{4}[A-Z]{1,2}|[A-Z]{3}[0-9]{4}|DF[A-Z0-9]{4,13}|TR[A-Z0-9]{4,13}|BP[A-Z0-9]{4,13}|NP[A-Z0-9]{4,13})$")] private static partial Regex VehiclePattern();
    [GeneratedRegex("^[0-9]{2}[0-9A-Z]{13}$")] private static partial Regex TransporterPattern();

    private static decimal R(decimal n) => Math.Round(n, 2, MidpointRounding.AwayFromZero);
    private static string Date(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    public static bool IsExport(EInvoiceSupplyType t) => t is EInvoiceSupplyType.EXPWP or EInvoiceSupplyType.EXPWOP;
    private static bool WithoutTax(EInvoiceSupplyType t) => t is EInvoiceSupplyType.EXPWOP or EInvoiceSupplyType.SEZWOP;

    public static string FinancialYear(DateOnly d)
    {
        var start = d.Month >= 4 ? d.Year : d.Year - 1;
        return $"{start}-{(start + 1) % 100:00}";
    }

    // ------------------------------------------------------------------ amounts

    public static DocumentAmounts Amounts(PrepareEInvoiceRequest r)
    {
        var igst = r.SupplyType is not (EInvoiceSupplyType.B2B or EInvoiceSupplyType.DEXP) || r.Seller.StateCode != r.PlaceOfSupply;
        return Amounts(r.Items, igst, WithoutTax(r.SupplyType), r.OtherCharges + r.RoundOff);
    }

    public static DocumentAmounts Amounts(PrepareEWayBillRequest r) =>
        Amounts(r.Items, UsesIgst(r), false, r.OtherCharges);

    private static bool UsesIgst(PrepareEWayBillRequest r) => r.UseIgst ?? r.From.StateCode != r.To.StateCode;

    private static DocumentAmounts Amounts(IReadOnlyList<DocumentItem> items, bool igst, bool withoutTax, decimal otherCharges)
    {
        var list = items.Select(i =>
        {
            var gross = R(i.Quantity * i.UnitPrice);
            var taxable = gross - R(i.Discount);
            var tax = withoutTax ? 0m : taxable * i.GstRate / 100m;
            var cess = withoutTax ? 0m : R(taxable * i.CessRate / 100m);
            var (ig, half) = igst ? (R(tax), 0m) : (0m, R(tax / 2m));
            return new ItemAmounts(gross, taxable, ig, half, half, cess, taxable + ig + half + half + cess);
        }).ToList();
        return new DocumentAmounts(list, list.Sum(x => x.Taxable), list.Sum(x => x.Igst), list.Sum(x => x.Cgst), list.Sum(x => x.Sgst),
            list.Sum(x => x.Cess), list.Sum(x => x.Total) + R(otherCharges));
    }

    // ------------------------------------------------------------------ checks

    public static List<string> Check(PrepareEInvoiceRequest r, DateOnly today)
    {
        var e = new List<string>();
        CheckDocNumber(r.DocNumber, "Document number", e);
        if (r.DocDate > today) e.Add("The document date cannot be in the future.");
        CheckParty(r.Seller, "Seller", allowUnregistered: false, e);
        var export = IsExport(r.SupplyType);
        CheckParty(r.Buyer, "Buyer", allowUnregistered: export, e, export);
        if (export)
        {
            if (r.Buyer.Gstin != "URP") e.Add("For an export the buyer's GSTIN must be URP.");
            if (r.Buyer.StateCode != OverseasState || r.PlaceOfSupply != OverseasState) e.Add("For an export the buyer's state and the place of supply must be 96 (other country).");
        }
        else if (!States.Contains(r.PlaceOfSupply)) e.Add("Choose the place of supply.");
        if (r.Seller.Gstin == r.Buyer.Gstin) e.Add("The buyer's GSTIN is the same as the seller's.");
        CheckItems(r.Items, goodsOnly: false, e);
        CheckTotals(Amounts(r), r.OtherCharges, e);
        if (Math.Abs(r.RoundOff) > 99.99m) e.Add("Round-off cannot be more than Rs 99.99.");
        if (r.OriginalDocNumber is { Length: > 0 } original)
        {
            CheckDocNumber(original, "Original invoice number", e);
            if (r.OriginalDocDate is null) e.Add("Enter the original invoice date.");
            else if (r.OriginalDocDate > r.DocDate) e.Add("The original invoice cannot be dated after this document.");
        }
        if (r.Export is { } x)
        {
            if (Text(x.CountryCode) is { } c && !Regex.IsMatch(c, "^[A-Z]{2}$")) e.Add("The country code must be two capital letters, e.g. AE.");
            if (Text(x.CurrencyCode) is { } cur && !Regex.IsMatch(cur, "^[A-Z]{3}$")) e.Add("The currency code must be three capital letters, e.g. USD.");
            if (Text(x.PortCode) is { } p && !Regex.IsMatch(p, "^[0-9A-Za-z]{2,10}$")) e.Add("The port code must be 2 to 10 letters or digits.");
            if (Text(x.ShippingBillNumber) is { Length: > 20 }) e.Add("The shipping bill number is longer than 20 characters.");
        }
        return e;
    }

    public static List<string> Check(PrepareEWayBillRequest r, DateOnly today)
    {
        var e = new List<string>();
        CheckDocNumber(r.DocNumber, "Document number", e);
        if (r.DocDate > today) e.Add("The document date cannot be in the future.");
        if (r.DocType is not ("INV" or "BIL" or "BOE" or "CHL" or "OTH")) e.Add("Choose the document type.");
        var outward = r.SupplyType == EwbSupplyType.Outward;
        CheckParty(r.From, "Consignor", allowUnregistered: !outward, e, overseasAllowed: !outward && r.From.StateCode == OverseasState);
        CheckParty(r.To, "Consignee", allowUnregistered: outward, e, overseasAllowed: outward && r.To.StateCode == OverseasState);
        if (!Array.Exists(AllowedDocTypes(r.SupplyType, r.SubSupplyType), d => d == r.DocType))
            e.Add(AllowedDocTypes(r.SupplyType, r.SubSupplyType).Length == 0
                ? "This reason for transport is not available for this direction."
                : "This document type is not allowed for the reason for transport. Allowed: " + string.Join(", ", AllowedDocTypes(r.SupplyType, r.SubSupplyType)) + ".");
        if (r.SubSupplyType == EwbSubSupplyType.Others && Text(r.SubSupplyDescription) is null) e.Add("Describe the reason for transport.");
        foreach (var (code, name) in new[] { (r.DispatchStateCode, "dispatch"), (r.ShipToStateCode, "delivery") })
            if (Text(code) is { } c && !States.Contains(c)) e.Add($"Choose a valid {name} state.");
        if (r.To.StateCode == OverseasState && Text(r.ShipToStateCode) is null) e.Add("For an export choose the state of the port as the delivery state.");
        if (r.From.StateCode == OverseasState && Text(r.DispatchStateCode) is null) e.Add("For an import choose the state of the port as the dispatch state.");
        CheckItems(r.Items, goodsOnly: true, e);
        CheckTotals(Amounts(r), r.OtherCharges, e);
        if (r.DistanceKm is < 0 or > 4000) e.Add("Distance must be 0 to 4000 km. Enter 0 to let the portal work it out.");

        var vehicle = Text(r.VehicleNumber);
        if (vehicle is not null) CheckVehicle(vehicle, e);
        if (Text(r.TransporterId) is { } id && !TransporterPattern().IsMatch(id.ToUpperInvariant())) e.Add("The transporter ID must be a 15-character GSTIN or TRANSIN.");
        if (Text(r.TransportDocNumber) is { Length: > 15 }) e.Add("The transport document number is longer than 15 characters.");
        if (r.TransportDocDate < r.DocDate) e.Add("The transport document cannot be dated before the document itself.");
        var hasDoc = Text(r.TransportDocNumber) is not null && r.TransportDocDate is not null;
        if (Text(r.TransporterId) is null || vehicle is not null || hasDoc)
        {
            if (r.TransportMode == EwbTransportMode.Road && vehicle is null) e.Add("Enter the vehicle number, or the transporter's ID if they will add the vehicle.");
            if (r.TransportMode is EwbTransportMode.Rail or EwbTransportMode.Air && !hasDoc) e.Add("Enter the railway receipt or airway bill number and date.");
            if (r.TransportMode == EwbTransportMode.Ship && vehicle is null && !hasDoc) e.Add("Enter the bill of lading number and date, or the vehicle number.");
        }
        return e;
    }

    public static void CheckVehicle(string vehicle, List<string> errors)
    {
        if (!VehiclePattern().IsMatch(CleanVehicle(vehicle))) errors.Add($"Vehicle number \"{vehicle}\" is not in a valid format, e.g. KL07AB1234.");
    }

    public static string CleanVehicle(string vehicle) => Regex.Replace(vehicle, @"[\s-]", "").ToUpperInvariant();

    /// <summary>Table 2 of the e-way bill portal's validation sheet.</summary>
    public static string[] AllowedDocTypes(EwbSupplyType direction, EwbSubSupplyType sub) => (direction, sub) switch
    {
        (_, EwbSubSupplyType.Supply) => ["INV", "BIL"],
        (EwbSupplyType.Outward, EwbSubSupplyType.Export) => ["INV", "BIL"],
        (EwbSupplyType.Inward, EwbSubSupplyType.Import) => ["BOE"],
        (EwbSupplyType.Outward, EwbSubSupplyType.JobWork) => ["CHL"],
        (EwbSupplyType.Outward, EwbSubSupplyType.SKD_CKD) => ["INV", "BIL", "CHL"],
        (EwbSupplyType.Inward, EwbSubSupplyType.SKD_CKD) => ["BOE", "INV", "BIL", "CHL"],
        (EwbSupplyType.Outward, EwbSubSupplyType.RecipientNotKnown) => ["CHL", "OTH"],
        (_, EwbSubSupplyType.ForOwnUse) => ["CHL"],
        (_, EwbSubSupplyType.Exhibition) => ["CHL"],
        (EwbSupplyType.Outward, EwbSubSupplyType.LineSale) => ["CHL"],
        (EwbSupplyType.Inward, EwbSubSupplyType.JobWorkReturns) => ["CHL"],
        (EwbSupplyType.Inward, EwbSubSupplyType.SalesReturn) => ["CHL"],
        (_, EwbSubSupplyType.Others) => ["CHL", "OTH"],
        _ => [],
    };

    private static void CheckDocNumber(string value, string name, List<string> e)
    {
        if (!DocNumberPattern().IsMatch(value ?? "")) e.Add($"{name} must be 1 to 16 letters, digits, / or -, and cannot start with 0, / or -.");
    }

    private static void CheckParty(PartyDetails p, string who, bool allowUnregistered, List<string> e, bool overseasAllowed = false)
    {
        if (p.Gstin == "URP")
        {
            if (!allowUnregistered) e.Add($"{who}: a registered person's GSTIN is needed.");
        }
        else if (!Regex.IsMatch(p.Gstin ?? "", "^[0-9]{2}[0-9A-Z]{13}$") || !TaxIdRules.GstinCheckDigitOk(p.Gstin!)) e.Add($"{who}: the GSTIN \"{p.Gstin}\" is not valid.");
        else if (p.Gstin![..2] != p.StateCode) e.Add($"{who}: the GSTIN belongs to state {p.Gstin[..2]}, not {p.StateCode}.");

        if (overseasAllowed && p.StateCode == OverseasState)
        {
            if (p.Pincode != OverseasPincode) e.Add($"{who}: use PIN code 999999 for an address outside India.");
        }
        else
        {
            if (!States.Contains(p.StateCode)) e.Add($"{who}: choose the state.");
            if (p.Pincode is < 100000 or > 999998) e.Add($"{who}: enter the six-digit PIN code.");
        }
        CheckText(p.LegalName, $"{who}: legal name", 3, 100, true, e);
        CheckText(p.TradeName, $"{who}: trade name", 3, 100, false, e);
        CheckText(p.Address1, $"{who}: address line 1", 1, 100, true, e);
        CheckText(p.Address2, $"{who}: address line 2", 3, 100, false, e);
        CheckText(p.Location, $"{who}: city or place", 3, 50, true, e);
    }

    private static void CheckText(string? value, string name, int min, int max, bool required, List<string> e)
    {
        var v = Text(value);
        if (v is null) { if (required) e.Add($"{name} is missing."); return; }
        if (v.Length < min || v.Length > max) e.Add($"{name} must be {min} to {max} characters.");
        if (v.Contains('"') || v.Contains('\\')) e.Add($"{name} cannot contain \" or \\.");
    }

    private static void CheckItems(IReadOnlyList<DocumentItem>? items, bool goodsOnly, List<string> e)
    {
        if (items is null || items.Count == 0) { e.Add("Add at least one item."); return; }
        if (items.Count > 1000) e.Add("A document can have at most 1000 items.");
        for (var n = 0; n < items.Count; n++)
        {
            var i = items[n];
            var who = $"Item {n + 1}";
            CheckText(i.Description, $"{who}: description", 3, goodsOnly ? 100 : 300, true, e);
            var hsn = i.HsnCode ?? "";
            if (!HsnPattern().IsMatch(hsn)) e.Add($"{who}: HSN/SAC must be 4, 6 or 8 digits.");
            else if (hsn.StartsWith("99", StringComparison.Ordinal) != i.IsService) e.Add($"{who}: a code starting with 99 is a service, any other code is goods.");
            if (i.Quantity < 0 || (!i.IsService && i.Quantity == 0)) e.Add($"{who}: enter the quantity.");
            if (!i.IsService && !Units.Contains(i.Unit ?? "")) e.Add($"{who}: choose the unit.");
            if (i.UnitPrice < 0) e.Add($"{who}: the unit price cannot be negative.");
            // more decimals would be cut in the file, and the amount would no longer match quantity x price
            if (i.Quantity != Math.Round(i.Quantity, 3) || i.UnitPrice != Math.Round(i.UnitPrice, 3)) e.Add($"{who}: use at most 3 decimals for the quantity and the unit price.");
            if (i.Discount < 0 || R(i.Discount) > R(i.Quantity * i.UnitPrice)) e.Add($"{who}: the discount cannot be negative or more than the amount.");
            if (!GstRates.Contains(i.GstRate)) e.Add($"{who}: {i.GstRate}% is not a GST rate.");
            if (i.CessRate is < 0 or > 999) e.Add($"{who}: the cess rate is not valid.");
        }
        if (goodsOnly && items.All(i => i.IsService)) e.Add("An e-way bill needs at least one item of goods.");
    }

    private static void CheckTotals(DocumentAmounts a, decimal otherCharges, List<string> e)
    {
        if (otherCharges < 0) e.Add("Other charges cannot be negative.");
        if (a.Total <= 0) e.Add("The document total must be more than zero.");
    }

    // ------------------------------------------------------------------ files

    private static readonly JsonSerializerOptions FileJson = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = null,
        DictionaryKeyPolicy = null,
    };

    private static string YesNo(bool b) => b ? "Y" : "N";

    /// <summary>The array of documents for e-invoice bulk upload.</summary>
    public static string EInvoiceFile(IEnumerable<PrepareEInvoiceRequest> documents) =>
        JsonSerializer.Serialize(documents.Select(EInvoice).ToList(), FileJson);

    private static object Party(PartyDetails p, string? pos) => new
    {
        p.Gstin,
        LglNm = p.LegalName.Trim(),
        TrdNm = Text(p.TradeName),
        Pos = pos,
        Addr1 = p.Address1.Trim(),
        Addr2 = Text(p.Address2),
        Loc = p.Location.Trim(),
        Pin = p.Pincode,
        Stcd = p.StateCode,
        Ph = Text(p.Phone),
        Em = Text(p.Email),
    };

    private static object EInvoice(PrepareEInvoiceRequest r)
    {
        var a = Amounts(r);
        return new
        {
            Version = EInvoiceSchemaVersion,
            TranDtls = new { TaxSch = "GST", SupTyp = r.SupplyType.ToString(), RegRev = YesNo(r.ReverseCharge), IgstOnIntra = "N" },
            DocDtls = new { Typ = r.DocType.ToString(), No = r.DocNumber, Dt = Date(r.DocDate) },
            SellerDtls = Party(r.Seller, null),
            BuyerDtls = Party(r.Buyer, r.PlaceOfSupply),
            ItemList = r.Items.Select((i, n) => new
            {
                SlNo = (n + 1).ToString(CultureInfo.InvariantCulture),
                PrdDesc = i.Description.Trim(),
                IsServc = YesNo(i.IsService),
                HsnCd = i.HsnCode,
                Qty = i.IsService && i.Quantity == 0 ? (decimal?)null : i.Quantity,
                Unit = i.IsService ? (Units.Contains(i.Unit ?? "") ? i.Unit : null) : i.Unit,
                UnitPrice = Math.Round(i.UnitPrice, 3, MidpointRounding.AwayFromZero),
                TotAmt = a.Items[n].Gross,
                Discount = R(i.Discount),
                AssAmt = a.Items[n].Taxable,
                GstRt = WithoutTax(r.SupplyType) ? 0m : i.GstRate,
                IgstAmt = a.Items[n].Igst,
                CgstAmt = a.Items[n].Cgst,
                SgstAmt = a.Items[n].Sgst,
                CesRt = WithoutTax(r.SupplyType) ? 0m : i.CessRate,
                CesAmt = a.Items[n].Cess,
                TotItemVal = a.Items[n].Total,
            }).ToList(),
            ValDtls = new
            {
                AssVal = a.Taxable, CgstVal = a.Cgst, SgstVal = a.Sgst, IgstVal = a.Igst, CesVal = a.Cess,
                OthChrg = R(r.OtherCharges), RndOffAmt = R(r.RoundOff), TotInvVal = a.Total,
            },
            RefDtls = Text(r.OriginalDocNumber) is { } original && r.OriginalDocDate is { } od
                ? new { PrecDocDtls = new[] { new { InvNo = original, InvDt = Date(od) } } }
                : null,
            ExpDtls = IsExport(r.SupplyType) && r.Export is { } x && (Text(x.ShippingBillNumber) ?? Text(x.PortCode) ?? Text(x.CurrencyCode) ?? Text(x.CountryCode)) is not null
                ? new
                {
                    ShipBNo = Text(x.ShippingBillNumber), ShipBDt = x.ShippingBillDate is { } sd ? Date(sd) : null,
                    Port = Text(x.PortCode), ForCur = Text(x.CurrencyCode), CntCode = Text(x.CountryCode),
                }
                : null,
        };
    }

    /// <summary>The bulk upload file for the e-way bill portal.</summary>
    public static string EWayBillFile(IEnumerable<PrepareEWayBillRequest> bills) =>
        JsonSerializer.Serialize(new { version = EwbSchemaVersion, billLists = bills.Select(EWayBill).ToList() }, FileJson);

    /// <summary>The e-way bill portal's code for another country is 99, not the e-invoice portal's 96.</summary>
    private static int EwbState(string code) => code == OverseasState ? 99 : int.Parse(code, CultureInfo.InvariantCulture);

    private static int SubSupplyCode(EwbSubSupplyType t) => t switch
    {
        EwbSubSupplyType.Supply => 1,
        EwbSubSupplyType.Import => 2,
        EwbSubSupplyType.Export => 3,
        EwbSubSupplyType.JobWork => 4,
        EwbSubSupplyType.ForOwnUse => 5,
        EwbSubSupplyType.JobWorkReturns => 6,
        EwbSubSupplyType.SalesReturn => 7,
        EwbSubSupplyType.Others => 8,
        EwbSubSupplyType.SKD_CKD => 9,
        EwbSubSupplyType.LineSale => 10,
        EwbSubSupplyType.RecipientNotKnown => 11,
        EwbSubSupplyType.Exhibition => 12,
        _ => throw new ArgumentOutOfRangeException(nameof(t)),
    };

    public static string UserGstin(PrepareEWayBillRequest r) => r.SupplyType == EwbSupplyType.Outward ? r.From.Gstin : r.To.Gstin;

    /// <summary>Only the transporter is known: the portal issues Part A and the transporter adds the vehicle.</summary>
    public static bool PartAOnly(PrepareEWayBillRequest r) => Text(r.VehicleNumber) is null && Text(r.TransportDocNumber) is null;

    private static object EWayBill(PrepareEWayBillRequest r)
    {
        var a = Amounts(r);
        var igst = UsesIgst(r);
        var from = EwbState(r.From.StateCode);
        var to = EwbState(r.To.StateCode);
        var actualFrom = Text(r.DispatchStateCode) is { } d ? EwbState(d) : from;
        var actualTo = Text(r.ShipToStateCode) is { } s ? EwbState(s) : to;
        var road = r.TransportMode == EwbTransportMode.Road;
        return new
        {
            userGstin = UserGstin(r),
            supplyType = r.SupplyType == EwbSupplyType.Outward ? "O" : "I",
            subSupplyType = SubSupplyCode(r.SubSupplyType),
            subSupplyDesc = Text(r.SubSupplyDescription) ?? "",
            docType = r.DocType,
            docNo = r.DocNumber,
            docDate = Date(r.DocDate),
            transType = (actualFrom != from, actualTo != to) switch { (true, true) => 4, (true, false) => 3, (false, true) => 2, _ => 1 },
            fromGstin = r.From.Gstin,
            fromTrdName = Text(r.From.TradeName) ?? r.From.LegalName.Trim(),
            fromAddr1 = r.From.Address1.Trim(),
            fromAddr2 = Text(r.From.Address2) ?? "",
            fromPlace = r.From.Location.Trim(),
            fromPincode = r.From.Pincode,
            fromStateCode = from,
            actualFromStateCode = actualFrom,
            toGstin = r.To.Gstin,
            toTrdName = Text(r.To.TradeName) ?? r.To.LegalName.Trim(),
            toAddr1 = r.To.Address1.Trim(),
            toAddr2 = Text(r.To.Address2) ?? "",
            toPlace = r.To.Location.Trim(),
            toPincode = r.To.Pincode,
            toStateCode = to,
            actualToStateCode = actualTo,
            totalValue = a.Taxable,
            cgstValue = a.Cgst,
            sgstValue = a.Sgst,
            igstValue = a.Igst,
            cessValue = a.Cess,
            TotNonAdvolVal = 0,
            OthValue = R(r.OtherCharges),
            totInvValue = a.Total,
            transMode = PartAOnly(r) ? (int?)null : (int)r.TransportMode,
            transDistance = r.DistanceKm,
            transporterName = Text(r.TransporterName) ?? "",
            transporterId = Text(r.TransporterId)?.ToUpperInvariant() ?? "",
            transDocNo = Text(r.TransportDocNumber) ?? "",
            transDocDate = r.TransportDocDate is { } td ? Date(td) : "",
            vehicleNo = Text(r.VehicleNumber) is { } v ? CleanVehicle(v) : "",
            // the portal wants "O" for a ship and "R" for rail and air
            vehicleType = PartAOnly(r) ? null
                : r.TransportMode == EwbTransportMode.Ship || (road && r.VehicleType == EwbVehicleType.OverDimensionalCargo) ? "O" : "R",
            mainHsnCode = MainHsn(r.Items),
            itemList = r.Items.Select((i, n) => new
            {
                itemNo = n + 1,
                productName = i.Description.Trim(),
                productDesc = i.Description.Trim(),
                hsnCode = i.HsnCode,
                quantity = i.Quantity,
                qtyUnit = Units.Contains(i.Unit ?? "") ? i.Unit : "OTH",
                taxableAmount = a.Items[n].Taxable,
                sgstRate = igst ? 0m : i.GstRate / 2m,
                cgstRate = igst ? 0m : i.GstRate / 2m,
                igstRate = igst ? i.GstRate : 0m,
                cessRate = i.CessRate,
                cessNonAdvol = 0,
            }).ToList(),
        };
    }

    public static string MainHsn(IReadOnlyList<DocumentItem> items) =>
        items.OrderBy(i => i.IsService).ThenByDescending(i => i.Quantity * i.UnitPrice - i.Discount).First().HsnCode;

    // ------------------------------------------------------------------ portal responses

    public record IrpEntry(string Irn, string AckNo, DateTimeOffset AckDate, string? SignedQrCode, bool Cancelled, string? EwbNumber, DateTimeOffset? EwbDate, DateTimeOffset? EwbValidUntil);

    /// <summary>Portal times are Indian time without an offset.</summary>
    public static bool TryPortalTime(string? text, out DateTimeOffset time)
    {
        string[] formats = ["yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy hh:mm:ss tt", "dd-MM-yyyy HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "dd/MM/yyyy HH:mm", "yyyy-MM-dd HH:mm"];
        if (DateTime.TryParseExact(text?.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            time = new DateTimeOffset(local, IndiaOffset);
            return true;
        }
        time = default;
        return false;
    }

    public static readonly TimeSpan IndiaOffset = TimeSpan.FromHours(5.5);

    /// <summary>
    /// Finds every registered document in a portal response, whatever it is wrapped in: a single
    /// document, a list, or "Data" holding either of them as an object or as text.
    /// </summary>
    public static List<IrpEntry> ReadIrpResponse(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { throw new ArgumentException("This is not a JSON file. Use the response file or text from the e-invoice portal."); }
        using (doc)
        {
            var found = new List<IrpEntry>();
            Visit(doc.RootElement, found, 0);
            return found;
        }
    }

    private static void Visit(JsonElement e, List<IrpEntry> found, int depth)
    {
        if (depth > 8) return;
        if (e.ValueKind == JsonValueKind.Array)
        {
            foreach (var x in e.EnumerateArray()) Visit(x, found, depth + 1);
            return;
        }
        if (e.ValueKind != JsonValueKind.Object) return;

        var fields = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in e.EnumerateObject()) fields[p.Name] = p.Value;
        string? Get(string name) => fields.TryGetValue(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => Text(v.GetString()),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

        if (Get("Irn") is { } irn && Get("AckNo") is { } ack && TryPortalTime(Get("AckDt"), out var ackDate))
        {
            found.Add(new IrpEntry(irn.ToLowerInvariant(), ack, ackDate, Get("SignedQRCode"), string.Equals(Get("Status"), "CNL", StringComparison.OrdinalIgnoreCase),
                Get("EwbNo"), TryPortalTime(Get("EwbDt"), out var ed) ? ed : null, TryPortalTime(Get("EwbValidTill"), out var ev) ? ev : null));
            return;
        }
        foreach (var v in fields.Values)
        {
            if (v.ValueKind is JsonValueKind.Object or JsonValueKind.Array) Visit(v, found, depth + 1);
            else if (v.ValueKind == JsonValueKind.String && v.GetString()!.TrimStart() is ['{' or '[', ..] inner)
            {
                try { using var d = JsonDocument.Parse(inner); Visit(d.RootElement, found, depth + 1); }
                catch (JsonException) { /* ordinary text that happens to start with a bracket */ }
            }
        }
    }

    public record SignedQr(string SellerGstin, string DocNo, string Irn);

    /// <summary>
    /// Reads the details inside a signed QR code (a JWT). This shows which invoice it belongs to;
    /// it does not prove the portal's signature, which the GST e-invoice verifier app checks.
    /// </summary>
    public static SignedQr? ReadSignedQr(string token)
    {
        var parts = token.Trim().Split('.');
        if (parts.Length != 3 || parts[2].Length < 100) return null;
        try
        {
            var s = parts[1].Replace('-', '+').Replace('_', '/');
            using var outer = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='))));
            using var data = JsonDocument.Parse(outer.RootElement.GetProperty("data").GetString()!);
            var d = data.RootElement;
            return new SignedQr(d.GetProperty("SellerGstin").GetString()!, d.GetProperty("DocNo").GetString()!, d.GetProperty("Irn").GetString()!);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or KeyNotFoundException or InvalidOperationException or ArgumentNullException)
        {
            return null;
        }
    }
}
