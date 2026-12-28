using System.Globalization;
using System.Text;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Documents;
using CaDesk.Domain.Tds;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.Tds;

public sealed record NilTdsDeclarationRequest(
    Guid ClientId,
    int TaxYearStart,
    string DeclarantName,
    string? DeclarantPan,
    string DeclarantStatus,
    bool IsResident,
    DateOnly? DateOfBirth,
    decimal EstimatedTotalIncome,
    decimal EstimatedTax,
    decimal IncomeCovered,
    string? IncomeNature,
    DateOnly ReceivedOn,
    decimal? BasicExemptionLimit = null);

public sealed record NilTdsDeclarationDto(
    Guid Id, Guid ClientId, string ClientName, string? PayerTan, int TaxYearStart, string Form, string Uin,
    string DeclarantName, string DeclarantPan, string DeclarantStatus, DateOnly? DateOfBirth, decimal EstimatedTotalIncome,
    decimal IncomeCovered, string? IncomeNature, DateOnly ReceivedOn, DateOnly StatementDueDate, DateOnly? ReportedOn,
    string Status, bool Overdue, IReadOnlyList<string> Warnings);

public sealed record NilTdsStatementDue(Guid ClientId, string ClientName, string Form, DateOnly DueDate, int Declarations, bool Overdue);

/// <summary>
/// The payer's register of nil-TDS declarations (Form 121; 15G/15H before tax year 2026-27): checks eligibility,
/// allots the UIN, tracks the statement due date and produces the statement file.
/// </summary>
public sealed class NilTdsDeclarationService(IAppDbContext db, ITenantContext tenant, IAuditRecorder audit, TimeProvider clock)
{
    /// <summary>Eligibility only, nothing saved: for checking a declaration before accepting it.</summary>
    public NilTdsDeclarationAssessment Check(NilTdsDeclarationRequest r) => NilTdsDeclarationRules.Assess(ToInput(r));

    public async Task<IReadOnlyList<NilTdsDeclarationDto>> ListAsync(Guid? clientId, int? taxYearStart, CancellationToken ct)
    {
        var q = db.NilTdsDeclarations.AsNoTracking();
        if (clientId is { } c) q = q.Where(d => d.ClientId == c);
        if (taxYearStart is { } y) q = q.Where(d => d.TaxYearStart == y);
        var rows = await q.OrderByDescending(d => d.ReceivedOn).ThenByDescending(d => d.SequenceNo).Take(1000).ToListAsync(ct);
        var names = await ClientNamesAsync(rows.Select(r => r.ClientId), ct);
        var today = Today();
        return rows.Select(r => ToDto(r, names, today)).ToList();
    }

    /// <summary>Records an eligible declaration and allots the next UIN in the payer's series for the year.</summary>
    public async Task<NilTdsDeclarationDto> CreateAsync(NilTdsDeclarationRequest r, CancellationToken ct)
    {
        var name = (r.DeclarantName ?? "").Trim();
        if (name.Length is 0 or > 200) throw new RequestValidationException("declarantName", "Declarant name is required.");
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == r.ClientId, ct)
            ?? throw new RequestValidationException("clientId", "Payer client not found.");

        var assessment = NilTdsDeclarationRules.Assess(ToInput(r));
        if (!assessment.Eligible)
            throw new RequestValidationException(new Dictionary<string, string[]> { ["declaration"] = assessment.Errors.ToArray() });

        client.TaxIds.TryGetValue("TAN", out var tan);
        tan = string.IsNullOrWhiteSpace(tan) ? null : tan.Trim().ToUpperInvariant();

        var last = await db.NilTdsDeclarations
            .Where(d => d.ClientId == r.ClientId && d.TaxYearStart == r.TaxYearStart && d.Form == assessment.Form)
            .MaxAsync(d => (int?)d.SequenceNo, ct) ?? 0;
        var seq = last + 1;

