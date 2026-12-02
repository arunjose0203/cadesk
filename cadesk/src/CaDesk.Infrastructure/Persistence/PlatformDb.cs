using Npgsql;

namespace CaDesk.Infrastructure.Persistence;

/// <summary>
/// Platform-level operations that are not inside one firm: creating a firm with its first user.
/// Uses the OWNER connection, so it is not limited by row-level security.
/// Keep this class small; never expose it to firm users directly.
/// </summary>
public sealed class PlatformDb(DatabaseOptions options)
{
    /// <summary>
    /// Creates the firm, its roles from the country's setup template, and the first user as Partner.
    /// All in one transaction (platform_create_firm in 0002_identity.sql).
    /// </summary>
    public async Task<(Guid FirmId, Guid UserId)> SignUpAsync(
        string firmName, string countryCode, string userName, string email, string passwordHash,
        string? setupTemplate = null, CancellationToken ct = default)
    {
        var firmId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var country = countryCode.Trim().ToUpperInvariant();

        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "select platform_create_firm(@firm, @firmName, @country, @template, @user, @userName, @email::citext, @hash)", conn);
        cmd.Parameters.AddWithValue("firm", firmId);
        cmd.Parameters.AddWithValue("firmName", firmName.Trim());
        cmd.Parameters.AddWithValue("country", country);
        cmd.Parameters.AddWithValue("template", setupTemplate ?? DefaultTemplate(country));
        cmd.Parameters.AddWithValue("user", userId);
        cmd.Parameters.AddWithValue("userName", userName.Trim());
        cmd.Parameters.AddWithValue("email", email.Trim());
        cmd.Parameters.AddWithValue("hash", passwordHash);

