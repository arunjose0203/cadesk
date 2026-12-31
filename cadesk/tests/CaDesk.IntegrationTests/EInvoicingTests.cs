using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CaDesk.Api.Endpoints;
using CaDesk.Application.Clients;
using CaDesk.Application.EInvoicing;
using CaDesk.Domain.EInvoicing;
using CaDesk.Domain.Features;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>
/// E-invoices and e-way bills: a draft becomes an upload file, and only what the portal returned
/// (IRN, acknowledgement, signed QR, e-way bill number) can turn it into a registered document.
/// </summary>
public class EInvoicingTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string Kerala = Gstin("32AABCK1234M1Z");
    private static readonly string Karnataka = Gstin("29AAFCB5678N1Z");
    private static readonly DateOnly Yesterday = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5)).AddDays(-1);

    private static string Gstin(string body)
    {
        foreach (var c in "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ")
            if (TaxIdRules.GstinCheckDigitOk(body + c)) return body + c;
        throw new InvalidOperationException();
    }

    private async Task<(HttpClient Http, Guid ClientId)> FirmAsync(string name)
    {
        var auth = await api.SignUpAsync(name);
        var http = api.WithToken(auth.AccessToken);
        (await http.PostAsJsonAsync($"/api/features/{FeatureKeys.EInvoicing}", new SetFeatureRequest(true))).EnsureSuccessStatusCode();
        var res = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, "Kerala Spices Pvt Ltd", null, null, "Company", new() { ["PAN"] = "AABCK1234M" }, null, null, null, null));
        res.EnsureSuccessStatusCode();
        return (http, (await res.Content.ReadFromJsonAsync<ClientDto>())!.Id);
    }

    private static PartyDetails Seller => new(Kerala, "Kerala Spices Pvt Ltd", null, "12 MG Road", null, "Kochi", 682001, "32");
    private static PartyDetails Buyer => new(Karnataka, "Bengaluru Foods Pvt Ltd", null, "4 Brigade Road", null, "Bengaluru", 560001, "29");
    private static readonly DocumentItem Pepper = new("Black pepper", false, "090411", 100m, "KGS", 500m, 0m, 5m);

    private static PrepareEInvoiceRequest Invoice(Guid clientId, string number) => new(
        clientId, null, EInvoiceDocType.INV, number, Yesterday, EInvoiceSupplyType.B2B, false, Seller, Buyer, "29", [Pepper]);

    private static PrepareEWayBillRequest Bill(Guid clientId, Guid? invoice, string number) => new(
        clientId, invoice, EwbSupplyType.Outward, EwbSubSupplyType.Supply, null, "INV", number, Yesterday, Seller, Buyer, null, null, null, [Pepper], 0m,
        550, EwbTransportMode.Road, EwbVehicleType.Regular, "KL07AB1234", null, null, null, null);

    private static async Task<T> OkAsync<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, JsonSerializerOptions.Web)!;
    }

    private static async Task RefusedAsync(HttpResponseMessage res, string because)
    {
        Assert.False(res.IsSuccessStatusCode);
        Assert.Contains(because, await res.Content.ReadAsStringAsync());
    }

    private static string Irn(EInvoiceDto d) => IrnGenerator.GenerateIrn(d.SupplierGstin, d.FinancialYear, "INV", d.DocNumber);

    private static string PortalTime(DateTimeOffset t) => t.ToOffset(TimeSpan.FromHours(5.5)).ToString("yyyy-MM-dd HH:mm:ss");

    private static string SignedQr(string gstin, string docNo, string irn)
    {
        var payload = JsonSerializer.Serialize(new { data = JsonSerializer.Serialize(new { SellerGstin = gstin, DocNo = docNo, Irn = irn }), iss = "NIC" });
        return "e30." + Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + "." + new string('a', 342);
    }

    [Fact]
    public async Task Invoice_IsADraftUntilThePortalsResponseIsImported()
    {
        var (http, clientId) = await FirmAsync("EInv Lifecycle");
        var draft = await OkAsync<EInvoiceDto>(await http.PostAsJsonAsync("/api/einvoicing/invoices", Invoice(clientId, "ks/26/1")));
        Assert.Equal((EInvoiceStatus.Draft, "KS/26/1", 52500m), (draft.Status, draft.DocNumber, draft.TotalInvoiceValue));
        Assert.Null(draft.Irn);
        Assert.Null(draft.AckNo);
        Assert.Null(draft.SignedQrCode);
        await RefusedAsync(await http.PostAsJsonAsync("/api/einvoicing/invoices", Invoice(clientId, "KS/26/1")), "already entered");

        // a draft can be corrected and its details read back
        await OkAsync<EInvoiceDto>(await http.PutAsJsonAsync($"/api/einvoicing/invoices/{draft.Id}", Invoice(clientId, "KS/26/1") with { OtherCharges = 100m }));
        var details = (await http.GetFromJsonAsync<PrepareEInvoiceRequest>($"/api/einvoicing/invoices/{draft.Id}/details"))!;
        Assert.Equal(("Kochi", 100m), (details.Seller.Location, details.OtherCharges));

        var bill = await OkAsync<EWayBillDto>(await http.PostAsJsonAsync("/api/einvoicing/ewaybills", Bill(clientId, draft.Id, "KS/26/1")));
        var file = await OkAsync<UploadFileDto>(await http.PostAsJsonAsync("/api/einvoicing/invoices/upload-file", new UploadFileRequest([draft.Id])));
        Assert.StartsWith($"EInvoice_{Kerala}_", file.FileName);
        Assert.Contains("\"No\":\"KS/26/1\"", file.Content);
        Assert.Equal(EInvoiceStatus.Draft, (await http.GetFromJsonAsync<EInvoiceDto>($"/api/einvoicing/invoices/{draft.Id}"))!.Status); // making the file registers nothing

        var irn = Irn(draft);
        var ack = DateTimeOffset.UtcNow.AddMinutes(-5);
        var response = JsonSerializer.Serialize(new object[]
        {
            new { AckNo = 112010000002315, AckDt = PortalTime(ack), Irn = irn, SignedQRCode = SignedQr(Kerala, "KS/26/1", irn), Status = "ACT", EwbNo = 191008688443, EwbDt = PortalTime(ack), EwbValidTill = PortalTime(ack.AddDays(3)) },
            new { AckNo = 112010000002316, AckDt = PortalTime(ack), Irn = new string('a', 64), Status = "ACT" },
        });
        var results = await OkAsync<List<IrpResponseResult>>(await http.PostAsJsonAsync("/api/einvoicing/invoices/portal-response", new ImportIrpResponseRequest(response)));
        Assert.Equal([true, false], results.Select(r => r.Recorded));

        var registered = (await http.GetFromJsonAsync<EInvoiceDto>($"/api/einvoicing/invoices/{draft.Id}"))!;
        Assert.Equal((EInvoiceStatus.Generated, irn, "112010000002315"), (registered.Status, registered.Irn, registered.AckNo));
        var active = (await http.GetFromJsonAsync<EWayBillDto>($"/api/einvoicing/ewaybills/{bill.Id}"))!;
        Assert.Equal((EwbStatus.Active, "191008688443"), (active.Status, active.EwbNumber));

        var summary = (await http.GetFromJsonAsync<EInvoicingSummaryDto>("/api/einvoicing/summary"))!;
        Assert.Equal((0, 1, 1), (summary.DraftEInvoices, summary.ActiveIrnCount, summary.ActiveEWayBills));

        // registered documents are fixed, and leave the upload list
        await RefusedAsync(await http.PutAsJsonAsync($"/api/einvoicing/invoices/{draft.Id}", Invoice(clientId, "KS/26/9")), "Only a draft");
        await RefusedAsync(await http.DeleteAsync($"/api/einvoicing/invoices/{draft.Id}"), "Only a draft");
        await RefusedAsync(await http.PostAsJsonAsync("/api/einvoicing/invoices/upload-file", new UploadFileRequest([draft.Id])), "already registered");
        var cancelled = await OkAsync<EInvoiceDto>(await http.PostAsJsonAsync($"/api/einvoicing/invoices/{draft.Id}/cancel", new CancelEInvoiceRequest("Data entry mistake", null)));
        Assert.Equal(EInvoiceStatus.Cancelled, cancelled.Status);
    }

    [Fact]
    public async Task Irn_ThatIsNotThisInvoices_IsRefused()
    {
        var (http, clientId) = await FirmAsync("EInv Wrong IRN");
        var a = await OkAsync<EInvoiceDto>(await http.PostAsJsonAsync("/api/einvoicing/invoices", Invoice(clientId, "A-1")));
        var b = await OkAsync<EInvoiceDto>(await http.PostAsJsonAsync("/api/einvoicing/invoices", Invoice(clientId, "B-1")));
        var url = $"/api/einvoicing/invoices/{a.Id}/irn";
        var now = DateTimeOffset.UtcNow.AddMinutes(-1);
        await RefusedAsync(await http.PostAsJsonAsync(url, new RecordIrnRequest(Irn(b), "112010000002315", now, null)), "does not belong to A-1");
        await RefusedAsync(await http.PostAsJsonAsync(url, new RecordIrnRequest(Irn(a), "12", now, null)), "acknowledgement number");
        await RefusedAsync(await http.PostAsJsonAsync(url, new RecordIrnRequest(Irn(a), "112010000002315", now, SignedQr(Kerala, "B-1", Irn(b)))), "different invoice");
        await RefusedAsync(await http.PostAsJsonAsync(url, new RecordIrnRequest(Irn(a), "112010000002315", now, "{\"sig\":\"NIC-IRP-SIG-1\"}")), "could not be read");
        await RefusedAsync(await http.PostAsJsonAsync($"/api/einvoicing/invoices/{a.Id}/cancel", new CancelEInvoiceRequest("Duplicate", null)), "no IRN to cancel");
        var ok = await OkAsync<EInvoiceDto>(await http.PostAsJsonAsync(url, new RecordIrnRequest(Irn(a), "112010000002315", now, null)));
        Assert.Equal(EInvoiceStatus.Generated, ok.Status);
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/einvoicing/invoices/{b.Id}")).StatusCode);
    }

    [Fact]
    public async Task BadEWayBillInAResponse_DoesNotLoseTheIrn()
    {
        var (http, clientId) = await FirmAsync("EInv Bad EWB");
        var inv = await OkAsync<EInvoiceDto>(await http.PostAsJsonAsync("/api/einvoicing/invoices", Invoice(clientId, "C-1")));
        var bill = await OkAsync<EWayBillDto>(await http.PostAsJsonAsync("/api/einvoicing/ewaybills", Bill(clientId, inv.Id, "C-1")));
        var at = PortalTime(DateTimeOffset.UtcNow.AddMinutes(-5));
        var json = JsonSerializer.Serialize(new { AckNo = 112010000002315, AckDt = at, Irn = Irn(inv), EwbNo = 12, EwbDt = at });
        var result = Assert.Single(await OkAsync<List<IrpResponseResult>>(await http.PostAsJsonAsync("/api/einvoicing/invoices/portal-response", new ImportIrpResponseRequest(json))));
        Assert.True(result.Recorded);
        Assert.Contains("not the e-way bill", result.Message);
        Assert.Equal(EInvoiceStatus.Generated, (await http.GetFromJsonAsync<EInvoiceDto>($"/api/einvoicing/invoices/{inv.Id}"))!.Status);
        Assert.Equal(EwbStatus.Draft, (await http.GetFromJsonAsync<EWayBillDto>($"/api/einvoicing/ewaybills/{bill.Id}"))!.Status);
    }

    [Fact]
    public async Task EWayBill_NumberValidityVehicleAndCancellation()
    {
        var (http, clientId) = await FirmAsync("EWB Lifecycle");
        var one = await OkAsync<EWayBillDto>(await http.PostAsJsonAsync("/api/einvoicing/ewaybills", Bill(clientId, null, "E-1")));
        var two = await OkAsync<EWayBillDto>(await http.PostAsJsonAsync("/api/einvoicing/ewaybills", Bill(clientId, null, "E-2") with { VehicleNumber = null, TransporterId = Karnataka }));
        Assert.Equal((EwbStatus.Draft, null, null), (one.Status, one.EwbNumber, one.ValidUntil));
        var file = await OkAsync<UploadFileDto>(await http.PostAsJsonAsync("/api/einvoicing/ewaybills/upload-file", new UploadFileRequest([one.Id, two.Id])));
        Assert.Equal(2, file.Count);

        var issued = DateTimeOffset.UtcNow.AddMinutes(-2);
        await RefusedAsync(await http.PostAsJsonAsync($"/api/einvoicing/ewaybills/{one.Id}/number", new RecordEwbNumberRequest("123", issued, null)), "12 digits");
        var active = await OkAsync<EWayBillDto>(await http.PostAsJsonAsync($"/api/einvoicing/ewaybills/{one.Id}/number", new RecordEwbNumberRequest("1910 0868 8443", issued, null)));
        Assert.Equal("191008688443", active.EwbNumber);
        Assert.Equal(EwbValidityCalculator.CalculateExpiry(issued, 550, EwbVehicleType.Regular), active.ValidUntil); // 3 days
        await RefusedAsync(await http.PostAsJsonAsync($"/api/einvoicing/ewaybills/{two.Id}/number", new RecordEwbNumberRequest("191008688443", issued, null)), "already recorded");

        // Part A only: the clock starts when the vehicle is added
        var partA = await OkAsync<EWayBillDto>(await http.PostAsJsonAsync($"/api/einvoicing/ewaybills/{two.Id}/number", new RecordEwbNumberRequest("191008688444", issued, null)));
        Assert.Null(partA.ValidUntil);
        var moving = await OkAsync<EWayBillDto>(await http.PutAsJsonAsync($"/api/einvoicing/ewaybills/{two.Id}/part-b", new UpdateEWayBillPartBRequest("ka 01 xy 9999", null, null, "First time")));
        Assert.Equal("KA01XY9999", moving.VehicleNumber);
        Assert.NotNull(moving.ValidUntil);

        await RefusedAsync(await http.PostAsJsonAsync($"/api/einvoicing/ewaybills/{one.Id}/cancel", new CancelEWayBillRequest("Duplicate", issued.AddDays(2))), "not in the future");
        Assert.Equal(EwbStatus.Cancelled, (await OkAsync<EWayBillDto>(await http.PostAsJsonAsync($"/api/einvoicing/ewaybills/{one.Id}/cancel", new CancelEWayBillRequest("Duplicate")))).Status);
    }

    [Fact]
    public async Task AnotherFirm_CannotSeeOrExport()
    {
        var (a, clientA) = await FirmAsync("EInv Firm A");
        var (b, clientB) = await FirmAsync("EInv Firm B");
        var inv = await OkAsync<EInvoiceDto>(await a.PostAsJsonAsync("/api/einvoicing/invoices", Invoice(clientA, "ISO-1")));
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/einvoicing/invoices/{inv.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/einvoicing/invoices/{inv.Id}/details")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsJsonAsync("/api/einvoicing/invoices/upload-file", new UploadFileRequest([inv.Id]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsJsonAsync("/api/einvoicing/invoices", Invoice(clientA, "ISO-2"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsJsonAsync("/api/einvoicing/ewaybills", Bill(clientB, inv.Id, "ISO-3"))).StatusCode);
    }
}
