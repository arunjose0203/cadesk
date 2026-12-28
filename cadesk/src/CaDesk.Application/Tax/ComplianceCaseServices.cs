using System.Text.Json;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Documents;
using CaDesk.Domain.Tax;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.Tax;

public sealed record SaveUpdatedReturnRequest(Guid ClientId, UpdatedReturnInput Input);

public sealed record UpdatedReturnCaseDto(
    Guid Id, Guid ClientId, string ClientName, int AssessmentYearStart, DateOnly PlannedFilingDate, UpdatedReturnResult Result,
    UpdatedReturnInput Input, string Status, string? AcknowledgementNo, DateOnly? FiledOn, DateTime CreatedAt);

public sealed record SaveNpoAuditRequest(Guid ClientId, NpoAuditInput Input);

public sealed record NpoAuditAssessmentDto(
    Guid Id, Guid ClientId, string ClientName, int TaxYearStart, NpoAuditResult Result, NpoAuditInput Input,
    string Status, string? AcknowledgementNo, DateOnly? FiledOn, DateTime CreatedAt);

public sealed record UpdateCaseStatusRequest(string Status, string? AcknowledgementNo, DateOnly? FiledOn);

/// <summary>Updated returns (ITR-U): compute the liability, keep the case, track payment and filing.</summary>
public sealed class UpdatedReturnService(IAppDbContext db, ITenantContext tenant, IAuditRecorder audit, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public UpdatedReturnResult Calculate(UpdatedReturnInput input) => UpdatedReturnRules.Evaluate(input);

    public async Task<IReadOnlyList<UpdatedReturnCaseDto>> ListAsync(Guid? clientId, CancellationToken ct)
    {
        var q = db.UpdatedReturnCases.AsNoTracking();
        if (clientId is { } c) q = q.Where(x => x.ClientId == c);
        var rows = await q.OrderByDescending(x => x.CreatedAt).Take(500).ToListAsync(ct);
        var names = await ComplianceCaseHelpers.ClientNamesAsync(db, rows.Select(r => r.ClientId), ct);
        return rows.Select(r => ToDto(r, names)).ToList();
    }

    public async Task<UpdatedReturnCaseDto> SaveAsync(SaveUpdatedReturnRequest req, CancellationToken ct)
    {
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == req.ClientId, ct)
            ?? throw new RequestValidationException("clientId", "Client not found.");
        var result = UpdatedReturnRules.Evaluate(req.Input);
        var row = new UpdatedReturnCase
        {
            FirmId = tenant.FirmId,
            ClientId = req.ClientId,
            AssessmentYearStart = req.Input.AssessmentYearStart,
            PlannedFilingDate = req.Input.FilingDate,
            InputsJson = JsonSerializer.Serialize(req.Input, Json),
            Band = result.Band,
            AdditionalTaxRate = result.AdditionalTaxRate + result.ReassessmentSurchargeRate,
            AggregateTaxAndInterest = result.AggregateTaxAndInterest,
            AdditionalIncomeTax = result.AdditionalIncomeTax,
            TotalPayable = result.TotalPayable,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.UpdatedReturnCases.Add(row);
        await audit.RecordAsync("updated_return_case", row.Id.ToString(), "create", null,
            new { row.ClientId, row.AssessmentYearStart, row.TotalPayable, result.CanFile }, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(row, new Dictionary<Guid, string> { [client.Id] = client.Name });
    }

    public async Task<UpdatedReturnCaseDto> UpdateStatusAsync(Guid id, UpdateCaseStatusRequest req, CancellationToken ct)
    {
        var row = await db.UpdatedReturnCases.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new KeyNotFoundException("Updated return not found.");
        ComplianceCaseHelpers.ApplyStatus(req, out var status, out var ack);
        var old = new { row.Status, row.AcknowledgementNo };
        row.Status = status;
        row.AcknowledgementNo = ack ?? row.AcknowledgementNo;
        row.FiledOn = status == ComplianceCaseStatus.Filed ? req.FiledOn ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) : row.FiledOn;
        row.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await audit.RecordAsync("updated_return_case", row.Id.ToString(), CaDesk.Domain.Audit.AuditAction.Update, old, new { row.Status, row.AcknowledgementNo }, ct);
        await db.SaveChangesAsync(ct);
        var names = await ComplianceCaseHelpers.ClientNamesAsync(db, [row.ClientId], ct);
        return ToDto(row, names);
    }

    private static UpdatedReturnCaseDto ToDto(UpdatedReturnCase r, IReadOnlyDictionary<Guid, string> names)
    {
        var input = JsonSerializer.Deserialize<UpdatedReturnInput>(r.InputsJson, Json)!;
        return new(r.Id, r.ClientId, names.GetValueOrDefault(r.ClientId, "Client"), r.AssessmentYearStart, r.PlannedFilingDate,
            UpdatedReturnRules.Evaluate(input), input, r.Status, r.AcknowledgementNo, r.FiledOn, r.CreatedAt);
    }
}

