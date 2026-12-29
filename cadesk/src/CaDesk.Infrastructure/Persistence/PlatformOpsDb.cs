using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace CaDesk.Infrastructure.Persistence;

public sealed record PlatformOperatorRecord(
    Guid Id,
    string Email,
    string Name,
    string PasswordHash,
    bool IsActive,
    bool MfaEnabled,
    byte[]? TotpSecret,
    long LastUsedStep,
    string[] RecoveryHashes,
    int FailedAttempts,
    DateTime? LockoutUntil,
    DateTime? LastLoginAt,
    DateTime CreatedAt);

public sealed record TrialReminderCandidate(
    Guid FirmId,
    string FirmName,
    string PlanCode,
    DateTime TrialEndsAt,
    DateTime? Reminder7dSentAt,
    DateTime? Reminder3dSentAt,
    DateTime? Reminder1dSentAt);

public sealed record OpsFirmSummary(
    Guid Id,
    string Name,
    string CountryCode,
    string PlanCode,
    string Status,
    DateTime? TrialEndsAt,
    DateTime CreatedAt,
    int ActiveUsers,
    int ActiveClients,
    int OpenProblemReports);

public sealed record OpsFirmUserRow(
    Guid Id,
    string Name,
    string Email,
    bool IsActive,
    bool MfaEnabled,
    bool EmailVerified,
    DateTime? LastLoginAt,
    IReadOnlyList<string> Roles);

public sealed record OpsSubscriptionSnapshot(
    string PlanTier,
    string Status,
    string BillingInterval,
    DateTime? TrialEndsAt,
    DateTime CurrentPeriodEnd,
    decimal LastPaymentAmount,
    DateTime? LastPaymentDate,
    string? LastPaymentInvoiceNumber);

public sealed record OpsAuditRow(
    Guid Id,
    string ActorType,
    string Entity,
    string? EntityId,
    string Action,
    string? NewValuesJson,
    DateTime At);

public sealed record OpsFirmDetail(
    OpsFirmSummary Summary,
    string? LegalName,
    string? Subdomain,
    string? ClosureReason,
    DateTime? ClosedAt,
    DateTime? DeletionDueAt,
    OpsSubscriptionSnapshot? Subscription,
    IReadOnlyList<OpsFirmUserRow> Users,
    IReadOnlyList<OpsAuditRow> RecentAudits);

public sealed record OpsProblemReportRow(
    Guid Id,
    Guid FirmId,
    string FirmName,
    Guid? UserId,
    string Kind,
    string Message,
    string? Page,
    string? Detail,
    int Occurrences,
    string Status,
    DateTime CreatedAt,
    DateTime LastSeenAt);

public sealed record OpsResentVerificationTarget(
    string Email,
    string Name,
    string FirmName);

public sealed record OpsMfaResetTarget(
    string Email,
    string FirmName);

/// <summary>
/// Owner-role cross-firm persistence for Sprint 78.3 trial reminders and Sprint 78.4 Operator Console.
/// Never touches tenant queries using cadesk_app, and platform_operators is strictly owner-only.
/// </summary>
public sealed class PlatformOpsDb(DatabaseOptions db, ILogger<PlatformOpsDb> log)
{
    private const long SubscriptionMutationLockKey = 7_800_001;

