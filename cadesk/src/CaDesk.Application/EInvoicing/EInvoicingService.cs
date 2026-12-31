using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CaDesk.Application.Abstractions;
using CaDesk.Domain.EInvoicing;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.EInvoicing;

public sealed class EInvoicingService(IAppDbContext db, TimeProvider clock) : IEInvoicingService
{
    private const int MaxFileBytes = 2 * 1024 * 1024; // both portals refuse larger uploads
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    private DateTimeOffset Now => clock.GetUtcNow();
    private DateOnly Today => DateOnly.FromDateTime(Now.ToOffset(PortalFiles.IndiaOffset).DateTime);

    private static void ThrowIfAny(List<string> problems)
    {
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems.Distinct().Take(12)));
    }

    // ------------------------------------------------------------------ e-invoices

    public async Task<List<EInvoiceDto>> GetEInvoicesAsync(Guid? clientId, EInvoiceStatus? status, CancellationToken ct = default)
    {
        var q = db.EInvoices.AsNoTracking().Include(e => e.Client).AsQueryable();
        if (clientId.HasValue) q = q.Where(e => e.ClientId == clientId.Value);
        if (status.HasValue) q = q.Where(e => e.Status == status.Value);
        var list = await q.OrderByDescending(e => e.DocDate).ThenByDescending(e => e.CreatedAt).ToListAsync(ct);
        return list.Select(Map).ToList();
    }

    public async Task<EInvoiceDto?> GetEInvoiceByIdAsync(Guid id, CancellationToken ct = default)
    {
        var item = await db.EInvoices.AsNoTracking().Include(e => e.Client).FirstOrDefaultAsync(e => e.Id == id, ct);
        return item is null ? null : Map(item);
    }

    public async Task<PrepareEInvoiceRequest?> GetEInvoiceDetailsAsync(Guid id, CancellationToken ct = default)
    {
        var payload = await db.EInvoices.AsNoTracking().Where(e => e.Id == id).Select(e => e.Payload).FirstOrDefaultAsync(ct);
        return Read<PrepareEInvoiceRequest>(payload);
    }

    public async Task<EInvoiceDto> PrepareEInvoiceAsync(PrepareEInvoiceRequest req, CancellationToken ct = default)
    {
        req = Clean(req);
        ThrowIfAny(PortalFiles.Check(req, Today));
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == req.ClientId, ct) ?? throw new KeyNotFoundException("Client not found.");
        await EnsureNotEnteredAsync(req, null, ct);
        var record = new EInvoiceRecord { ClientId = client.Id, Client = client, Status = EInvoiceStatus.Draft };
        Fill(record, req);
        db.EInvoices.Add(record);
        await db.SaveChangesAsync(ct);
        return Map(record);
    }

    public async Task<EInvoiceDto> UpdateEInvoiceAsync(Guid id, PrepareEInvoiceRequest req, CancellationToken ct = default)
    {
        var record = await EInvoiceAsync(id, ct);
        if (record.Status != EInvoiceStatus.Draft)
            throw new BusinessRuleException("Only a draft can be changed. The portal keeps a registered invoice as it was uploaded.");
        req = Clean(req) with { ClientId = record.ClientId };
        ThrowIfAny(PortalFiles.Check(req, Today));
        await EnsureNotEnteredAsync(req, id, ct);
        Fill(record, req);
        await db.SaveChangesAsync(ct);
        return Map(record);
    }

    public async Task DiscardEInvoiceAsync(Guid id, CancellationToken ct = default)
    {
        var record = await EInvoiceAsync(id, ct);
        if (record.Status != EInvoiceStatus.Draft) throw new BusinessRuleException("Only a draft can be discarded.");
        db.EInvoices.Remove(record);
        await db.SaveChangesAsync(ct);
    }

    public async Task<UploadFileDto> BuildEInvoiceFileAsync(UploadFileRequest req, CancellationToken ct = default)
    {
        var ids = Ids(req);
        var records = await db.EInvoices.AsNoTracking().Where(e => ids.Contains(e.Id)).OrderBy(e => e.DocDate).ThenBy(e => e.DocNumber).ToListAsync(ct);
        if (records.Count != ids.Count) throw new KeyNotFoundException("One of the chosen documents was not found.");
        if (records.FirstOrDefault(r => r.Status != EInvoiceStatus.Draft) is { } done)
            throw new BusinessRuleException($"{done.DocNumber} is already registered or cancelled. Choose drafts only.");
        if (records.Select(r => r.SupplierGstin).Distinct().Count() > 1)
            throw new BusinessRuleException("The portal takes one seller GSTIN per upload. Choose documents of one GSTIN.");
        var documents = records.Select(r => Read<PrepareEInvoiceRequest>(r.Payload)
            ?? throw new BusinessRuleException($"{r.DocNumber} has no addresses or items. Open it, complete it and save it again.")).ToList();
        foreach (var d in documents)
            if (PortalFiles.Check(d, Today) is { Count: > 0 } problems) throw new BusinessRuleException($"{d.DocNumber}: {string.Join(" ", problems)}");
        return File($"EInvoice_{records[0].SupplierGstin}_{Stamp()}.json", PortalFiles.EInvoiceFile(documents), documents.Count);
    }

    public async Task<EInvoiceDto> RecordIrnAsync(Guid id, RecordIrnRequest req, CancellationToken ct = default)
    {
        var record = await EInvoiceAsync(id, ct);
        ApplyIrn(record, (req.Irn ?? "").Trim().ToLowerInvariant(), (req.AckNo ?? "").Trim(), req.AckDate, req.SignedQrCode?.Trim());
        await db.SaveChangesAsync(ct);
        return Map(record);
    }

    public async Task<List<IrpResponseResult>> ImportIrpResponseAsync(ImportIrpResponseRequest req, CancellationToken ct = default)
    {
        var entries = PortalFiles.ReadIrpResponse(req.Json ?? "");
        if (entries.Count == 0) throw new ArgumentException("No registered invoice was found in this file. It must have Irn, AckNo and AckDt for each document.");

        // The IRN is a hash of seller, year, type and number, so each entry can only belong to one draft.
        var drafts = (await db.EInvoices.Include(e => e.Client).Where(e => e.Status == EInvoiceStatus.Draft).ToListAsync(ct))
            .DistinctBy(ExpectedIrn).ToDictionary(ExpectedIrn);
        var irns = entries.Select(e => e.Irn).ToList();
        var known = await db.EInvoices.AsNoTracking().Where(e => e.Irn != null && irns.Contains(e.Irn)).ToDictionaryAsync(e => e.Irn!, e => e.DocNumber, ct);
        var draftIds = drafts.Values.Select(d => (Guid?)d.Id).ToList();
        var bills = await db.EWayBills.Where(b => b.Status == EwbStatus.Draft && draftIds.Contains(b.EInvoiceId)).ToListAsync(ct);

        var results = new List<IrpResponseResult>();
        foreach (var e in entries)
        {
            if (known.TryGetValue(e.Irn, out var number)) { results.Add(new(number, e.Irn, false, "Already recorded.")); continue; }
            if (!drafts.Remove(e.Irn, out var draft)) { results.Add(new(null, e.Irn, false, "No draft here matches this IRN.")); continue; }
            if (e.Cancelled) { results.Add(new(draft.DocNumber, e.Irn, false, "The portal shows this IRN as cancelled.")); continue; }
            try
            {
                ApplyIrn(draft, e.Irn, e.AckNo, e.AckDate, e.SignedQrCode);
                var message = "IRN recorded.";
                if (e.EwbNumber is not null && e.EwbDate is { } ewbDate && bills.FirstOrDefault(b => b.EInvoiceId == draft.Id) is { } bill)
                {
                    message = await TryRecordEwbAsync(bill, e.EwbNumber, ewbDate, e.EwbValidUntil, ct) is { } problem
                        ? $"IRN recorded, but not the e-way bill: {problem}"
                        : "IRN and e-way bill number recorded.";
                }
                results.Add(new(draft.DocNumber, e.Irn, true, message));
            }
            catch (Exception ex) when (ex is BusinessRuleException or ArgumentException)
            {
                results.Add(new(draft.DocNumber, e.Irn, false, ex.Message));
            }
        }
        await db.SaveChangesAsync(ct);
        return results;
    }

    public async Task<EInvoiceDto> CancelEInvoiceAsync(Guid id, CancelEInvoiceRequest req, CancellationToken ct = default)
    {
        var record = await EInvoiceAsync(id, ct);
        if (record.Status == EInvoiceStatus.Cancelled) throw new BusinessRuleException("This e-invoice is already cancelled.");
        if (record.Status != EInvoiceStatus.Generated || record.AckDate is not { } ack)
            throw new BusinessRuleException("This document has no IRN to cancel. Discard the draft instead.");
        if (string.IsNullOrWhiteSpace(req.Reason)) throw new ArgumentException("Choose the reason given on the portal.");
        var at = req.CancelledAt ?? Now;
        CheckCancelTime(at, ack, "An IRN can be cancelled on the portal only within 24 hours of the acknowledgement. Issue a credit note instead.");
        record.Status = EInvoiceStatus.Cancelled;
        record.CancelReason = req.Reason.Trim();
        record.CancelRemarks = req.Remarks?.Trim();
        record.CancelledAt = at.ToUniversalTime();
        await db.SaveChangesAsync(ct);
        return Map(record);
    }

    private async Task<EInvoiceRecord> EInvoiceAsync(Guid id, CancellationToken ct) =>
        await db.EInvoices.Include(e => e.Client).FirstOrDefaultAsync(e => e.Id == id, ct) ?? throw new KeyNotFoundException("E-invoice not found.");

    /// <summary>The IRN stands even if the e-way bill in the same response cannot be recorded; returns why not.</summary>
    private async Task<string?> TryRecordEwbAsync(EWayBillRecord bill, string number, DateTimeOffset issued, DateTimeOffset? validUntil, CancellationToken ct)
    {
        try
        {
            await EnsureEwbNumberUnusedAsync(bill.Id, number, ct);
            ApplyEwb(bill, number, issued, validUntil);
            return null;
        }
        catch (Exception ex) when (ex is BusinessRuleException or ArgumentException)
        {
            return ex.Message;
        }
    }

    private async Task EnsureEwbNumberUnusedAsync(Guid billId, string number, CancellationToken ct)
    {
        if (await db.EWayBills.AnyAsync(e => e.Id != billId && e.EwbNumber == number, ct))
            throw new BusinessRuleException("This e-way bill number is already recorded for another document.");
    }

    private static string ExpectedIrn(EInvoiceRecord r) =>
        IrnGenerator.GenerateIrn(r.SupplierGstin, r.FinancialYear, r.DocType.ToString(), r.DocNumber);

    private void ApplyIrn(EInvoiceRecord record, string irn, string ackNo, DateTimeOffset ackDate, string? signedQr)
    {
        if (record.Status != EInvoiceStatus.Draft) throw new BusinessRuleException($"{record.DocNumber} already has an IRN.");
        if (!Regex.IsMatch(irn, "^[0-9a-f]{64}$")) throw new ArgumentException("The IRN must be 64 characters, 0-9 and a-f. Copy it from the portal.");
        if (irn != ExpectedIrn(record))
            throw new BusinessRuleException($"This IRN does not belong to {record.DocNumber}. Check the seller GSTIN, document type, number and date against the portal.");
        if (!Regex.IsMatch(ackNo, "^[0-9]{10,20}$")) throw new ArgumentException("The acknowledgement number must be 10 to 20 digits. Copy it from the portal.");
        var issuedOn = DateOnly.FromDateTime(ackDate.ToOffset(PortalFiles.IndiaOffset).DateTime);
        if (issuedOn < record.DocDate || ackDate > Now.AddMinutes(10)) throw new ArgumentException("The acknowledgement date must be between the document date and now.");
        if (!string.IsNullOrEmpty(signedQr))
        {
            var qr = PortalFiles.ReadSignedQr(signedQr) ?? throw new ArgumentException("The signed QR code text could not be read. Copy the whole text from the portal's response.");
            if (qr.Irn != irn || qr.SellerGstin != record.SupplierGstin) throw new BusinessRuleException("The signed QR code belongs to a different invoice.");
            record.SignedQrCode = signedQr;
        }
        record.Irn = irn;
        record.AckNo = ackNo;
        record.AckDate = ackDate.ToUniversalTime();
        record.Status = EInvoiceStatus.Generated;
    }

    private async Task EnsureNotEnteredAsync(PrepareEInvoiceRequest r, Guid? self, CancellationToken ct)
    {
        var fy = PortalFiles.FinancialYear(r.DocDate);
        if (await db.EInvoices.AnyAsync(e => e.Id != self && e.SupplierGstin == r.Seller.Gstin && e.FinancialYear == fy && e.DocType == r.DocType && e.DocNumber == r.DocNumber, ct))
            throw new BusinessRuleException($"{r.DocNumber} is already entered for FY {fy}. The portal does not accept a number twice, even after cancelling it.");
    }

    private static void Fill(EInvoiceRecord record, PrepareEInvoiceRequest r)
    {
        var a = PortalFiles.Amounts(r);
        record.InvoiceId = r.InvoiceId;
        record.DocType = r.DocType;
        record.DocNumber = r.DocNumber;
        record.DocDate = r.DocDate;
        record.FinancialYear = PortalFiles.FinancialYear(r.DocDate);
        record.SupplierGstin = r.Seller.Gstin;
        record.SupplierTradeName = r.Seller.TradeName ?? r.Seller.LegalName;
        record.RecipientGstin = r.Buyer.Gstin;
        record.RecipientLegalName = r.Buyer.LegalName;
        record.SupplyType = r.SupplyType;
        record.TotalTaxableValue = a.Taxable;
        record.CgstAmount = a.Cgst;
        record.SgstAmount = a.Sgst;
        record.IgstAmount = a.Igst;
        record.CessAmount = a.Cess;
        record.TotalInvoiceValue = a.Total;
        record.Payload = JsonSerializer.Serialize(r, PayloadJson);
    }

    // ------------------------------------------------------------------ e-way bills

    public async Task<List<EWayBillDto>> GetEWayBillsAsync(Guid? clientId, EwbStatus? status, CancellationToken ct = default)
    {
        var q = db.EWayBills.AsNoTracking().Include(e => e.Client).AsQueryable();
        if (clientId.HasValue) q = q.Where(e => e.ClientId == clientId.Value);
        var list = await q.OrderByDescending(e => e.DocDate).ThenByDescending(e => e.CreatedAt).ToListAsync(ct);
        return list.Select(Map).Where(e => status is null || e.Status == status).ToList(); // Expired is worked out from the validity date
    }

    public async Task<EWayBillDto?> GetEWayBillByIdAsync(Guid id, CancellationToken ct = default)
    {
        var item = await db.EWayBills.AsNoTracking().Include(e => e.Client).FirstOrDefaultAsync(e => e.Id == id, ct);
        return item is null ? null : Map(item);
    }

    public async Task<PrepareEWayBillRequest?> GetEWayBillDetailsAsync(Guid id, CancellationToken ct = default)
    {
        var payload = await db.EWayBills.AsNoTracking().Where(e => e.Id == id).Select(e => e.Payload).FirstOrDefaultAsync(ct);
        return Read<PrepareEWayBillRequest>(payload);
    }

    public async Task<EWayBillDto> PrepareEWayBillAsync(PrepareEWayBillRequest req, CancellationToken ct = default)
    {
        req = Clean(req);
        ThrowIfAny(PortalFiles.Check(req, Today));
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == req.ClientId, ct) ?? throw new KeyNotFoundException("Client not found.");
        await EnsureLinkedInvoiceAsync(req, ct);
        var bill = new EWayBillRecord { ClientId = client.Id, Client = client, Status = EwbStatus.Draft };
        Fill(bill, req);
        db.EWayBills.Add(bill);
        await db.SaveChangesAsync(ct);
        return Map(bill);
    }

    public async Task<EWayBillDto> UpdateEWayBillAsync(Guid id, PrepareEWayBillRequest req, CancellationToken ct = default)
    {
        var bill = await EWayBillAsync(id, ct);
        if (bill.Status != EwbStatus.Draft) throw new BusinessRuleException("Only a draft can be changed.");
        req = Clean(req) with { ClientId = bill.ClientId };
        ThrowIfAny(PortalFiles.Check(req, Today));
        await EnsureLinkedInvoiceAsync(req, ct);
        Fill(bill, req);
        await db.SaveChangesAsync(ct);
        return Map(bill);
    }

    public async Task DiscardEWayBillAsync(Guid id, CancellationToken ct = default)
    {
        var bill = await EWayBillAsync(id, ct);
        if (bill.Status != EwbStatus.Draft) throw new BusinessRuleException("Only a draft can be discarded.");
        db.EWayBills.Remove(bill);
        await db.SaveChangesAsync(ct);
    }

    public async Task<UploadFileDto> BuildEWayBillFileAsync(UploadFileRequest req, CancellationToken ct = default)
    {
        var ids = Ids(req);
        var records = await db.EWayBills.AsNoTracking().Where(e => ids.Contains(e.Id)).OrderBy(e => e.DocDate).ThenBy(e => e.DocNumber).ToListAsync(ct);
        if (records.Count != ids.Count) throw new KeyNotFoundException("One of the chosen e-way bills was not found.");
        if (records.FirstOrDefault(r => r.Status != EwbStatus.Draft) is { } done)
            throw new BusinessRuleException($"{done.DocNumber} already has an e-way bill number. Choose drafts only.");
        var bills = records.Select(r => Read<PrepareEWayBillRequest>(r.Payload)
            ?? throw new BusinessRuleException($"{r.DocNumber} has no addresses or items. Open it, complete it and save it again.")).ToList();
        foreach (var b in bills)
            if (PortalFiles.Check(b, Today) is { Count: > 0 } problems) throw new BusinessRuleException($"{b.DocNumber}: {string.Join(" ", problems)}");
        var users = bills.Select(PortalFiles.UserGstin).Distinct().ToList();
        if (users.Count > 1) throw new BusinessRuleException("The portal takes one GSTIN per upload. Choose e-way bills of one GSTIN.");
        return File($"EWayBill_{users[0]}_{Stamp()}.json", PortalFiles.EWayBillFile(bills), bills.Count);
    }

    public async Task<EWayBillDto> RecordEwbNumberAsync(Guid id, RecordEwbNumberRequest req, CancellationToken ct = default)
    {
        var bill = await EWayBillAsync(id, ct);
        var number = Regex.Replace(req.EwbNumber ?? "", @"\s", "");
        await EnsureEwbNumberUnusedAsync(id, number, ct);
        ApplyEwb(bill, number, req.EwbDate, req.ValidUntil);
        await db.SaveChangesAsync(ct);
        return Map(bill);
    }

    public async Task<EWayBillDto> UpdateEWayBillPartBAsync(Guid id, UpdateEWayBillPartBRequest req, CancellationToken ct = default)
    {
        var bill = await EWayBillAsync(id, ct);
        if (bill.Status == EwbStatus.Draft) throw new BusinessRuleException("Edit the draft to change its vehicle.");
        if (bill.Status == EwbStatus.Cancelled) throw new BusinessRuleException("This e-way bill is cancelled.");
        var problems = new List<string>();
        PortalFiles.CheckVehicle(req.VehicleNumber ?? "", problems);
        if (string.IsNullOrWhiteSpace(req.Reason)) problems.Add("Enter the reason given on the portal.");
        if (req.ValidUntil <= bill.EwbDate) problems.Add("The validity cannot end before the e-way bill was generated.");
        ThrowIfAny(problems);
        bill.VehicleNumber = PortalFiles.CleanVehicle(req.VehicleNumber!);
        if (!string.IsNullOrWhiteSpace(req.TransporterId)) bill.TransporterId = req.TransporterId.Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(req.TransporterName)) bill.TransporterName = req.TransporterName.Trim();
        // The first vehicle starts the validity; later ones keep it unless the portal showed a new date.
        if (req.ValidUntil is { } until) bill.ValidUntil = until.ToUniversalTime();
        else if (bill.ValidUntil is null && bill.DistanceKm > 0) bill.ValidUntil = EwbValidityCalculator.CalculateExpiry(Now, bill.DistanceKm, bill.VehicleType).ToUniversalTime();
        await db.SaveChangesAsync(ct);
        return Map(bill);
    }

    public async Task<EWayBillDto> CancelEWayBillAsync(Guid id, CancelEWayBillRequest req, CancellationToken ct = default)
    {
        var bill = await EWayBillAsync(id, ct);
        if (bill.Status == EwbStatus.Cancelled) throw new BusinessRuleException("This e-way bill is already cancelled.");
        if (bill.Status == EwbStatus.Draft || bill.EwbDate is not { } issued) throw new BusinessRuleException("This document has no e-way bill to cancel. Discard the draft instead.");
        if (string.IsNullOrWhiteSpace(req.Reason)) throw new ArgumentException("Choose the reason given on the portal.");
        var at = req.CancelledAt ?? Now;
        CheckCancelTime(at, issued, "An e-way bill can be cancelled on the portal only within 24 hours of generating it.");
        bill.Status = EwbStatus.Cancelled;
        bill.CancelReason = req.Reason.Trim();
        bill.CancelledAt = at.ToUniversalTime();
        await db.SaveChangesAsync(ct);
        return Map(bill);
    }

    private async Task<EWayBillRecord> EWayBillAsync(Guid id, CancellationToken ct) =>
        await db.EWayBills.Include(e => e.Client).FirstOrDefaultAsync(e => e.Id == id, ct) ?? throw new KeyNotFoundException("E-way bill not found.");

    private async Task EnsureLinkedInvoiceAsync(PrepareEWayBillRequest r, CancellationToken ct)
    {
        if (r.EInvoiceId is { } invoice && !await db.EInvoices.AnyAsync(e => e.Id == invoice && e.ClientId == r.ClientId, ct))
            throw new KeyNotFoundException("The linked e-invoice was not found for this client.");
    }

    private void ApplyEwb(EWayBillRecord bill, string number, DateTimeOffset issued, DateTimeOffset? validUntil)
    {
        if (bill.Status != EwbStatus.Draft) throw new BusinessRuleException($"{bill.DocNumber} already has an e-way bill number.");
        if (!Regex.IsMatch(number, "^[0-9]{12}$")) throw new ArgumentException("The e-way bill number must be 12 digits. Copy it from the portal.");
        var issuedOn = DateOnly.FromDateTime(issued.ToOffset(PortalFiles.IndiaOffset).DateTime);
        if (issuedOn < bill.DocDate || issued > Now.AddMinutes(10)) throw new ArgumentException("The e-way bill date must be between the document date and now.");
        if (validUntil <= issued) throw new ArgumentException("The validity must end after the e-way bill was generated.");
        bill.EwbNumber = number;
        bill.EwbDate = issued.ToUniversalTime();
        // Without Part B the validity has not started; with it, Rule 138(10) gives the date if it was not entered.
        var partB = !string.IsNullOrEmpty(bill.VehicleNumber) || (Read<PrepareEWayBillRequest>(bill.Payload) is { } p && !PortalFiles.PartAOnly(p));
        bill.ValidUntil = validUntil?.ToUniversalTime()
            ?? (partB && bill.DistanceKm > 0 ? EwbValidityCalculator.CalculateExpiry(issued, bill.DistanceKm, bill.VehicleType).ToUniversalTime() : null);
        bill.Status = EwbStatus.Active;
    }

    private static void Fill(EWayBillRecord bill, PrepareEWayBillRequest r)
    {
        bill.EInvoiceId = r.EInvoiceId;
        bill.SupplyType = r.SupplyType;
        bill.SubSupplyType = r.SubSupplyType;
        bill.DocType = r.DocType;
        bill.DocNumber = r.DocNumber;
        bill.DocDate = r.DocDate;
        bill.FromGstin = r.From.Gstin;
        bill.FromTradeName = r.From.TradeName ?? r.From.LegalName;
        bill.FromPincode = r.From.Pincode.ToString(CultureInfo.InvariantCulture);
        bill.FromStateCode = int.Parse(r.From.StateCode, CultureInfo.InvariantCulture);
        bill.ToGstin = r.To.Gstin;
        bill.ToTradeName = r.To.TradeName ?? r.To.LegalName;
        bill.ToPincode = r.To.Pincode.ToString(CultureInfo.InvariantCulture);
        bill.ToStateCode = int.Parse(r.To.StateCode, CultureInfo.InvariantCulture);
        bill.TotalValue = PortalFiles.Amounts(r).Total;
        bill.HsnCode = PortalFiles.MainHsn(r.Items);
        bill.DistanceKm = r.DistanceKm;
        bill.TransportMode = r.TransportMode;
        bill.VehicleType = r.VehicleType;
        bill.VehicleNumber = r.VehicleNumber is null ? null : PortalFiles.CleanVehicle(r.VehicleNumber);
        bill.TransporterId = r.TransporterId;
        bill.TransporterName = r.TransporterName;
        bill.Payload = JsonSerializer.Serialize(r, PayloadJson);
    }

    // ------------------------------------------------------------------ summary

    public async Task<EInvoicingSummaryDto> GetSummaryAsync(Guid? clientId, CancellationToken ct = default)
    {
        var now = Now;
        var soon = now.AddHours(24);
        var inv = db.EInvoices.AsNoTracking();
        var ewb = db.EWayBills.AsNoTracking();
        if (clientId.HasValue)
        {
            inv = inv.Where(e => e.ClientId == clientId.Value);
            ewb = ewb.Where(e => e.ClientId == clientId.Value);
        }
        var active = ewb.Where(e => (e.Status == EwbStatus.Active || e.Status == EwbStatus.Extended) && (e.ValidUntil == null || e.ValidUntil >= now));
        return new EInvoicingSummaryDto(
            await inv.CountAsync(e => e.Status == EInvoiceStatus.Draft, ct),
            await inv.CountAsync(e => e.Status == EInvoiceStatus.Generated, ct),
            await inv.CountAsync(e => e.Status == EInvoiceStatus.Cancelled, ct),
            await inv.Where(e => e.Status == EInvoiceStatus.Generated).SumAsync(e => e.TotalInvoiceValue, ct),
            await ewb.CountAsync(e => e.Status == EwbStatus.Draft, ct),
            await active.CountAsync(ct),
            await active.CountAsync(e => e.ValidUntil != null && e.ValidUntil <= soon, ct),
            await active.SumAsync(e => e.TotalValue, ct));
    }

    // ------------------------------------------------------------------ helpers

    private void CheckCancelTime(DateTimeOffset at, DateTimeOffset issued, string tooLate)
    {
        if (at < issued.AddMinutes(-1) || at > Now.AddMinutes(10)) throw new ArgumentException("The cancellation time must be after it was issued and not in the future.");
        if (at - issued > TimeSpan.FromHours(24)) throw new BusinessRuleException(tooLate);
    }

    private static T? Read<T>(string? payload) where T : class => payload is null ? null : JsonSerializer.Deserialize<T>(payload, PayloadJson);

    private static List<Guid> Ids(UploadFileRequest r)
    {
        var ids = (r.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new ArgumentException("Choose at least one document.");
        if (ids.Count > 1000) throw new ArgumentException("Choose at most 1000 documents at a time.");
        return ids;
    }

    private string Stamp() => Now.ToOffset(PortalFiles.IndiaOffset).ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture);

    private static UploadFileDto File(string name, string content, int count)
    {
        if (Encoding.UTF8.GetByteCount(content) > MaxFileBytes) throw new BusinessRuleException("The file is larger than the portal's 2 MB limit. Choose fewer documents.");
        return new UploadFileDto(name, content, count);
    }

    private static string? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string Upper(string? s) => (s ?? "").Trim().ToUpperInvariant();

    private static PartyDetails Clean(PartyDetails? p)
    {
        if (p is null) throw new ArgumentException("Both parties are needed.");
        return p with
        {
            Gstin = Upper(p.Gstin) is { Length: > 0 } g ? g : "URP", LegalName = (p.LegalName ?? "").Trim(), TradeName = Text(p.TradeName),
            Address1 = (p.Address1 ?? "").Trim(), Address2 = Text(p.Address2), Location = (p.Location ?? "").Trim(), StateCode = (p.StateCode ?? "").Trim().PadLeft(2, '0'),
            Phone = Text(p.Phone), Email = Text(p.Email),
        };
    }

    private static List<DocumentItem> Clean(List<DocumentItem>? items) =>
        (items ?? []).Select(i => i with { Description = (i.Description ?? "").Trim(), HsnCode = (i.HsnCode ?? "").Trim(), Unit = Text(i.Unit)?.ToUpperInvariant() }).ToList();

    private static PrepareEInvoiceRequest Clean(PrepareEInvoiceRequest r) => r with
    {
        // the portal treats numbers as case-insensitive and hashes them in capitals
        DocNumber = Upper(r.DocNumber), Seller = Clean(r.Seller), Buyer = Clean(r.Buyer), Items = Clean(r.Items),
        PlaceOfSupply = (r.PlaceOfSupply ?? "").Trim().PadLeft(2, '0'), OriginalDocNumber = Text(r.OriginalDocNumber),
        Export = PortalFiles.IsExport(r.SupplyType) ? r.Export : null,
    };

    private static PrepareEWayBillRequest Clean(PrepareEWayBillRequest r) => r with
    {
        DocNumber = (r.DocNumber ?? "").Trim(), DocType = Upper(r.DocType), From = Clean(r.From), To = Clean(r.To), Items = Clean(r.Items),
        SubSupplyDescription = Text(r.SubSupplyDescription), DispatchStateCode = Text(r.DispatchStateCode), ShipToStateCode = Text(r.ShipToStateCode),
        VehicleNumber = Text(r.VehicleNumber), TransporterId = Text(r.TransporterId)?.ToUpperInvariant(), TransporterName = Text(r.TransporterName),
        TransportDocNumber = Text(r.TransportDocNumber),
    };

    private static EInvoiceDto Map(EInvoiceRecord e) => new(
        e.Id, e.ClientId, e.Client?.Name ?? "", e.Client?.Code ?? "", e.InvoiceId, e.DocType, e.DocNumber, e.DocDate, e.FinancialYear,
        e.SupplierGstin, e.SupplierTradeName, e.RecipientGstin, e.RecipientLegalName, e.SupplyType,
        e.TotalTaxableValue, e.CgstAmount, e.SgstAmount, e.IgstAmount, e.CessAmount, e.TotalInvoiceValue,
        e.Irn, e.SignedQrCode, e.AckNo, e.AckDate, e.Status, e.CancelReason, e.CancelRemarks, e.CancelledAt, e.CreatedAt, e.Payload is not null);

    private EWayBillDto Map(EWayBillRecord e) => new(
        e.Id, e.ClientId, e.Client?.Name ?? "", e.Client?.Code ?? "", e.EInvoiceId, e.EwbNumber, e.EwbDate, e.ValidUntil, e.RemainingHours(Now),
        e.SupplyType, e.SubSupplyType, e.DocType, e.DocNumber, e.DocDate, e.FromGstin, e.FromTradeName, e.FromPincode, e.FromStateCode,
        e.ToGstin, e.ToTradeName, e.ToPincode, e.ToStateCode, e.TotalValue, e.HsnCode, e.DistanceKm, e.TransportMode, e.VehicleType,
        e.VehicleNumber, e.TransporterId, e.TransporterName,
        e.Status is EwbStatus.Active or EwbStatus.Extended && e.ValidUntil < Now ? EwbStatus.Expired : e.Status,
        e.CancelReason, e.CancelledAt, e.CreatedAt, e.Payload is not null);
}