/// <summary>Trust / NPO audit planning: which report (10B, 10BB or 112), when it is due, and when it was uploaded.</summary>
public sealed class NpoAuditService(IAppDbContext db, ITenantContext tenant, IAuditRecorder audit, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public NpoAuditResult Evaluate(NpoAuditInput input) => NpoAuditRules.Evaluate(input);

    public async Task<IReadOnlyList<NpoAuditAssessmentDto>> ListAsync(Guid? clientId, CancellationToken ct)
    {
        var q = db.NpoAuditAssessments.AsNoTracking();
        if (clientId is { } c) q = q.Where(x => x.ClientId == c);
        var rows = await q.OrderBy(x => x.DueDate).Take(500).ToListAsync(ct);
        var names = await ComplianceCaseHelpers.ClientNamesAsync(db, rows.Select(r => r.ClientId), ct);
        return rows.Select(r => ToDto(r, names)).ToList();
    }

    public async Task<NpoAuditAssessmentDto> SaveAsync(SaveNpoAuditRequest req, CancellationToken ct)
    {
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == req.ClientId, ct)
            ?? throw new RequestValidationException("clientId", "Client not found.");
        var result = NpoAuditRules.Evaluate(req.Input);
        var row = new NpoAuditAssessment
        {
            FirmId = tenant.FirmId,
            ClientId = req.ClientId,
            TaxYearStart = req.Input.TaxYearStart,
            InputsJson = JsonSerializer.Serialize(req.Input, Json),
            AuditRequired = result.AuditRequired,
            Form = result.Form,
            Size = result.Size,
            DueDate = result.DueDate,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.NpoAuditAssessments.Add(row);
        await audit.RecordAsync("npo_audit_assessment", row.Id.ToString(), "create", null, new { row.ClientId, row.TaxYearStart, row.Form }, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(row, new Dictionary<Guid, string> { [client.Id] = client.Name });
    }

    public async Task<NpoAuditAssessmentDto> UpdateStatusAsync(Guid id, UpdateCaseStatusRequest req, CancellationToken ct)
    {
        var row = await db.NpoAuditAssessments.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new KeyNotFoundException("Audit assessment not found.");
        ComplianceCaseHelpers.ApplyStatus(req, out var status, out var ack);
        var old = new { row.Status, row.AcknowledgementNo };
        row.Status = status;
        row.AcknowledgementNo = ack ?? row.AcknowledgementNo;
        row.FiledOn = status == ComplianceCaseStatus.Filed ? req.FiledOn ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) : row.FiledOn;
        row.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await audit.RecordAsync("npo_audit_assessment", row.Id.ToString(), CaDesk.Domain.Audit.AuditAction.Update, old, new { row.Status, row.AcknowledgementNo }, ct);
        await db.SaveChangesAsync(ct);
        var names = await ComplianceCaseHelpers.ClientNamesAsync(db, [row.ClientId], ct);
        return ToDto(row, names);
    }

    private static NpoAuditAssessmentDto ToDto(NpoAuditAssessment r, IReadOnlyDictionary<Guid, string> names)
    {
        var input = JsonSerializer.Deserialize<NpoAuditInput>(r.InputsJson, Json)!;
        return new(r.Id, r.ClientId, names.GetValueOrDefault(r.ClientId, "Client"), r.TaxYearStart, NpoAuditRules.Evaluate(input), input,
            r.Status, r.AcknowledgementNo, r.FiledOn, r.CreatedAt);
    }
}

internal static class ComplianceCaseHelpers
{
    public static async Task<Dictionary<Guid, string>> ClientNamesAsync(IAppDbContext db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var set = ids.Distinct().ToList();
        return await db.Clients.AsNoTracking().Where(c => set.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    public static void ApplyStatus(UpdateCaseStatusRequest req, out string status, out string? ack)
    {
        status = (req.Status ?? "").Trim().ToLowerInvariant();
        if (!ComplianceCaseStatus.All.Contains(status))
            throw new RequestValidationException("status", "Status must be draft, tax_paid or filed.");
        ack = string.IsNullOrWhiteSpace(req.AcknowledgementNo) ? null : req.AcknowledgementNo.Trim()[..Math.Min(req.AcknowledgementNo.Trim().Length, 60)];
        if (status == ComplianceCaseStatus.Filed && ack is null)
            throw new RequestValidationException("acknowledgementNo", "Enter the acknowledgement number from the e-filing portal.");
    }
}
