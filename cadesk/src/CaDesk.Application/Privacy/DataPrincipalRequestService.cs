using CaDesk.Application.Abstractions;
using CaDesk.Application.Documents;
using CaDesk.Domain.Privacy;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.Privacy;

public sealed record CreateDataRequestInput(
    string Kind, string RequesterName, string? RequesterEmail, string? RequesterPhone, string Details, Guid? ClientId);

public sealed record PortalDataRequestInput(string Kind, string Details);

public sealed record UpdateDataRequestInput(string Status, string? Resolution);

public sealed record DataRequestDto(
    Guid Id, string Kind, string Status, string Source, Guid? ClientId, string RequesterName, string? RequesterEmail,
    string? RequesterPhone, string Details, string? Resolution, DateTime DueAt, DateTime? CompletedAt, DateTime CreatedAt,
    bool Overdue);

/// <summary>
/// Sprint 77.2: the firm's queue of DPDP rights requests (access, correction, erasure, nomination, grievance).
/// Each request gets a due date; closing one needs a written resolution; every step goes to the audit log.
/// </summary>
public sealed class DataPrincipalRequestService(IAppDbContext db, ITenantContext tenant, IAuditRecorder audit, TimeProvider clock)
{
    /// <summary>Days the firm has to answer. The DPDP Rules allow up to 90 for grievances; 30 keeps firms well inside.</summary>
    public const int ResponseDays = 30;
    public const int MaxDetails = 4000;

    public async Task<IReadOnlyList<DataRequestDto>> ListAsync(string? status, CancellationToken ct)
    {
        var q = db.DataPrincipalRequests.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(r => r.Status == status);
        var rows = await q.OrderBy(r => r.Status == DataRequestStatuses.Completed || r.Status == DataRequestStatuses.Rejected)
            .ThenBy(r => r.DueAt).Take(500).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        return rows.Select(r => ToDto(r, now)).ToList();
    }

    public async Task<IReadOnlyList<DataRequestDto>> ListForClientAsync(Guid clientId, CancellationToken ct)
    {
        var rows = await db.DataPrincipalRequests.AsNoTracking()
            .Where(r => r.ClientId == clientId).OrderByDescending(r => r.CreatedAt).Take(100).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        return rows.Select(r => ToDto(r, now)).ToList();
    }

    /// <summary>A firm user records a request received by email, phone or letter.</summary>
    public async Task<DataRequestDto> CreateByStaffAsync(CreateDataRequestInput input, CancellationToken ct)
    {
        var name = Clip(input.RequesterName, 200);
        if (string.IsNullOrWhiteSpace(name)) throw new RequestValidationException("requesterName", "Who is asking?");
        if (input.ClientId is { } cid && !await db.Clients.AnyAsync(c => c.Id == cid, ct))
            throw new RequestValidationException("clientId", "Client not found.");
        var row = New(input.Kind, input.Details, DataRequestSources.Staff);
        row.ClientId = input.ClientId;
        row.RequesterName = name;
        row.RequesterEmail = Clip(input.RequesterEmail, 320);
        row.RequesterPhone = Clip(input.RequesterPhone, 30);
        return await SaveNewAsync(row, ct);
    }

    /// <summary>A client files a request from the client portal.</summary>
    public async Task<DataRequestDto> CreateFromPortalAsync(Guid clientId, Guid portalUserId, string name, string? email,
        PortalDataRequestInput input, CancellationToken ct)
    {
        var row = New(input.Kind, input.Details, DataRequestSources.Portal);
        row.ClientId = clientId;
        row.PortalUserId = portalUserId;
        row.RequesterName = Clip(name, 200) ?? "Client contact";
        row.RequesterEmail = Clip(email, 320);
        return await SaveNewAsync(row, ct);
    }

    public async Task<DataRequestDto> UpdateAsync(Guid id, UpdateDataRequestInput input, CancellationToken ct)
    {
        var row = await db.DataPrincipalRequests.FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new KeyNotFoundException("Request not found.");
        var status = (input.Status ?? "").Trim().ToLowerInvariant();
        if (!DataRequestStatuses.All.Contains(status))
            throw new RequestValidationException("status", "Status must be open, in_progress, completed or rejected.");
        if (DataRequestStatuses.IsClosed(row.Status))
            throw new BusinessRuleException("This request is already closed.");
        var resolution = Clip(input.Resolution, MaxDetails);
        if (DataRequestStatuses.IsClosed(status) && string.IsNullOrWhiteSpace(resolution))
            throw new RequestValidationException("resolution", "Write what was done (or why it was refused) before closing the request.");

        var old = new { row.Status, row.Resolution };
        var now = clock.GetUtcNow().UtcDateTime;
        row.Status = status;
        row.Resolution = resolution ?? row.Resolution;
        row.UpdatedAt = now;
        row.HandledBy = tenant.UserId;
        if (DataRequestStatuses.IsClosed(status)) row.CompletedAt = now;
        await audit.RecordAsync("data_principal_request", row.Id.ToString(), "update", old, new { row.Status, row.Resolution }, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(row, now);
    }

    private DataPrincipalRequest New(string kind, string details, string source)
    {
        var k = (kind ?? "").Trim().ToLowerInvariant();
        if (!DataRequestKinds.All.Contains(k))
            throw new RequestValidationException("kind", "Kind must be access, correction, erasure, nomination or grievance.");
        var d = Clip(details, MaxDetails);
        if (string.IsNullOrWhiteSpace(d)) throw new RequestValidationException("details", "Describe the request.");
        var now = clock.GetUtcNow().UtcDateTime;
        return new DataPrincipalRequest
        {
            FirmId = tenant.FirmId,
            Kind = k,
            Details = d,
            Source = source,
            Status = DataRequestStatuses.Open,
            CreatedAt = now,
            DueAt = now.AddDays(ResponseDays),
        };
    }

    private async Task<DataRequestDto> SaveNewAsync(DataPrincipalRequest row, CancellationToken ct)
    {
        db.DataPrincipalRequests.Add(row);
        await audit.RecordAsync("data_principal_request", row.Id.ToString(), "create", null,
            new { row.Kind, row.Source, row.ClientId, row.DueAt }, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(row, clock.GetUtcNow().UtcDateTime);
    }

    private static DataRequestDto ToDto(DataPrincipalRequest r, DateTime now) => new(
        r.Id, r.Kind, r.Status, r.Source, r.ClientId, r.RequesterName, r.RequesterEmail, r.RequesterPhone, r.Details,
        r.Resolution, r.DueAt, r.CompletedAt, r.CreatedAt, !DataRequestStatuses.IsClosed(r.Status) && r.DueAt < now);

    private static string? Clip(string? s, int max)
    {
        if (s is null) return null;
        var t = s.Trim();
        return t.Length == 0 ? null : t[..Math.Min(t.Length, max)];
    }
}
