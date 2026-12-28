using System.IO.Compression;
using System.Text;
using System.Text.Json;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Documents;
using CaDesk.Domain.Firms;
using CaDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CaDesk.Api.Firms;

public sealed record CloseFirmRequest(string ConfirmFirmName, string? Reason);

public sealed record CloseFirmResult(DateTime ClosedAt, DateTime DeletionDueAt, int DeletionDays);

/// <summary>
/// Sprint 77.3, firm export and offboarding. The export is a ZIP with one JSON-lines file per firm table
/// (every table that has a firm_id column, read through row-level security as the signed-in firm) plus every
/// stored document. Secrets never leave: password hashes, MFA secrets and tokens are left out by column name.
/// Closing the account stops sign-in at once; FirmDeletionJob erases the data after the DPA window.
/// </summary>
public sealed class FirmDataService(
    AppDbContext db,
    ITenantContext tenant,
    IFileStore files,
    IAuditRecorder audit,
    IConfiguration config,
    TimeProvider clock,
    PlatformDb platform,
    CaDesk.Api.Auth.TransactionalEmailSender mail,
    ILogger<FirmDataService> log)
{
    /// <summary>Tables that only hold sign-in secrets or one-time codes: nothing useful to the firm.</summary>
    private const string SkippedTablePattern = "(^|_)(tokens?|sessions?|otps?|challenges?|secrets?|mfa)(_|$)";

    /// <summary>
    /// Columns that are, or protect, a credential. Business "token" fields stay (TDS previous_token_no, DSC usb_token_id).
    /// </summary>
    private const string SecretColumnPattern =
        "(^|_)(password|secret|mfa|totp|otp|pin|recovery_codes?|private_key)(_|$)|token_hash|access_token|^agent_token$|^encrypted_|_protected$";

    public int DeletionDays => Math.Clamp(config.GetValue("Offboarding:DeletionDays", 90), 1, 3650);

    /// <summary>Writes the export ZIP to <paramref name="target"/> (a seekable temp file; the caller streams it).</summary>
    public async Task<FirmExportSummary> WriteExportAsync(Stream target, CancellationToken ct)
    {
        if (!tenant.HasTenant) throw new TenantNotSetException();
        var firmId = tenant.FirmId;
        var summary = new FirmExportSummary { FirmId = firmId, ExportedAt = clock.GetUtcNow().UtcDateTime };

        using (var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true))
        {
            // the tenant interceptor sets app.firm_id when EF opens the connection, so RLS limits every query below
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                var conn = (NpgsqlConnection)db.Database.GetDbConnection();
                foreach (var (table, columns) in await ExportableTablesAsync(conn, ct))
                {
                    var entry = zip.CreateEntry($"data/{table}.jsonl", CompressionLevel.Optimal);
                    long rows = 0;
                    await using (var es = entry.Open())
                    await using (var w = new StreamWriter(es, new UTF8Encoding(false)))
                    {
                        // table and column names come from pg_catalog and are quoted with quote_ident() there;
                        // "firm_id is not null" leaves out the shared system rows (default holidays, templates)
                        await using var cmd = new NpgsqlCommand(
                            $"select row_to_json(t)::text from (select {columns} from {QuoteIdent(table)} where firm_id is not null) t", conn);
                        await using var r = await cmd.ExecuteReaderAsync(ct);
                        while (await r.ReadAsync(ct))
                        {
                            await w.WriteLineAsync(r.GetString(0));
                            rows++;
                        }
                    }
                    summary.Tables[table] = rows;
                }
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }

            var docs = await db.Documents.AsNoTracking()
                .Where(d => d.StorageKey != null && d.PurgedAt == null)
                .Select(d => new { d.Id, d.ClientId, d.FileName, d.StorageKey })
                .ToListAsync(ct);
            foreach (var d in docs)
            {
                await using var content = await files.OpenAsync(d.StorageKey!, ct);
                if (content is null)
                {
                    summary.MissingDocuments.Add(d.Id);
                    continue;
                }
                var entry = zip.CreateEntry($"documents/{d.ClientId}/{d.Id}_{SafeFileName(d.FileName)}", CompressionLevel.Fastest);
                await using var es = entry.Open();
                await content.CopyToAsync(es, ct);
                summary.Documents++;
            }

            var manifest = zip.CreateEntry("manifest.json", CompressionLevel.Optimal);
            await using (var ms = manifest.Open())
                await JsonSerializer.SerializeAsync(ms, summary, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }, ct);

            var readme = zip.CreateEntry("README.txt", CompressionLevel.Optimal);
            await using (var rs = readme.Open())
            await using (var w = new StreamWriter(rs, new UTF8Encoding(false)))
                await w.WriteAsync(Readme(summary));
        }

        await audit.RecordAsync("firm", firmId.ToString(), "export", null,
            new { tables = summary.Tables.Count, rows = summary.Tables.Values.Sum(), documents = summary.Documents }, ct);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Firm {Firm} exported {Tables} tables, {Rows} rows, {Docs} documents",
            firmId, summary.Tables.Count, summary.Tables.Values.Sum(), summary.Documents);
        return summary;
    }

    /// <summary>Closes the firm: sign-in stops now, data is erased after <see cref="DeletionDays"/>.</summary>
    public async Task<CloseFirmResult> CloseAsync(CloseFirmRequest req, CancellationToken ct)
    {
        if (!tenant.HasTenant) throw new TenantNotSetException();
        var firm = await db.Firms.AsNoTracking().FirstOrDefaultAsync(f => f.Id == tenant.FirmId, ct)
            ?? throw new KeyNotFoundException("Firm not found.");

        if (!string.Equals((req.ConfirmFirmName ?? "").Trim(), firm.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new RequestValidationException("confirmFirmName", "Type the firm name exactly as shown to confirm.");
        if (firm.Status == FirmStatus.Closed)
            throw new BusinessRuleException("This account is already closed.");

        var now = clock.GetUtcNow().UtcDateTime;
        var due = now.AddDays(DeletionDays);
        var reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim()[..Math.Min(req.Reason.Trim().Length, 500)];

        // raw SQL: these columns are operator data, not part of the EF model (RLS still limits it to this firm)
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            update firms set status = {FirmStatus.Closed}, closed_at = {now}, deletion_due_at = {due},
                   closure_reason = nullif({reason ?? ""}, ''), updated_at = {now}
            where id = {firm.Id}
            """, ct);

        await audit.RecordAsync("firm", firm.Id.ToString(), CaDesk.Domain.Audit.AuditAction.Update, new { status = firm.Status },
            new { status = FirmStatus.Closed, deletionDueAt = due, reason }, ct);
        await db.SaveChangesAsync(ct);
        log.LogWarning("Firm {Firm} closed by user {User}; data deletion due {Due:u}", firm.Id, tenant.UserId, due);

        foreach (var to in await platform.PartnerEmailsAsync(firm.Id, ct))
            await mail.SendFirmClosedAsync(to, firm.Name, due, ct);
        return new CloseFirmResult(now, due, DeletionDays);
    }

    private static async Task<List<(string Table, string Columns)>> ExportableTablesAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            select c.relname,
                   string_agg(quote_ident(a.attname), ', ' order by a.attnum)
            from pg_class c
            join pg_namespace n on n.oid = c.relnamespace
            join pg_attribute a on a.attrelid = c.oid and a.attnum > 0 and not a.attisdropped
            where n.nspname = 'public'
              and c.relkind in ('r', 'p')
              and not c.relispartition
              and has_table_privilege(c.oid, 'select')
              and c.relname !~* @skipTables
              and a.attname !~* @secretColumns
              and exists (select 1 from pg_attribute f where f.attrelid = c.oid and f.attname = 'firm_id' and not f.attisdropped)
            group by c.relname
            order by c.relname
            """, conn);
        cmd.Parameters.AddWithValue("skipTables", SkippedTablePattern);
        cmd.Parameters.AddWithValue("secretColumns", SecretColumnPattern);
        var list = new List<(string, string)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) list.Add((r.GetString(0), r.GetString(1)));
        return list;
    }

    private static string QuoteIdent(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(ch => invalid.Contains(ch) || ch is '/' or '\\' ? '_' : ch).ToArray()).Trim();
        return clean.Length == 0 ? "file" : clean[..Math.Min(clean.Length, 120)];
    }

    private static string Readme(FirmExportSummary s) => $"""
        CaDesk data export
        Firm id: {s.FirmId}
        Exported (UTC): {s.ExportedAt:yyyy-MM-dd HH:mm:ss}

        data/<table>.jsonl   one JSON object per line, one file per table ({s.Tables.Count} tables, {s.Tables.Values.Sum()} rows)
        documents/<client id>/<document id>_<file name>   every stored document ({s.Documents} files)
        manifest.json        row counts per table, and any document whose file could not be read

        Password hashes, two-step sign-in secrets and access tokens are not included.
        Records you must keep by law (audit working papers, invoices, registers) are in this export:
        keep it for as long as the law requires. After the account is closed CaDesk deletes its copy
        when the period in the Data Processing Agreement ends.
        """;
}

public sealed class FirmExportSummary
{
    public Guid FirmId { get; set; }
    public DateTime ExportedAt { get; set; }
    public SortedDictionary<string, long> Tables { get; } = new(StringComparer.Ordinal);
    public int Documents { get; set; }
    public List<Guid> MissingDocuments { get; } = [];
}
