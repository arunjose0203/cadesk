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