    private async Task<NpgsqlConnection> OpenOwnerAsync(CancellationToken ct)
    {
        var conn = new NpgsqlConnection(db.OwnerConnectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    // ------------------------------------------------------------------ 78.3 Trial Reminders

    public async Task<IReadOnlyList<TrialReminderCandidate>> GetTrialReminderCandidatesAsync(
        DateTime nowUtc, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            select f.id,
                   f.name,
                   f.plan_code,
                   coalesce(fs.trial_ends_at, f.trial_ends_at, f.created_at + interval '14 days') as effective_trial_ends_at,
                   fs.trial_reminder_7d_sent_at,
                   fs.trial_reminder_3d_sent_at,
                   fs.trial_reminder_1d_sent_at
            from firms f
            left join lateral (
              select status, trial_ends_at, trial_reminder_7d_sent_at, trial_reminder_3d_sent_at, trial_reminder_1d_sent_at
              from firm_subscriptions
              where firm_id = f.id
              order by created_at desc
              limit 1
            ) fs on true
            where f.status = 'trial'
              and (fs.status is null or lower(fs.status) in ('trialing', 'trial'))
              and upper(f.plan_code) not in ('DEMO', 'DEV', 'INTERNAL')
              and coalesce(fs.trial_ends_at, f.trial_ends_at, f.created_at + interval '14 days') > @now
              and coalesce(fs.trial_ends_at, f.trial_ends_at, f.created_at + interval '14 days') <= @horizon
            order by effective_trial_ends_at asc
            """, conn);
        cmd.Parameters.AddWithValue("now", nowUtc);
        cmd.Parameters.AddWithValue("horizon", nowUtc.AddDays(7).AddHours(1));

        var list = new List<TrialReminderCandidate>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new TrialReminderCandidate(
                r.GetGuid(0),
                r.GetString(1),
                r.GetString(2),
                r.GetDateTime(3),
                r.IsDBNull(4) ? null : r.GetDateTime(4),
                r.IsDBNull(5) ? null : r.GetDateTime(5),
                r.IsDBNull(6) ? null : r.GetDateTime(6)));
        }
        return list;
    }

    /// <summary>
    /// Marks the 7d, 3d, or 1d reminder timestamp atomically. Returns true if this call claimed the milestone.
    /// Creates a firm_subscriptions row if the firm signed up without visiting the billing screen yet.
    /// </summary>
    public async Task<bool> TryClaimTrialReminderAsync(
        Guid firmId, int milestoneDays, DateTime trialEndsAt, DateTime sentAtUtc, CancellationToken ct)
    {
        var column = milestoneDays switch
        {
            7 => "trial_reminder_7d_sent_at",
            3 => "trial_reminder_3d_sent_at",
            1 => "trial_reminder_1d_sent_at",
            _ => throw new ArgumentOutOfRangeException(nameof(milestoneDays), milestoneDays, "Unsupported milestone.")
        };

        await using var conn = await OpenOwnerAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await ExecScalarAsync(conn, tx, $"select pg_advisory_xact_lock({SubscriptionMutationLockKey})", ct);

        Guid? existingId;
        await using (var find = new NpgsqlCommand(
            "select id from firm_subscriptions where firm_id = @firm order by created_at desc limit 1", conn, tx))
        {
            find.Parameters.AddWithValue("firm", firmId);
            existingId = (Guid?)await find.ExecuteScalarAsync(ct);
        }

        if (existingId is { } id)
        {
            await using var upd = new NpgsqlCommand(
                $"update firm_subscriptions set {column} = @sent, updated_at = @sent where id = @id and {column} is null",
                conn, tx);
            upd.Parameters.AddWithValue("sent", sentAtUtc);
            upd.Parameters.AddWithValue("id", id);
            var rows = await upd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return rows == 1;
        }

        // Synthesize initial subscription row from firm.created_at / plan_code so reminder tracking persists cleanly
        string firmPlan = "STARTER";
        DateTime trialStart = trialEndsAt.AddDays(-14);
        await using (var firmCmd = new NpgsqlCommand("select plan_code, created_at from firms where id = @firm", conn, tx))
        {
            firmCmd.Parameters.AddWithValue("firm", firmId);
            await using var fr = await firmCmd.ExecuteReaderAsync(ct);
            if (!await fr.ReadAsync(ct)) return false;
            var rawPlan = fr.GetString(0).Trim().ToUpperInvariant();
            firmPlan = rawPlan is "STARTER" or "GROWTH" or "ENTERPRISE" ? rawPlan : "STARTER";
            trialStart = fr.GetDateTime(1);
        }

        await using (var ins = new NpgsqlCommand($"""
            insert into firm_subscriptions (
              id, firm_id, plan_tier, status, billing_interval,
              trial_starts_at, trial_ends_at, current_period_start, current_period_end,
              cancel_at_period_end, is_demo_data_seeded, last_payment_amount, created_at, {column}
            ) values (
              @id, @firm, @plan, 'Trialing', 'Monthly',
              @tstart, @tend, @tstart, @tend,
              false, false, 0, @sent, @sent
            )
            """, conn, tx))
        {
            ins.Parameters.AddWithValue("id", Guid.CreateVersion7());
            ins.Parameters.AddWithValue("firm", firmId);
            ins.Parameters.AddWithValue("plan", firmPlan);
            ins.Parameters.AddWithValue("tstart", trialStart);
            ins.Parameters.AddWithValue("tend", trialEndsAt);
            ins.Parameters.AddWithValue("sent", sentAtUtc);
            await ins.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return true;
    }

    // ------------------------------------------------------------------ 78.4 Operator Accounts & Auth

    public async Task<long> CountOperatorsAsync(CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("select count(*) from platform_operators", conn);
        return (long)(await cmd.ExecuteScalarAsync(ct) ?? 0L);
    }

    public async Task<Guid> CreateOperatorAsync(
        string email, string name, string passwordHash, byte[]? totpSecret, DateTime nowUtc, CancellationToken ct)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalizedEmail) || !normalizedEmail.Contains('@'))
            throw new ArgumentException("Valid operator email is required.", nameof(email));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Operator name is required.", nameof(name));

        var id = Guid.CreateVersion7();
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            insert into platform_operators (
              id, email, name, password_hash, is_active, mfa_enabled, totp_secret, recovery_hashes, created_at
            ) values (
              @id, @email::citext, @name, @hash, true, @mfa, @secret, '{}'::text[], @now
            )
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("email", normalizedEmail);
        cmd.Parameters.AddWithValue("name", name.Trim());
        cmd.Parameters.AddWithValue("hash", passwordHash);
        cmd.Parameters.AddWithValue("mfa", totpSecret is { Length: > 0 });
        cmd.Parameters.Add(new NpgsqlParameter("secret", NpgsqlDbType.Bytea)
            { Value = totpSecret is { Length: > 0 } ? totpSecret : DBNull.Value });
        cmd.Parameters.AddWithValue("now", nowUtc);
        await cmd.ExecuteNonQueryAsync(ct);
        log.LogInformation("Created platform operator {Email} ({OperatorId})", normalizedEmail, id);
        return id;
    }

    public async Task<PlatformOperatorRecord?> FindOperatorByEmailAsync(string email, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            select id, email::text, name, password_hash, is_active, mfa_enabled, totp_secret,
                   last_used_step, coalesce(recovery_hashes, '{}'::text[]),
                   failed_attempts, lockout_until, last_login_at, created_at
            from platform_operators
            where email = @email::citext
            limit 1
            """, conn);
        cmd.Parameters.AddWithValue("email", email.Trim());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadOperator(r) : null;
    }

    public async Task<PlatformOperatorRecord?> FindOperatorByIdAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            select id, email::text, name, password_hash, is_active, mfa_enabled, totp_secret,
                   last_used_step, coalesce(recovery_hashes, '{}'::text[]),
                   failed_attempts, lockout_until, last_login_at, created_at
            from platform_operators
            where id = @id
            limit 1
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadOperator(r) : null;
    }

