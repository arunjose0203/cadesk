using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CaDesk.Application.Abstractions;
using CaDesk.Domain.BankFeeds;
using CaDesk.Domain.ConnectedBanking;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.ConnectedBanking;

/// <summary>
/// Payments prepared by one person, approved by another, and paid by the bank from an uploaded file.
/// CaDesk is not connected to any bank: nothing here moves money, and a payment counts as made only
/// when the bank's UTR is recorded.
/// </summary>
public sealed partial class ConnectedBankingService(
    IAppDbContext db,
    ITenantContext tenant,
    TimeProvider clock
)
{
    [GeneratedRegex("^[A-Z0-9]{8,22}$")] private static partial Regex UtrPattern();
    private DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    public Task<PayoutBatchDto> CreatePayoutBatchAsync(CreatePayoutBatchRequest req, Guid makerUserId, CancellationToken ct = default) =>
        CreateBatchAsync(req, makerUserId, challanMandate: false, ct);

    private async Task<PayoutBatchDto> CreateBatchAsync(CreatePayoutBatchRequest req, Guid makerUserId, bool challanMandate, CancellationToken ct)
    {
        if (req.Items == null || req.Items.Count == 0)
        {
            throw new ArgumentException("Payout batch must include at least one disbursement item.");
        }

        var acc = await db.BankAccounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.FirmId == tenant.FirmId && a.Id == req.BankAccountId, ct);

        if (acc is null)
        {
            throw new ArgumentException("Selected debit bank account not found.");
        }

        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.FirmId == tenant.FirmId && u.Id == makerUserId, ct);

        int count = await db.PayoutBatches.CountAsync(b => b.FirmId == tenant.FirmId, ct);
        string batchNum = $"PAY-{NowUtc.Year}-{(count + 1):D4}";

        decimal total = 0m;
        var items = new List<PayoutItem>();

        foreach (var item in req.Items)
        {
            if (item.Amount <= 0)
            {
                throw new ArgumentException($"Invalid payout amount: ₹{item.Amount:N2}. Amount must be positive.");
            }

            if (item.Amount != Math.Round(item.Amount, 2))
            {
                throw new ArgumentException("Enter amounts in rupees and paise, with at most 2 decimals.");
            }

            if (!PayoutItemType.All.Contains(item.PayoutType))
            {
                throw new ArgumentException("Choose what each payment is for.");
            }

            if (!BankingValidation.IsValidIfsc(item.BeneficiaryIfsc))
            {
                throw new ArgumentException($"Invalid beneficiary IFSC Code '{item.BeneficiaryIfsc}'. Must follow Indian IFSC format (e.g. HDFC0000123).");
            }

            if (string.IsNullOrWhiteSpace(item.BeneficiaryName) || BankText(item.BeneficiaryName, 60).Length == 0)
            {
                throw new ArgumentException("Enter the beneficiary's name.");
            }

            if (!challanMandate && !BankingValidation.IsValidAccountNumber(item.BeneficiaryAccountNumber))
            {
                throw new ArgumentException($"Invalid account number '{item.BeneficiaryAccountNumber}'. Must be 9 to 18 digits.");
            }

            if (!PayoutPaymentMode.ValidatePaymentMode(item.PaymentMode, item.Amount, out var modeErr))
            {
                throw new ArgumentException(modeErr);
            }

            total += item.Amount;
            items.Add(new PayoutItem
            {
                FirmId = tenant.FirmId,
                PayoutType = item.PayoutType,
                BeneficiaryName = item.BeneficiaryName.Trim(),
                BeneficiaryAccountNumber = item.BeneficiaryAccountNumber.Trim(),
                BeneficiaryIfsc = item.BeneficiaryIfsc.Trim().ToUpperInvariant(),
                BeneficiaryPan = item.BeneficiaryPan?.Trim().ToUpperInvariant(),
                Amount = item.Amount,
                PaymentMode = item.PaymentMode,
                Narration = item.Narration.Trim(),
                InvoiceOrChallanRef = item.InvoiceOrChallanRef?.Trim(),
                Status = PayoutItemStatus.Pending,
                LineOrder = items.Count
            });
        }

        var batch = new PayoutBatch
        {
            FirmId = tenant.FirmId,
            BatchNumber = batchNum,
            BankAccountId = acc.Id,
            ClientId = acc.ClientId,
            Title = string.IsNullOrWhiteSpace(req.Title) ? $"Disbursement Batch #{batchNum}" : req.Title.Trim(),
            TotalAmount = total,
            TotalCount = items.Count,
            Status = PayoutBatchStatus.Draft,
            CreatedByUserId = makerUserId,
            MakerRemarks = req.MakerRemarks?.Trim(),
            ScheduledExecutionDate = req.ScheduledExecutionDate,
            Items = items
        };

        db.PayoutBatches.Add(batch);
        await db.SaveChangesAsync(ct);

        var client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.FirmId == tenant.FirmId && c.Id == acc.ClientId, ct);

        return MapBatchToDto(batch, acc.BankName, acc.AccountNumber, client?.Name ?? "Client", user?.Name ?? "Maker Staff");
    }

    public async Task<bool> SubmitBatchForApprovalAsync(Guid batchId, Guid makerUserId, CancellationToken ct = default)
    {
        var batch = await db.PayoutBatches
            .FirstOrDefaultAsync(b => b.FirmId == tenant.FirmId && b.Id == batchId, ct);

        if (batch is null) return false;
        if (batch.Status != PayoutBatchStatus.Draft)
        {
            throw new InvalidOperationException(batch.Status == PayoutBatchStatus.Rejected
                ? "A rejected batch cannot be sent again. Prepare a new one with the correction."
                : "This batch has already been sent for approval.");
        }

        batch.Status = PayoutBatchStatus.PendingApproval;
        batch.UpdatedAt = NowUtc;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<PayoutBatchDto> AuthorizePayoutBatchAsync(Guid batchId, Guid partnerUserId, string authMethod, CancellationToken ct = default)
    {
        var batch = await db.PayoutBatches
            .Include(b => b.Items)
            .FirstOrDefaultAsync(b => b.FirmId == tenant.FirmId && b.Id == batchId, ct);

        if (batch is null)
        {
            throw new ArgumentException("Payout batch not found.");
        }

        if (batch.Status != PayoutBatchStatus.PendingApproval)
        {
            throw new InvalidOperationException($"Batch must be in 'PendingApproval' status to authorize. Current status: '{batch.Status}'.");
        }

        var acc = await db.BankAccounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.FirmId == tenant.FirmId && a.Id == batch.BankAccountId, ct);

        if (acc is null)
        {
            throw new InvalidOperationException("Associated debit bank account not found.");
        }

        // Maker-checker separation of duties (Four-Eyes Principle)
        if (batch.CreatedByUserId == partnerUserId)
        {
            throw new InvalidOperationException("The creator of a payout batch cannot approve it. Four-eyes principle mandates independent partner approval.");
        }

        var partner = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.FirmId == tenant.FirmId && u.Id == partnerUserId, ct);

        var maker = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.FirmId == tenant.FirmId && u.Id == batch.CreatedByUserId, ct);

        var client = await db.Clients.AsNoTracking()
            .FirstOrDefaultAsync(c => c.FirmId == tenant.FirmId && c.Id == batch.ClientId, ct);

        // Approval only. The bank pays from the file, and its result is recorded afterwards.
        batch.Status = PayoutBatchStatus.Authorized;
        batch.AuthorizedByUserId = partnerUserId;
        batch.AuthorizedAt = NowUtc;
        batch.AuthMethod = authMethod;
        batch.RejectionReason = null;
        foreach (var item in batch.Items)
        {
            item.Status = PayoutItemStatus.Authorized;
            item.UpdatedAt = NowUtc;
        }

        await db.SaveChangesAsync(ct);

        return MapBatchToDto(batch, acc.BankName, acc.AccountNumber, client?.Name ?? "Client", maker?.Name ?? "Staff", partner?.Name);
    }

    /// <summary>The CSV to upload to the bank's bulk payment screen. Making it marks the batch as sent to the bank.</summary>
    public async Task<BankFileDto> BuildBankFileAsync(Guid batchId, CancellationToken ct = default)
    {
        var batch = await BatchAsync(batchId, ct);
        if (batch.Status is not (PayoutBatchStatus.Authorized or PayoutBatchStatus.Processing))
            throw new BusinessRuleException("Only an approved batch can be sent to the bank.");
        var acc = await db.BankAccounts.AsNoTracking().FirstAsync(a => a.FirmId == tenant.FirmId && a.Id == batch.BankAccountId, ct);

        var today = DateOnly.FromDateTime(NowUtc.AddHours(5.5));
        var valueDate = batch.ScheduledExecutionDate is { } d && d > today ? d : today;
        var csv = new StringBuilder("Payment Mode,Debit Account Number,Beneficiary Name,Beneficiary Account Number,Beneficiary IFSC,Amount,Value Date,Narration,Customer Reference\r\n");
        foreach (var i in batch.Items.OrderBy(i => i.LineOrder).ThenBy(i => i.CreatedAt).ThenBy(i => i.Id))
        {
            csv.AppendJoin(',', i.PaymentMode, BankText(acc.AccountNumber, 30), BankText(i.BeneficiaryName, 60), i.BeneficiaryAccountNumber, i.BeneficiaryIfsc,
                i.Amount.ToString("0.00", CultureInfo.InvariantCulture), valueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                BankText(i.Narration, 30), BankText(i.InvoiceOrChallanRef ?? batch.BatchNumber, 30)).Append("\r\n");
        }
        if (batch.Status == PayoutBatchStatus.Authorized)
        {
            batch.Status = PayoutBatchStatus.Processing;
            batch.UpdatedAt = NowUtc;
            await db.SaveChangesAsync(ct);
        }
        return new BankFileDto($"{batch.BatchNumber}_bank-upload.csv", csv.ToString(), batch.Items.Count);
    }

    /// <summary>Records what the bank reported. A payment is Paid only with its UTR.</summary>
    public async Task<PayoutBatchDto> RecordResultsAsync(Guid batchId, RecordPayoutResultsRequest req, CancellationToken ct = default)
    {
        var batch = await BatchAsync(batchId, ct);
        if (batch.Status != PayoutBatchStatus.Processing) throw new BusinessRuleException("Record results after the bank file has been made.");
        if (req.Results is not { Count: > 0 }) throw new ArgumentException("Enter the result of at least one payment.");
        foreach (var r in req.Results)
        {
            var item = batch.Items.FirstOrDefault(i => i.Id == r.ItemId) ?? throw new ArgumentException("A payment in this list is not part of the batch.");
            if (item.Status is PayoutItemStatus.Paid) throw new BusinessRuleException($"{item.BeneficiaryName} is already recorded as paid.");
            if (r.Paid)
            {
                var utr = Regex.Replace(r.UtrNumber ?? "", @"\s", "").ToUpperInvariant();
                if (!UtrPattern().IsMatch(utr)) throw new ArgumentException($"Enter the bank's UTR for {item.BeneficiaryName}: 8 to 22 letters and digits.");
                item.Status = PayoutItemStatus.Paid;
                item.UtrNumber = utr;
                item.FailureReason = null;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(r.FailureReason)) throw new ArgumentException($"Enter why the payment to {item.BeneficiaryName} failed.");
                item.Status = PayoutItemStatus.Failed;
                item.UtrNumber = null;
                item.FailureReason = r.FailureReason.Trim();
            }
            item.UpdatedAt = NowUtc;
        }
        if (batch.Items.All(i => i.Status is PayoutItemStatus.Paid or PayoutItemStatus.Failed))
        {
            batch.Status = batch.Items.Any(i => i.Status == PayoutItemStatus.Paid) ? PayoutBatchStatus.Completed : PayoutBatchStatus.Failed;
            batch.ExecutedAt = NowUtc;
        }
        batch.UpdatedAt = NowUtc;
        await db.SaveChangesAsync(ct);
        return (await GetPayoutBatchesAsync(batch.ClientId, null, ct)).First(b => b.Id == batch.Id);
    }

    private async Task<PayoutBatch> BatchAsync(Guid id, CancellationToken ct) =>
        await db.PayoutBatches.Include(b => b.Items).FirstOrDefaultAsync(b => b.FirmId == tenant.FirmId && b.Id == id, ct)
        ?? throw new KeyNotFoundException("Payout batch not found.");

    /// <summary>Banks accept only plain characters; this also stops a name being read as a spreadsheet formula.</summary>
    public static string BankText(string value, int max)
    {
        var s = Regex.Replace(Regex.Replace(value, "[^A-Za-z0-9 ./()&-]", " "), " +", " ").TrimStart(' ', '-', '.', '/', '&', '(', ')').TrimEnd();
        return s.Length <= max ? s : s[..max].TrimEnd();
    }

    public async Task<bool> RejectPayoutBatchAsync(Guid batchId, Guid partnerUserId, RejectPayoutBatchRequest req, CancellationToken ct = default)
    {
        var batch = await db.PayoutBatches
            .FirstOrDefaultAsync(b => b.FirmId == tenant.FirmId && b.Id == batchId, ct);

        if (batch is null) return false;
        if (batch.Status != PayoutBatchStatus.PendingApproval)
        {
            throw new InvalidOperationException("Only batches in 'PendingApproval' status can be rejected.");
        }

        batch.Status = PayoutBatchStatus.Rejected;
        batch.AuthorizedByUserId = partnerUserId;
        batch.RejectionReason = req.Reason.Trim();
        batch.UpdatedAt = NowUtc;

        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<PayoutBatchDto> CreateTaxChallanPayoutAsync(CreateTaxChallanPayoutRequest req, Guid makerUserId, CancellationToken ct = default)
    {
        var problems = new List<string>();
        if (req.PayoutType is not (PayoutItemType.AdvanceTaxChallan or PayoutItemType.TdsChallan or PayoutItemType.GstChallan)) problems.Add("Choose the tax being paid.");
        if (!Regex.IsMatch(req.ChallanReference?.Trim() ?? "", "^[0-9A-Za-z]{14,20}$")) problems.Add("Enter the challan reference (CRN or CPIN) from the portal: 14 to 20 letters and digits.");
        if (string.IsNullOrWhiteSpace(req.TaxpayerId)) problems.Add("Enter the PAN, TAN or GSTIN on the challan.");
        if (string.IsNullOrWhiteSpace(req.BeneficiaryName)) problems.Add("Enter the beneficiary name from the mandate form.");
        if (!Regex.IsMatch(req.BeneficiaryAccountNumber?.Trim() ?? "", "^[0-9A-Za-z]{9,20}$")) problems.Add("Enter the beneficiary account number from the mandate form.");
        if (req.PaymentMode is not (PayoutPaymentMode.Neft or PayoutPaymentMode.Rtgs)) problems.Add("A challan mandate can be paid only by NEFT or RTGS.");
        if (req.ValidTill < DateOnly.FromDateTime(NowUtc.AddHours(5.5))) problems.Add("This challan has expired. Create a new one on the portal.");
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems));

        var reference = req.ChallanReference!.Trim().ToUpperInvariant();
        if (await db.PayoutItems.AnyAsync(i => i.FirmId == tenant.FirmId && i.InvoiceOrChallanRef == reference
            && i.Status != PayoutItemStatus.Failed && i.Batch!.Status != PayoutBatchStatus.Rejected, ct))
            throw new BusinessRuleException("A payment for this challan has already been prepared.");

        var tax = req.PayoutType switch { PayoutItemType.GstChallan => "GST", PayoutItemType.TdsChallan => "TDS", _ => "Income tax" };
        var id = req.TaxpayerId.Trim().ToUpperInvariant();
        return await CreateBatchAsync(new CreatePayoutBatchRequest(
            BankAccountId: req.BankAccountId,
            Title: $"{tax} challan {reference} ({id})",
            MakerRemarks: $"Pay before the challan expires on {req.ValidTill:dd MMM yyyy}.",
            ScheduledExecutionDate: null,
            Items:
            [
                new CreatePayoutItemInput(req.PayoutType, req.BeneficiaryName, req.BeneficiaryAccountNumber!, req.BeneficiaryIfsc, id,
                    req.Amount, req.PaymentMode, $"{tax} {reference}", reference)
            ]), makerUserId, challanMandate: true, ct);
    }

    public async Task<IReadOnlyList<PayoutBatchDto>> GetPayoutBatchesAsync(Guid? clientId = null, string? status = null, CancellationToken ct = default)
    {
        var query = db.PayoutBatches.AsNoTracking()
            .Include(b => b.Items)
            .Where(b => b.FirmId == tenant.FirmId);

        if (clientId.HasValue && clientId.Value != Guid.Empty)
        {
            query = query.Where(b => b.ClientId == clientId.Value);
        }

        if (!string.IsNullOrWhiteSpace(status) && status != "All")
        {
            query = query.Where(b => b.Status == status);
        }

        var batches = await query.OrderByDescending(b => b.CreatedAt).ToListAsync(ct);

        var accIds = batches.Select(b => b.BankAccountId).Distinct().ToList();
        var clientIds = batches.Select(b => b.ClientId).Distinct().ToList();
        var userIds = batches.Select(b => b.CreatedByUserId).Concat(batches.Where(b => b.AuthorizedByUserId.HasValue).Select(b => b.AuthorizedByUserId!.Value)).Distinct().ToList();

        var accounts = await db.BankAccounts.AsNoTracking()
            .Where(a => a.FirmId == tenant.FirmId && accIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var clients = await db.Clients.AsNoTracking()
            .Where(c => c.FirmId == tenant.FirmId && clientIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var users = await db.Users.AsNoTracking()
            .Where(u => u.FirmId == tenant.FirmId && userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        return batches.Select(b =>
        {
            var acc = accounts.GetValueOrDefault(b.BankAccountId);
            string clientName = clients.GetValueOrDefault(b.ClientId, "Client");
            string makerName = users.GetValueOrDefault(b.CreatedByUserId, "Staff");
            string? checkerName = b.AuthorizedByUserId.HasValue ? users.GetValueOrDefault(b.AuthorizedByUserId.Value) : null;

            return MapBatchToDto(b, acc?.BankName ?? "Bank", acc?.AccountNumber ?? "****", clientName, makerName, checkerName);
        }).ToList();
    }

    private static PayoutBatchDto MapBatchToDto(PayoutBatch b, string bankName, string accNum, string clientName, string makerName, string? checkerName = null)
    {
        var items = b.Items
            .OrderBy(i => i.LineOrder)
            .ThenBy(i => i.CreatedAt)
            .ThenBy(i => i.Id)
            .Select(i => new PayoutItemDto(
            i.Id,
            i.BatchId,
            i.PayoutType,
            i.BeneficiaryName,
            i.BeneficiaryAccountNumber,
            i.BeneficiaryIfsc,
            i.BeneficiaryPan,
            i.Amount,
            i.PaymentMode,
            i.Narration,
            i.InvoiceOrChallanRef,
            i.Status,
            i.UtrNumber,
            i.FailureReason
        )).ToList();

        return new PayoutBatchDto(
            Id: b.Id,
            BatchNumber: b.BatchNumber,
            BankAccountId: b.BankAccountId,
            BankName: bankName,
            AccountNumber: accNum,
            ClientId: b.ClientId,
            ClientName: clientName,
            Title: b.Title,
            TotalAmount: b.TotalAmount,
            TotalCount: b.TotalCount,
            Status: b.Status,
            CreatedByUserId: b.CreatedByUserId,
            MakerName: makerName,
            MakerRemarks: b.MakerRemarks,
            AuthorizedByUserId: b.AuthorizedByUserId,
            CheckerName: checkerName,
            AuthorizedAt: b.AuthorizedAt,
            AuthMethod: b.AuthMethod,
            AuthReference: b.AuthReference,
            RejectionReason: b.RejectionReason,
            CreatedAt: b.CreatedAt,
            Items: items
        );
    }
}