        try
        {
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidParameterValue)
        {
            throw new ArgumentException(ex.MessageText, nameof(countryCode), ex);
        }
        return (firmId, userId);
    }

    // More templates arrive with the country packs (UAE, Saudi Arabia ...).
    private static string DefaultTemplate(string country) => country switch
    {
        "IN" => "IN_CA_FIRM",
        _ => throw new ArgumentException($"Sign-up is not open for country '{country}' yet.", nameof(country)),
    };

    /// <summary>Firms that background jobs should work for (trial or active).</summary>
    public async Task<IReadOnlyList<Guid>> ActiveFirmIdsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("select id from firms where status in ('trial','active') order by id", conn);
        var ids = new List<Guid>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetGuid(0));
        return ids;
    }

    // ------------------------------------------------------------------ firm offboarding (Sprint 77.3)

    /// <summary>Closed firms whose DPA deletion window has passed.</summary>
    public async Task<IReadOnlyList<FirmDueForDeletion>> FirmsDueForDeletionAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            select id, name, closed_at, deletion_due_at from firms
            where status = 'closed' and deletion_due_at is not null and deletion_due_at <= @now
            order by deletion_due_at
            """, conn);
        cmd.Parameters.AddWithValue("now", now.UtcDateTime);
        var list = new List<FirmDueForDeletion>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new FirmDueForDeletion(r.GetGuid(0), r.GetString(1),
                r.IsDBNull(2) ? null : r.GetFieldValue<DateTimeOffset>(2),
                r.GetFieldValue<DateTimeOffset>(3)));
        return list;
    }

    /// <summary>Every stored-file key the firm owns (any firm table with a storage_key column).</summary>
    public async Task<IReadOnlyList<string>> FirmStorageKeysAsync(Guid firmId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        var tables = new List<string>();
        await using (var t = new NpgsqlCommand("""
            select c.relname from pg_class c
            join pg_namespace n on n.oid = c.relnamespace
            where n.nspname = 'public' and c.relkind in ('r', 'p') and not c.relispartition
              and exists (select 1 from pg_attribute a where a.attrelid = c.oid and a.attname = 'firm_id' and not a.attisdropped)
              and exists (select 1 from pg_attribute a where a.attrelid = c.oid and a.attname = 'storage_key' and not a.attisdropped)
            """, conn))
        await using (var r = await t.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) tables.Add(r.GetString(0));

        var keys = new List<string>();
        foreach (var table in tables)
        {
            // table names come from pg_catalog, quoted as identifiers
            await using var q = new NpgsqlCommand(
                $"select storage_key from \"{table.Replace("\"", "\"\"")}\" where firm_id = @firm and storage_key is not null", conn);
            q.Parameters.AddWithValue("firm", firmId);
            await using var r = await q.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) keys.Add(r.GetString(0));
        }
        return keys;
    }

    /// <summary>Active partners' emails, for the deletion confirmation (read before the rows are deleted).</summary>
    public async Task<IReadOnlyList<string>> PartnerEmailsAsync(Guid firmId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            select distinct u.email::text from users u
            join user_roles ur on ur.user_id = u.id
            join roles ro on ro.id = ur.role_id
            where u.firm_id = @firm and ro.name = 'Partner'
            order by 1
            """, conn);
        cmd.Parameters.AddWithValue("firm", firmId);
        var emails = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) emails.Add(r.GetString(0));
        return emails;
    }

    /// <summary>
    /// Deletes all of a closed firm's rows (purge_firm_data in 0077) and writes the deletion record, in one transaction.
    /// Returns the per-table row counts as JSON.
    /// </summary>
    public async Task<string> PurgeFirmAsync(FirmDueForDeletion firm, int documentsDeleted, IReadOnlyList<string> notified, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        string deleted;
        await using (var purge = new NpgsqlCommand("select purge_firm_data(@firm)::text", conn, tx))
        {
            purge.Parameters.AddWithValue("firm", firm.FirmId);
            deleted = (string)(await purge.ExecuteScalarAsync(ct))!;
        }
        await using (var record = new NpgsqlCommand("""
            insert into firm_deletions (deleted_firm_id, firm_name, closed_at, deletion_due_at, rows_deleted, documents_deleted, confirmation_sent_to)
            values (@firm, @name, @closed, @due, @rows::jsonb, @docs, @sent)
            """, conn, tx))
        {
            record.Parameters.AddWithValue("firm", firm.FirmId);
            record.Parameters.AddWithValue("name", firm.Name);
            record.Parameters.AddWithValue("closed", (object?)firm.ClosedAt?.UtcDateTime ?? DBNull.Value);
            record.Parameters.AddWithValue("due", firm.DeletionDueAt.UtcDateTime);
            record.Parameters.AddWithValue("rows", deleted);
            record.Parameters.AddWithValue("docs", documentsDeleted);
            record.Parameters.AddWithValue("sent", notified.ToArray());
            await record.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return deleted;
    }

    private static readonly HashSet<string> CommercialTiers = new(StringComparer.OrdinalIgnoreCase)
        { "STARTER", "GROWTH", "ENTERPRISE" };

    /// <summary>
    /// Operator-only plan assignment using the owner DB role (Sprint 73.1).
    /// CLI callers are restricted to STARTER, GROWTH, and ENTERPRISE; DEMO/DEV/INTERNAL require direct SQL.
    /// </summary>
    public async Task<bool> SetPlanAsync(Guid firmId, string tier, bool allowUnrestricted = false, CancellationToken ct = default)
    {
        var normalized = (tier ?? string.Empty).Trim().ToUpperInvariant();
        if (!CommercialTiers.Contains(normalized) && !(allowUnrestricted && normalized is "DEMO" or "DEV" or "INTERNAL"))
        {
            throw new ArgumentException(
                $"Invalid tier '{tier}'. Allowed tiers: STARTER, GROWTH, ENTERPRISE (DEMO, DEV, INTERNAL must be set via SQL).",
                nameof(tier));
        }

        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using var firmCmd = new NpgsqlCommand(
            "update firms set plan_code = @tier, status = 'active', updated_at = now() where id = @firmId",
            conn, tx);
        firmCmd.Parameters.AddWithValue("tier", normalized);
        firmCmd.Parameters.AddWithValue("firmId", firmId);
        var updated = await firmCmd.ExecuteNonQueryAsync(ct);
        if (updated == 0)
        {
            await tx.RollbackAsync(ct);
            return false;
        }

        // Only commercial tiers map directly to firm_subscriptions; unrestricted tiers keep ENTERPRISE limit row if needed
        var subTier = normalized is "DEMO" or "DEV" or "INTERNAL" ? "ENTERPRISE" : normalized;
        await using var subCmd = new NpgsqlCommand("""
            update firm_subscriptions
               set plan_tier = @tier,
                   status = 'Active',
                   current_period_start = now(),
                   current_period_end = now() + interval '1 year',
                   updated_at = now()
             where firm_id = @firmId
            """, conn, tx);
        subCmd.Parameters.AddWithValue("tier", subTier);
        subCmd.Parameters.AddWithValue("firmId", firmId);
        var subUpdated = await subCmd.ExecuteNonQueryAsync(ct);

        if (subUpdated == 0)
        {
            await using var insertSub = new NpgsqlCommand("""
                insert into firm_subscriptions (id, firm_id, plan_tier, status, billing_interval, trial_starts_at, trial_ends_at, current_period_start, current_period_end, created_at)
                values (gen_random_uuid(), @firmId, @tier, 'Active', 'Annual', now(), now() + interval '14 days', now(), now() + interval '1 year', now())
                """, conn, tx);
            insertSub.Parameters.AddWithValue("firmId", firmId);
            insertSub.Parameters.AddWithValue("tier", subTier);
            await insertSub.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>
    /// Operator-only sole-partner MFA reset via the owner DB role (Sprint 74.3).
    /// Deletes user_mfa and writes an audit_logs entry under actor_type='platform_admin'.
    /// </summary>
    public async Task<(bool UserFound, bool HadMfa)> ResetUserMfaAsync(Guid firmId, string email, CancellationToken ct = default)
    {
        var trimmed = (email ?? string.Empty).Trim();
        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using var findCmd = new NpgsqlCommand(
            "select id from users where firm_id = @firmId and email = @email::citext and deleted_at is null limit 1",
            conn, tx);
        findCmd.Parameters.AddWithValue("firmId", firmId);
        findCmd.Parameters.AddWithValue("email", trimmed);
        var rawId = await findCmd.ExecuteScalarAsync(ct);
        if (rawId is not Guid userId)
        {
            await tx.RollbackAsync(ct);
            return (false, false);
        }

        await using var delCmd = new NpgsqlCommand(
            "delete from user_mfa where firm_id = @firmId and user_id = @userId",
            conn, tx);
        delCmd.Parameters.AddWithValue("firmId", firmId);
        delCmd.Parameters.AddWithValue("userId", userId);
        var deleted = await delCmd.ExecuteNonQueryAsync(ct);

        await using var auditCmd = new NpgsqlCommand("""
            insert into audit_logs (id, firm_id, actor_id, actor_type, entity, entity_id, action, new_values, at)
            values (@id, @firmId, null, 'platform_admin', 'user_mfa', @entityId, 'revoke',
                    jsonb_build_object('reason', 'mfa_reset_ops', 'email', @email, 'hadMfa', @hadMfa), now())
            """, conn, tx);
        auditCmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        auditCmd.Parameters.AddWithValue("firmId", firmId);
        auditCmd.Parameters.AddWithValue("entityId", userId.ToString());
        auditCmd.Parameters.AddWithValue("email", trimmed);
        auditCmd.Parameters.AddWithValue("hadMfa", deleted > 0);
        await auditCmd.ExecuteNonQueryAsync(ct);

        await tx.CommitAsync(ct);
        return (true, deleted > 0);
    }

    /// <summary>
    /// Aggregate platform health/capacity counts computed as the owner role on a background timer (Sprint 75.1),
    /// never on every Prometheus scrape. Contains zero tenant PII.
    /// </summary>
    public async Task<PlatformMetricsSnapshot> CollectMetricsAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(options.OwnerConnectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand("""
            select
              (select count(*)::bigint from firms where status in ('trial', 'active')) as active_firms,
              (select count(*)::bigint from clients where deleted_at is null) as active_clients,
              (select coalesce(extract(epoch from (now() - min(scheduled_at))), 0)::double precision
                 from notifications
                where status = 'queued' and scheduled_at <= now()) as outbox_oldest_age_seconds,
              (select count(*)::bigint from pg_stat_activity where datname = current_database()) as db_active_connections,
              (select current_setting('max_connections')::bigint) as db_max_connections
            """, conn);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return new PlatformMetricsSnapshot(
            ActiveFirms: reader.GetInt64(0),
            ActiveClients: reader.GetInt64(1),
            OutboxOldestAgeSeconds: Math.Max(0, reader.GetDouble(2)),
            DbActiveConnections: reader.GetInt64(3),
            DbMaxConnections: Math.Max(1, reader.GetInt64(4)));
    }
}

public sealed record PlatformMetricsSnapshot(
    long ActiveFirms,
    long ActiveClients,
    double OutboxOldestAgeSeconds,
    long DbActiveConnections,
    long DbMaxConnections);

/// <summary>A closed firm whose deletion date has passed (Sprint 77.3).</summary>
public sealed record FirmDueForDeletion(Guid FirmId, string Name, DateTimeOffset? ClosedAt, DateTimeOffset DeletionDueAt);