    public async Task RecordOperatorFailureAsync(
        Guid operatorId, DateTime nowUtc, TimeSpan lockoutDuration, int maxAttempts, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            update platform_operators
               set lockout_until = case when failed_attempts + 1 >= @max then @lockUntil else lockout_until end,
                   failed_attempts = case when failed_attempts + 1 >= @max then 0 else failed_attempts + 1 end,
                   updated_at = @now
             where id = @id
            """, conn);
        cmd.Parameters.AddWithValue("id", operatorId);
        cmd.Parameters.AddWithValue("max", maxAttempts);
        cmd.Parameters.AddWithValue("lockUntil", nowUtc.Add(lockoutDuration));
        cmd.Parameters.AddWithValue("now", nowUtc);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task SetOperatorTotpSecretAsync(Guid operatorId, byte[] secret, DateTime nowUtc, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            update platform_operators
               set totp_secret = @secret, mfa_enabled = false, last_used_step = 0, updated_at = @now
             where id = @id
            """, conn);
        cmd.Parameters.AddWithValue("id", operatorId);
        cmd.Parameters.Add(new NpgsqlParameter("secret", NpgsqlDbType.Bytea) { Value = secret });
        cmd.Parameters.AddWithValue("now", nowUtc);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task CompleteOperatorLoginWithMfaAsync(
        Guid operatorId, long matchedStep, string[]? recoveryHashesToSave, bool markMfaEnabled,
        DateTime nowUtc, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            update platform_operators
               set mfa_enabled = case when @enable then true else mfa_enabled end,
                   last_used_step = case when @step > last_used_step then @step else last_used_step end,
                   recovery_hashes = coalesce(@rec, recovery_hashes),
                   failed_attempts = 0,
                   lockout_until = null,
                   last_login_at = @now,
                   updated_at = @now
             where id = @id
            """, conn);
        cmd.Parameters.AddWithValue("id", operatorId);
        cmd.Parameters.AddWithValue("enable", markMfaEnabled);
        cmd.Parameters.AddWithValue("step", matchedStep);
        cmd.Parameters.Add(new NpgsqlParameter("rec", NpgsqlDbType.Array | NpgsqlDbType.Text)
            { Value = recoveryHashesToSave is not null ? recoveryHashesToSave : DBNull.Value });
        cmd.Parameters.AddWithValue("now", nowUtc);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ------------------------------------------------------------------ 78.4 Cross-Firm Ops Queries & Actions

    public async Task<IReadOnlyList<OpsFirmSummary>> SearchFirmsAsync(
        string? query, string? status, string? planCode, int limit, CancellationToken ct)
    {
        var take = Math.Clamp(limit, 1, 100);
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            select f.id,
                   f.name,
                   f.country_code,
                   f.plan_code,
                   f.status,
                   coalesce(fs.trial_ends_at, f.trial_ends_at) as trial_ends_at,
                   f.created_at,
                   (select count(*)::int from users u where u.firm_id = f.id and u.deleted_at is null and u.is_active) as active_users,
                   (select count(*)::int from clients c where c.firm_id = f.id and c.deleted_at is null and c.is_active) as active_clients,
                   (select count(*)::int from problem_reports pr where pr.firm_id = f.id and pr.status = 'open') as open_reports
            from firms f
            left join lateral (
              select trial_ends_at from firm_subscriptions where firm_id = f.id order by created_at desc limit 1
            ) fs on true
            where (@q is null or f.name ilike '%' || @q || '%' or exists (
                    select 1 from users u where u.firm_id = f.id and u.email::text ilike '%' || @q || '%' and u.deleted_at is null
                  ))
              and (@status is null or f.status = @status)
              and (@plan is null or upper(f.plan_code) = upper(@plan))
            order by f.created_at desc
            limit @take
            """, conn);
        cmd.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Text)
            { Value = string.IsNullOrWhiteSpace(query) ? DBNull.Value : query.Trim() });
        cmd.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text)
            { Value = string.IsNullOrWhiteSpace(status) ? DBNull.Value : status.Trim().ToLowerInvariant() });
        cmd.Parameters.Add(new NpgsqlParameter("plan", NpgsqlDbType.Text)
            { Value = string.IsNullOrWhiteSpace(planCode) ? DBNull.Value : planCode.Trim() });
        cmd.Parameters.AddWithValue("take", take);

        var rows = new List<OpsFirmSummary>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(new OpsFirmSummary(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.IsDBNull(5) ? null : r.GetDateTime(5), r.GetDateTime(6),
                r.GetInt32(7), r.GetInt32(8), r.GetInt32(9)));
        }
        return rows;
    }

    public async Task<OpsFirmDetail?> GetFirmDetailAsync(Guid firmId, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);

        OpsFirmSummary? summary = null;
        string? legalName = null, subdomain = null, closureReason = null;
        DateTime? closedAt = null, deletionDueAt = null;

        await using (var cmd = new NpgsqlCommand("""
            select f.id, f.name, f.country_code, f.plan_code, f.status,
                   f.trial_ends_at, f.created_at,
                   (select count(*)::int from users u where u.firm_id = f.id and u.deleted_at is null and u.is_active),
                   (select count(*)::int from clients c where c.firm_id = f.id and c.deleted_at is null and c.is_active),
                   (select count(*)::int from problem_reports pr where pr.firm_id = f.id and pr.status = 'open'),
                   f.legal_name, f.subdomain, f.closure_reason, f.closed_at, f.deletion_due_at
            from firms f
            where f.id = @id
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", firmId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            summary = new OpsFirmSummary(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.IsDBNull(5) ? null : r.GetDateTime(5), r.GetDateTime(6),
                r.GetInt32(7), r.GetInt32(8), r.GetInt32(9));
            legalName = r.IsDBNull(10) ? null : r.GetString(10);
            subdomain = r.IsDBNull(11) ? null : r.GetString(11);
            closureReason = r.IsDBNull(12) ? null : r.GetString(12);
            closedAt = r.IsDBNull(13) ? null : r.GetDateTime(13);
            deletionDueAt = r.IsDBNull(14) ? null : r.GetDateTime(14);
        }

        OpsSubscriptionSnapshot? sub = null;
        await using (var subCmd = new NpgsqlCommand("""
            select plan_tier, status, billing_interval, trial_ends_at, current_period_end,
                   last_payment_amount, last_payment_date, last_payment_invoice_number
            from firm_subscriptions
            where firm_id = @id
            order by created_at desc
            limit 1
            """, conn))
        {
            subCmd.Parameters.AddWithValue("id", firmId);
            await using var r = await subCmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                sub = new OpsSubscriptionSnapshot(
                    r.GetString(0), r.GetString(1), r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetDateTime(3),
                    r.GetDateTime(4),
                    r.GetDecimal(5),
                    r.IsDBNull(6) ? null : r.GetDateTime(6),
                    r.IsDBNull(7) ? null : r.GetString(7));
                if (summary.TrialEndsAt is null && sub.TrialEndsAt is not null)
                    summary = summary with { TrialEndsAt = sub.TrialEndsAt };
            }
        }

        var users = new List<OpsFirmUserRow>();
        await using (var uCmd = new NpgsqlCommand("""
            select u.id, u.name, u.email::text, u.is_active,
                   coalesce((select um.enabled_at is not null from user_mfa um where um.user_id = u.id and um.firm_id = u.firm_id), false) as mfa_enabled,
                   (u.email_verified_at is not null) as email_verified,
                   u.last_login_at,
                   coalesce((select array_agg(r.name order by r.name)
                             from user_roles ur join roles r on r.id = ur.role_id
                             where ur.user_id = u.id and ur.firm_id = u.firm_id), '{}'::text[]) as roles
            from users u
            where u.firm_id = @id and u.deleted_at is null
            order by u.created_at asc
            """, conn))
        {
            uCmd.Parameters.AddWithValue("id", firmId);
            await using var r = await uCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                users.Add(new OpsFirmUserRow(
                    r.GetGuid(0), r.GetString(1), r.GetString(2),
                    r.GetBoolean(3), r.GetBoolean(4), r.GetBoolean(5),
                    r.IsDBNull(6) ? null : r.GetDateTime(6),
                    (string[])r.GetValue(7)));
            }
        }

        var audits = new List<OpsAuditRow>();
        await using (var aCmd = new NpgsqlCommand("""
            select id, actor_type, entity, entity_id, action, new_values::text, at
            from audit_logs
            where firm_id = @id and actor_type = 'platform_admin'
            order by at desc
            limit 25
            """, conn))
        {
            aCmd.Parameters.AddWithValue("id", firmId);
            await using var r = await aCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                audits.Add(new OpsAuditRow(
                    r.GetGuid(0), r.GetString(1), r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetString(3),
                    r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetString(5),
                    r.GetDateTime(6)));
            }
        }

        return new OpsFirmDetail(summary, legalName, subdomain, closureReason, closedAt, deletionDueAt, sub, users, audits);
    }

    public async Task<bool> SetFirmPlanAsync(
        Guid operatorId, Guid firmId, string planCode, int? extendTrialDays,
        DateTime nowUtc, IPAddress? ip, CancellationToken ct)
    {
        var normalizedPlan = planCode.Trim().ToUpperInvariant();
        if (extendTrialDays is < 0 or > 365)
            throw new ArgumentOutOfRangeException(nameof(extendTrialDays), "Extend trial days must be between 0 and 365.");

        await using var conn = await OpenOwnerAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var planCheck = new NpgsqlCommand("select 1 from plans where code = @code and is_active", conn, tx))
        {
            planCheck.Parameters.AddWithValue("code", normalizedPlan);
            if (await planCheck.ExecuteScalarAsync(ct) is null)
                throw new ArgumentException($"Unknown or inactive plan code '{normalizedPlan}'.", nameof(planCode));
        }

        string? oldPlan = null, oldStatus = null;
        await using (var find = new NpgsqlCommand("select plan_code, status from firms where id = @id", conn, tx))
        {
            find.Parameters.AddWithValue("id", firmId);
            await using var r = await find.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return false;
            oldPlan = r.GetString(0);
            oldStatus = r.GetString(1);
        }

        var nextTrialEnds = extendTrialDays is > 0 ? nowUtc.AddDays(extendTrialDays.Value) : (DateTime?)null;
        var nextStatus = extendTrialDays is > 0
            ? "trial"
            : (normalizedPlan is "DEMO" or "DEV" or "INTERNAL" || oldStatus == "trial" ? "active" : oldStatus);

        await using (var updFirm = new NpgsqlCommand("""
            update firms
               set plan_code = @plan,
                   status = case when status = 'closed' then status else @status end,
                   trial_ends_at = coalesce(@trialEnds, trial_ends_at),
                   config_version = config_version + 1,
                   updated_at = @now
             where id = @id
            """, conn, tx))
        {
            updFirm.Parameters.AddWithValue("id", firmId);
            updFirm.Parameters.AddWithValue("plan", normalizedPlan);
            updFirm.Parameters.AddWithValue("status", nextStatus);
            updFirm.Parameters.Add(new NpgsqlParameter("trialEnds", NpgsqlDbType.TimestampTz)
                { Value = nextTrialEnds is not null ? nextTrialEnds : DBNull.Value });
            updFirm.Parameters.AddWithValue("now", nowUtc);
            await updFirm.ExecuteNonQueryAsync(ct);
        }

        // Sync firm_subscriptions row for commercial tiers (or leave/upgrade ENTERPRISE for DEMO/DEV/INTERNAL)
        var syncedTier = normalizedPlan is "STARTER" or "GROWTH" or "ENTERPRISE" ? normalizedPlan : "ENTERPRISE";
        var subStatus = extendTrialDays is > 0 ? "Trialing" : "Active";
        await using (var updSub = new NpgsqlCommand("""
            update firm_subscriptions
               set plan_tier = @tier,
                   status = @subStatus,
                   trial_ends_at = coalesce(@trialEnds, trial_ends_at),
                   current_period_end = greatest(current_period_end, coalesce(@trialEnds, @periodEnd)),
                   updated_at = @now
             where firm_id = @id
            """, conn, tx))
        {
            updSub.Parameters.AddWithValue("id", firmId);
            updSub.Parameters.AddWithValue("tier", syncedTier);
            updSub.Parameters.AddWithValue("subStatus", subStatus);
            updSub.Parameters.Add(new NpgsqlParameter("trialEnds", NpgsqlDbType.TimestampTz)
                { Value = nextTrialEnds is not null ? nextTrialEnds : DBNull.Value });
            updSub.Parameters.AddWithValue("periodEnd", nowUtc.AddYears(1));
            updSub.Parameters.AddWithValue("now", nowUtc);
            await updSub.ExecuteNonQueryAsync(ct);
        }

        await WritePlatformAuditAsync(conn, tx, firmId, operatorId, "firms", firmId.ToString(), "update",
            new { planCode = oldPlan, status = oldStatus },
            new { operation = "set_plan", planCode = normalizedPlan, extendTrialDays, status = nextStatus },
            ip, nowUtc, ct);

        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<DateTime?> ExtendFirmTrialAsync(
        Guid operatorId, Guid firmId, int additionalDays, DateTime nowUtc, IPAddress? ip, CancellationToken ct)
    {
        if (additionalDays is < 1 or > 365)
            throw new ArgumentOutOfRangeException(nameof(additionalDays), "Trial extension must be between 1 and 365 days.");

        await using var conn = await OpenOwnerAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        string? status = null;
        DateTime? firmTrialEnd = null;
        DateTime firmCreatedAt;
        await using (var find = new NpgsqlCommand(
            "select status, trial_ends_at, created_at from firms where id = @id", conn, tx))
        {
            find.Parameters.AddWithValue("id", firmId);
            await using var r = await find.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            status = r.GetString(0);
            firmTrialEnd = r.IsDBNull(1) ? null : r.GetDateTime(1);
            firmCreatedAt = r.GetDateTime(2);
        }

        if (status == "closed")
            throw new InvalidOperationException("Cannot extend trial on a closed firm.");

        DateTime? subTrialEnd = null;
        await using (var subFind = new NpgsqlCommand(
            "select trial_ends_at from firm_subscriptions where firm_id = @id order by created_at desc limit 1", conn, tx))
        {
            subFind.Parameters.AddWithValue("id", firmId);
            var scalar = await subFind.ExecuteScalarAsync(ct);
            if (scalar is DateTime dt) subTrialEnd = dt;
        }

        var baseline = new[] { nowUtc, firmTrialEnd ?? firmCreatedAt.AddDays(14), subTrialEnd ?? nowUtc }.Max();
        var extendedTo = baseline.AddDays(additionalDays);

        await using (var updFirm = new NpgsqlCommand("""
            update firms
               set trial_ends_at = @end,
                   status = case when status = 'suspended' then 'suspended' else 'trial' end,
                   config_version = config_version + 1,
                   updated_at = @now
             where id = @id
            """, conn, tx))
        {
            updFirm.Parameters.AddWithValue("id", firmId);
            updFirm.Parameters.AddWithValue("end", extendedTo);
            updFirm.Parameters.AddWithValue("now", nowUtc);
            await updFirm.ExecuteNonQueryAsync(ct);
        }

        await using (var updSub = new NpgsqlCommand("""
            update firm_subscriptions
               set trial_ends_at = @end,
                   current_period_end = greatest(current_period_end, @end),
                   status = case when lower(status) in ('trialing', 'trial', 'expired', 'pastdue', 'readonly') then 'Trialing' else status end,
                   trial_reminder_7d_sent_at = null,
                   trial_reminder_3d_sent_at = null,
                   trial_reminder_1d_sent_at = null,
                   updated_at = @now
             where firm_id = @id
            """, conn, tx))
        {
            updSub.Parameters.AddWithValue("id", firmId);
            updSub.Parameters.AddWithValue("end", extendedTo);
            updSub.Parameters.AddWithValue("now", nowUtc);
            await updSub.ExecuteNonQueryAsync(ct);
        }

        await WritePlatformAuditAsync(conn, tx, firmId, operatorId, "firms", firmId.ToString(), "update",
            new { trialEndsAt = firmTrialEnd ?? subTrialEnd },
            new { operation = "extend_trial", additionalDays, trialEndsAt = extendedTo },
            ip, nowUtc, ct);

        await tx.CommitAsync(ct);
        return extendedTo;
    }

    public async Task<string?> SetFirmSuspensionAsync(
        Guid operatorId, Guid firmId, bool suspend, string? reason, DateTime nowUtc, IPAddress? ip, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        string? oldStatus;
        await using (var find = new NpgsqlCommand("select status from firms where id = @id", conn, tx))
        {
            find.Parameters.AddWithValue("id", firmId);
            oldStatus = (string?)await find.ExecuteScalarAsync(ct);
            if (oldStatus is null) return null;
        }
        if (oldStatus == "closed")
            throw new InvalidOperationException("Closed firms cannot be suspended or unsuspended.");

        string newStatus;
        if (suspend)
        {
            newStatus = "suspended";
        }
        else
        {
            // Restore 'active' if paying subscription is Active, else 'trial'
            var hasActiveSub = false;
            await using (var subCheck = new NpgsqlCommand(
                "select exists(select 1 from firm_subscriptions where firm_id = @id and lower(status) = 'active')", conn, tx))
            {
                subCheck.Parameters.AddWithValue("id", firmId);
                hasActiveSub = (bool)(await subCheck.ExecuteScalarAsync(ct) ?? false);
            }
            newStatus = hasActiveSub ? "active" : "trial";
        }

        await using (var upd = new NpgsqlCommand("""
            update firms set status = @status, config_version = config_version + 1, updated_at = @now where id = @id
            """, conn, tx))
        {
            upd.Parameters.AddWithValue("id", firmId);
            upd.Parameters.AddWithValue("status", newStatus);
            upd.Parameters.AddWithValue("now", nowUtc);
            await upd.ExecuteNonQueryAsync(ct);
        }

        await WritePlatformAuditAsync(conn, tx, firmId, operatorId, "firms", firmId.ToString(), "update",
            new { status = oldStatus },
            new { operation = suspend ? "suspend" : "unsuspend", status = newStatus, reason = reason?.Trim() },
            ip, nowUtc, ct);

        await tx.CommitAsync(ct);
        return newStatus;
    }

    public async Task<OpsMfaResetTarget?> ResetUserMfaAsync(
        Guid operatorId, Guid firmId, Guid userId, DateTime nowUtc, IPAddress? ip, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        OpsMfaResetTarget? target = null;
        await using (var find = new NpgsqlCommand("""
            select u.email::text, f.name
            from users u
            join firms f on f.id = u.firm_id
            where u.firm_id = @firm and u.id = @user and u.deleted_at is null
            """, conn, tx))
        {
            find.Parameters.AddWithValue("firm", firmId);
            find.Parameters.AddWithValue("user", userId);
            await using var r = await find.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            target = new OpsMfaResetTarget(r.GetString(0), r.GetString(1));
        }

        await using (var del = new NpgsqlCommand(
            "delete from user_mfa where firm_id = @firm and user_id = @user", conn, tx))
        {
            del.Parameters.AddWithValue("firm", firmId);
            del.Parameters.AddWithValue("user", userId);
            await del.ExecuteNonQueryAsync(ct);
        }

        await using (var rev = new NpgsqlCommand("""
            update refresh_tokens
               set revoked_at = @now, revoked_reason = 'ops_mfa_reset'
             where firm_id = @firm and user_id = @user and revoked_at is null
            """, conn, tx))
        {
            rev.Parameters.AddWithValue("firm", firmId);
            rev.Parameters.AddWithValue("user", userId);
            rev.Parameters.AddWithValue("now", nowUtc);
            await rev.ExecuteNonQueryAsync(ct);
        }

        await WritePlatformAuditAsync(conn, tx, firmId, operatorId, "user_mfa", userId.ToString(), "revoke",
            new { email = target.Email },
            new { operation = "reset_mfa", email = target.Email },
            ip, nowUtc, ct);

        await tx.CommitAsync(ct);
        return target;
    }

    public async Task<OpsResentVerificationTarget?> IssueEmailVerificationTokenAsync(
        Guid operatorId, Guid firmId, Guid userId, string tokenHash, DateTime expiresAtUtc,
        DateTime nowUtc, IPAddress? ip, CancellationToken ct)
    {
        await using var conn = await OpenOwnerAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        OpsResentVerificationTarget? target = null;
        await using (var find = new NpgsqlCommand("""
            select u.email::text, u.name, f.name
            from users u
            join firms f on f.id = u.firm_id
            where u.firm_id = @firm and u.id = @user and u.deleted_at is null
            """, conn, tx))
        {
            find.Parameters.AddWithValue("firm", firmId);
            find.Parameters.AddWithValue("user", userId);
            await using var r = await find.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            target = new OpsResentVerificationTarget(r.GetString(0), r.GetString(1), r.GetString(2));
        }

        await using (var expireOld = new NpgsqlCommand("""
            update email_verification_tokens set used_at = @now
             where firm_id = @firm and user_id = @user and used_at is null
            """, conn, tx))
        {
            expireOld.Parameters.AddWithValue("firm", firmId);
            expireOld.Parameters.AddWithValue("user", userId);
            expireOld.Parameters.AddWithValue("now", nowUtc);
            await expireOld.ExecuteNonQueryAsync(ct);
        }

        await using (var ins = new NpgsqlCommand("""
            insert into email_verification_tokens (id, firm_id, user_id, token_hash, expires_at, created_at)
            values (@id, @firm, @user, @hash, @exp, @now)
            """, conn, tx))
        {
            ins.Parameters.AddWithValue("id", Guid.CreateVersion7());
            ins.Parameters.AddWithValue("firm", firmId);
            ins.Parameters.AddWithValue("user", userId);
            ins.Parameters.AddWithValue("hash", tokenHash);
            ins.Parameters.AddWithValue("exp", expiresAtUtc);
            ins.Parameters.AddWithValue("now", nowUtc);
            await ins.ExecuteNonQueryAsync(ct);
        }

        await WritePlatformAuditAsync(conn, tx, firmId, operatorId, "users", userId.ToString(), "update",
            null,
            new { operation = "resend_verification", email = target.Email },
            ip, nowUtc, ct);

        await tx.CommitAsync(ct);
        return target;
    }

    public async Task<IReadOnlyList<OpsProblemReportRow>> ListProblemReportsAsync(
        string? status, int limit, CancellationToken ct)
    {
        var take = Math.Clamp(limit, 1, 200);
        await using var conn = await OpenOwnerAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            select pr.id, pr.firm_id, f.name, pr.user_id, pr.kind, pr.message, pr.page, pr.detail,
                   pr.occurrences, pr.status, pr.created_at, pr.last_seen_at
            from problem_reports pr
            join firms f on f.id = pr.firm_id
            where (@status is null or pr.status = @status)
            order by pr.last_seen_at desc
            limit @take
            """, conn);
        cmd.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text)
            { Value = string.IsNullOrWhiteSpace(status) ? DBNull.Value : status.Trim().ToLowerInvariant() });
        cmd.Parameters.AddWithValue("take", take);

        var rows = new List<OpsProblemReportRow>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(new OpsProblemReportRow(
                r.GetGuid(0), r.GetGuid(1), r.GetString(2),
                r.IsDBNull(3) ? null : r.GetGuid(3),
                r.GetString(4), r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.GetInt32(8), r.GetString(9), r.GetDateTime(10), r.GetDateTime(11)));
        }
        return rows;
    }

    public async Task<Guid?> UpdateProblemReportStatusAsync(
        Guid operatorId, Guid reportId, string status, DateTime nowUtc, IPAddress? ip, CancellationToken ct)
    {
        var normalized = status.Trim().ToLowerInvariant();
        if (normalized is not ("open" or "resolved"))
            throw new ArgumentException("Status must be 'open' or 'resolved'.", nameof(status));

        await using var conn = await OpenOwnerAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        Guid? firmId = null;
        string? oldStatus = null;
        await using (var upd = new NpgsqlCommand("""
            with prev as (select id, status from problem_reports where id = @id)
            update problem_reports pr
               set status = @status
              from prev
             where pr.id = prev.id
            returning pr.firm_id, prev.status
            """, conn, tx))
        {
            upd.Parameters.AddWithValue("id", reportId);
            upd.Parameters.AddWithValue("status", normalized);
            await using var r = await upd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            firmId = r.GetGuid(0);
            oldStatus = r.GetString(1);
        }

        await WritePlatformAuditAsync(conn, tx, firmId.Value, operatorId, "problem_reports", reportId.ToString(), "update",
            new { status = oldStatus },
            new { operation = "problem_report_status", status = normalized },
            ip, nowUtc, ct);

        await tx.CommitAsync(ct);
        return firmId;
    }

    // ------------------------------------------------------------------ Helpers

    private static PlatformOperatorRecord ReadOperator(NpgsqlDataReader r) => new(
        r.GetGuid(0),
        r.GetString(1),
        r.GetString(2),
        r.GetString(3),
        r.GetBoolean(4),
        r.GetBoolean(5),
        r.IsDBNull(6) ? null : (byte[])r.GetValue(6),
        r.GetInt64(7),
        (string[])r.GetValue(8),
        r.GetInt32(9),
        r.IsDBNull(10) ? null : r.GetDateTime(10),
        r.IsDBNull(11) ? null : r.GetDateTime(11),
        r.GetDateTime(12));

    private static async Task WritePlatformAuditAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid firmId, Guid operatorId, string entity, string entityId, string action,
        object? oldValues, object? newValues, IPAddress? ip, DateTime atUtc, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            insert into audit_logs (id, firm_id, actor_id, actor_type, entity, entity_id, action, old_values, new_values, ip, at)
            values (@id, @firm, @actor, 'platform_admin', @entity, @entityId, @action, @oldVal::jsonb, @newVal::jsonb, @ip, @at)
            """, conn, tx);
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("firm", firmId);
        cmd.Parameters.AddWithValue("actor", operatorId);
        cmd.Parameters.AddWithValue("entity", entity);
        cmd.Parameters.AddWithValue("entityId", entityId);
        cmd.Parameters.AddWithValue("action", action);
        cmd.Parameters.Add(new NpgsqlParameter("oldVal", NpgsqlDbType.Jsonb)
            { Value = oldValues is null ? DBNull.Value : JsonSerializer.Serialize(oldValues) });
        cmd.Parameters.Add(new NpgsqlParameter("newVal", NpgsqlDbType.Jsonb)
            { Value = newValues is null ? DBNull.Value : JsonSerializer.Serialize(newValues) });
        cmd.Parameters.Add(new NpgsqlParameter("ip", NpgsqlDbType.Inet)
            { Value = ip is null ? DBNull.Value : ip });
        cmd.Parameters.AddWithValue("at", atUtc);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> ExecScalarAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        return await cmd.ExecuteScalarAsync(ct);
    }
}