        var row = new NilTdsDeclaration
        {
            FirmId = tenant.FirmId,
            ClientId = r.ClientId,
            PayerTan = tan,
            TaxYearStart = r.TaxYearStart,
            Form = assessment.Form,
            SequenceNo = seq,
            Uin = NilTdsDeclarationRules.Uin(assessment.Form, seq, r.TaxYearStart, tan),
            DeclarantName = name,
            DeclarantPan = r.DeclarantPan!.Trim().ToUpperInvariant(),
            DeclarantStatus = r.DeclarantStatus,
            DateOfBirth = r.DateOfBirth,
            IsResident = r.IsResident,
            EstimatedTotalIncome = r.EstimatedTotalIncome,
            EstimatedTax = r.EstimatedTax,
            IncomeCovered = r.IncomeCovered,
            IncomeNature = string.IsNullOrWhiteSpace(r.IncomeNature) ? null : r.IncomeNature.Trim()[..Math.Min(r.IncomeNature.Trim().Length, 200)],
            ReceivedOn = r.ReceivedOn,
            StatementDueDate = NilTdsDeclarationRules.StatementDueDate(assessment.Form, r.ReceivedOn),
            Warnings = assessment.Warnings.Count == 0 ? null : string.Join("\n", assessment.Warnings),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        if (tan is null)
            row.Warnings = (row.Warnings is null ? "" : row.Warnings + "\n") + "The payer client has no TAN on file: add it before filing the statement.";

        db.NilTdsDeclarations.Add(row);
        await audit.RecordAsync("nil_tds_declaration", row.Id.ToString(), "create", null, new { row.Form, row.Uin, row.ClientId }, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(row, new Dictionary<Guid, string> { [client.Id] = client.Name }, Today());
    }

    public async Task<int> MarkReportedAsync(IReadOnlyList<Guid> ids, DateOnly reportedOn, CancellationToken ct)
    {
        var rows = await db.NilTdsDeclarations.Where(d => ids.Contains(d.Id) && d.Status == NilTdsDeclarationStatus.Received).ToListAsync(ct);
        foreach (var r in rows)
        {
            r.Status = NilTdsDeclarationStatus.Reported;
            r.ReportedOn = reportedOn;
            r.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        }
        if (rows.Count > 0)
            await audit.RecordAsync("nil_tds_declaration", null, CaDesk.Domain.Audit.AuditAction.Update, null, new { status = NilTdsDeclarationStatus.Reported, count = rows.Count, reportedOn }, ct);
        await db.SaveChangesAsync(ct);
        return rows.Count;
    }

    /// <summary>Statements still to file, grouped by payer, form and due date.</summary>
    public async Task<IReadOnlyList<NilTdsStatementDue>> PendingStatementsAsync(CancellationToken ct)
    {
        var groups = await db.NilTdsDeclarations.AsNoTracking()
            .Where(d => d.Status == NilTdsDeclarationStatus.Received)
            .GroupBy(d => new { d.ClientId, d.Form, d.StatementDueDate })
            .Select(g => new { g.Key.ClientId, g.Key.Form, g.Key.StatementDueDate, Count = g.Count() })
            .ToListAsync(ct);
        var names = await ClientNamesAsync(groups.Select(g => g.ClientId), ct);
        var today = Today();
        return groups.OrderBy(g => g.StatementDueDate)
            .Select(g => new NilTdsStatementDue(g.ClientId, names.GetValueOrDefault(g.ClientId, "Client"), g.Form, g.StatementDueDate, g.Count, g.StatementDueDate < today))
            .ToList();
    }

    /// <summary>
    /// CSV of the declarations for one payer and year, in UIN order, to prepare the statement upload. Check the
    /// column layout against the current e-filing utility before uploading.
    /// </summary>
    public async Task<string> ExportCsvAsync(Guid clientId, int taxYearStart, string? form, CancellationToken ct)
    {
        var q = db.NilTdsDeclarations.AsNoTracking().Where(d => d.ClientId == clientId && d.TaxYearStart == taxYearStart);
        if (!string.IsNullOrWhiteSpace(form)) q = q.Where(d => d.Form == form);
        var rows = await q.OrderBy(d => d.Form).ThenBy(d => d.SequenceNo).ToListAsync(ct);
        var sb = new StringBuilder();
        sb.AppendLine("Form,UIN,Sequence,Tax year,Payer TAN,Declarant name,Declarant PAN,Status,Date of birth,Resident,Estimated total income,Income covered,Nature of income,Received on,Statement due,Reported on");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",", new[]
            {
                r.Form, r.Uin, NilTdsDeclarationRules.UinSequence(r.Form, r.SequenceNo), $"{r.TaxYearStart}-{(r.TaxYearStart + 1) % 100:D2}",
                r.PayerTan ?? "", r.DeclarantName, r.DeclarantPan, r.DeclarantStatus, r.DateOfBirth?.ToString("dd/MM/yyyy") ?? "",
                r.IsResident ? "Yes" : "No", r.EstimatedTotalIncome.ToString("0.00", CultureInfo.InvariantCulture),
                r.IncomeCovered.ToString("0.00", CultureInfo.InvariantCulture), r.IncomeNature ?? "",
                r.ReceivedOn.ToString("dd/MM/yyyy"), r.StatementDueDate.ToString("dd/MM/yyyy"), r.ReportedOn?.ToString("dd/MM/yyyy") ?? "",
            }.Select(Csv)));
        }
        return sb.ToString();
    }

    private static NilTdsDeclarationInput ToInput(NilTdsDeclarationRequest r) => new(
        r.TaxYearStart, r.DeclarantStatus, r.IsResident, r.DateOfBirth, r.DeclarantPan, r.EstimatedTotalIncome,
        r.EstimatedTax, r.IncomeCovered, r.BasicExemptionLimit);

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(5.5)); // India date

    private async Task<Dictionary<Guid, string>> ClientNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var set = ids.Distinct().ToList();
        return await db.Clients.AsNoTracking().Where(c => set.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    private static NilTdsDeclarationDto ToDto(NilTdsDeclaration r, IReadOnlyDictionary<Guid, string> names, DateOnly today) => new(
        r.Id, r.ClientId, names.GetValueOrDefault(r.ClientId, "Client"), r.PayerTan, r.TaxYearStart, r.Form, r.Uin,
        r.DeclarantName, r.DeclarantPan, r.DeclarantStatus, r.DateOfBirth, r.EstimatedTotalIncome, r.IncomeCovered, r.IncomeNature,
        r.ReceivedOn, r.StatementDueDate, r.ReportedOn, r.Status,
        r.Status == NilTdsDeclarationStatus.Received && r.StatementDueDate < today,
        string.IsNullOrEmpty(r.Warnings) ? [] : r.Warnings.Split('\n'));

    private static string Csv(string v) =>
        v.IndexOfAny([',', '"', '\n', '\r']) >= 0 || v.StartsWith('=') || v.StartsWith('+') || v.StartsWith('-') || v.StartsWith('@')
            ? "\"" + (v.StartsWith('=') || v.StartsWith('+') || v.StartsWith('-') || v.StartsWith('@') ? "'" : "") + v.Replace("\"", "\"\"") + "\""
            : v;
}
