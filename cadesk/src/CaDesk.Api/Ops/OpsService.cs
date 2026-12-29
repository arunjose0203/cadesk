using System.Net;
using CaDesk.Api.Auth;
using CaDesk.Api.Tenancy;
using CaDesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;

namespace CaDesk.Api.Ops;

public static class OpsPasswordHasher
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly string DummyHash = Hasher.HashPassword(new object(), "ops-dummy-password-0000");

    public static string Hash(string password) => Hasher.HashPassword(new object(), password);

    public static bool Verify(string? hash, string? password) =>
        hash is not null && password is not null &&
        Hasher.VerifyHashedPassword(new object(), hash, password) != PasswordVerificationResult.Failed;

    public static void VerifyDummy(string? password) =>
        Hasher.VerifyHashedPassword(new object(), DummyHash, password ?? "");
}

public sealed record OpsLoginRequest(string Email, string Password);
public sealed record OpsMfaVerifyRequest(string MfaToken, string Code);
public sealed record OpsSetPlanRequest(string PlanCode, int? ExtendTrialDays = null);
public sealed record OpsExtendTrialRequest(int Days);
public sealed record OpsSuspendRequest(string? Reason = null);
public sealed record OpsProblemReportStatusRequest(string Status);

public sealed record OpsOperatorDto(Guid Id, string Email, string Name, bool MfaEnabled, DateTime? LastLoginAt);

public sealed record OpsLoginResponse(
    string Status,
    string MfaToken,
    string? OtpAuthUri,
    string? Secret,
    OpsOperatorDto Operator);

public sealed record OpsAuthSessionResponse(
    string Status,
    string AccessToken,
    int ExpiresIn,
    OpsOperatorDto Operator,
    IReadOnlyList<string>? RecoveryCodes = null);

public sealed record OpsExtendTrialResponse(Guid FirmId, DateTime TrialEndsAt, string Message);
public sealed record OpsSuspensionResponse(Guid FirmId, string Status, string Message);
public sealed record OpsActionMessageResponse(string Message);

/// <summary>
/// Application service for the isolated CaDesk Operator Console (/api/ops/*).
/// </summary>
public sealed class OpsService(
    PlatformOpsDb opsDb,
    OpsTokenIssuer tokens,
    OpsOptions opsOptions,
    IMemoryCache cache,
    TransactionalEmailSender emailSender,
    TimeProvider clock,
    ILogger<OpsService> log)
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    public async Task<OpsLoginResponse> LoginAsync(OpsLoginRequest req, CancellationToken ct)
    {
        var email = (req.Email ?? "").Trim();
        var op = string.IsNullOrEmpty(email) ? null : await opsDb.FindOperatorByEmailAsync(email, ct);

        if (op is null || !op.IsActive || (op.LockoutUntil is { } until && until > NowUtc))
        {
            OpsPasswordHasher.VerifyDummy(req.Password);
            throw new AuthFailedException("Invalid operator credentials.");
        }

        if (!OpsPasswordHasher.Verify(op.PasswordHash, req.Password))
        {
            await opsDb.RecordOperatorFailureAsync(op.Id, NowUtc, LockoutDuration, MaxFailedLogins, ct);
            throw new AuthFailedException("Invalid operator credentials.");
        }

        if (!op.MfaEnabled || op.TotpSecret is not { Length: > 0 })
        {
            var secret = Totp.NewSecret();
            await opsDb.SetOperatorTotpSecretAsync(op.Id, secret, NowUtc, ct);
            var setupToken = tokens.IssueMfaPending(op.Id, op.Email, setupRequired: true);
            var otpUri = Totp.OtpAuthUri(secret, "CaDesk Ops", op.Email);
            return new OpsLoginResponse("mfa_setup_required", setupToken, otpUri, Base32.Encode(secret), ToDto(op));
        }

        var mfaToken = tokens.IssueMfaPending(op.Id, op.Email, setupRequired: false);
        return new OpsLoginResponse("mfa_required", mfaToken, OtpAuthUri: null, Secret: null, ToDto(op));
    }

    public async Task<OpsAuthSessionResponse> VerifyMfaAsync(OpsMfaVerifyRequest req, CancellationToken ct)
    {
        var (identity, purpose) = await tokens.ValidateAsync(req.MfaToken, OpsTokenIssuer.OpsMfaPendingAudience);
        if (identity is null)
            throw new AuthFailedException("MFA session expired. Sign in again.");

        var op = await opsDb.FindOperatorByIdAsync(identity.OperatorId, ct);
        if (op is null || !op.IsActive || (op.LockoutUntil is { } until && until > NowUtc) || op.TotpSecret is not { Length: > 0 })
            throw new AuthFailedException("Invalid verification request.");

        var now = clock.GetUtcNow();
        long matchedStep = op.LastUsedStep;
        string[]? nextRecovery = null;
        IReadOnlyList<string>? plainRecoveryCodes = null;

        var totpOk = Totp.Verify(op.TotpSecret, req.Code, op.LastUsedStep, now, out var step);
        if (totpOk)
        {
            matchedStep = step;
        }
        else if (op.MfaEnabled && !string.IsNullOrWhiteSpace(req.Code))
        {
            var candidateHash = SecureTokens.Hash(SecureTokens.NormaliseRecoveryCode(req.Code));
            if (!op.RecoveryHashes.Contains(candidateHash))
            {
                await opsDb.RecordOperatorFailureAsync(op.Id, NowUtc, LockoutDuration, MaxFailedLogins, ct);
                throw new AuthFailedException("Invalid authenticator code.");
            }
            nextRecovery = op.RecoveryHashes.Where(h => h != candidateHash).ToArray();
        }
        else
        {
            await opsDb.RecordOperatorFailureAsync(op.Id, NowUtc, LockoutDuration, MaxFailedLogins, ct);
            throw new AuthFailedException("Invalid authenticator code.");
        }

        var completingSetup = !op.MfaEnabled || purpose == OpsTokenIssuer.PurposeSetupMfa;
        if (completingSetup)
        {
            var codes = SecureTokens.NewRecoveryCodes();
            plainRecoveryCodes = codes;
            nextRecovery = codes.Select(c => SecureTokens.Hash(SecureTokens.NormaliseRecoveryCode(c))).ToArray();
        }

        await opsDb.CompleteOperatorLoginWithMfaAsync(op.Id, matchedStep, nextRecovery, completingSetup, NowUtc, ct);

        var sessionToken = tokens.IssueSession(op.Id, op.Email, op.Name);
        var expiresIn = Math.Clamp(opsOptions.AccessTokenMinutes, 5, 120) * 60;
        var updatedDto = ToDto(op) with { MfaEnabled = true, LastLoginAt = NowUtc };

        log.LogInformation("Platform operator {Email} authenticated via MFA", op.Email);
        return new OpsAuthSessionResponse("ok", sessionToken, expiresIn, updatedDto, plainRecoveryCodes);
    }

    public async Task<OpsOperatorDto?> GetCurrentOperatorAsync(Guid operatorId, CancellationToken ct)
    {
        var op = await opsDb.FindOperatorByIdAsync(operatorId, ct);
        return op is { IsActive: true } ? ToDto(op) : null;
    }

    public Task<IReadOnlyList<OpsFirmSummary>> SearchFirmsAsync(
        string? query, string? status, string? planCode, int limit, CancellationToken ct) =>
        opsDb.SearchFirmsAsync(query, status, planCode, limit, ct);

    public Task<OpsFirmDetail?> GetFirmDetailAsync(Guid firmId, CancellationToken ct) =>
        opsDb.GetFirmDetailAsync(firmId, ct);

    public async Task<bool> SetFirmPlanAsync(
        OpsIdentity actor, Guid firmId, OpsSetPlanRequest req, IPAddress? ip, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.PlanCode))
            throw new ArgumentException("Plan code is required.", nameof(req));

        var ok = await opsDb.SetFirmPlanAsync(actor.OperatorId, firmId, req.PlanCode, req.ExtendTrialDays, NowUtc, ip, ct);
        if (ok)
        {
            SubscriptionGate.InvalidateFirm(cache, firmId);
            log.LogInformation("Operator {OperatorEmail} set plan={Plan} trialDays={Days} for firm {FirmId}",
                actor.Email, req.PlanCode, req.ExtendTrialDays, firmId);
        }
        return ok;
    }

    public async Task<OpsExtendTrialResponse?> ExtendFirmTrialAsync(
        OpsIdentity actor, Guid firmId, OpsExtendTrialRequest req, IPAddress? ip, CancellationToken ct)
    {
        var newEnd = await opsDb.ExtendFirmTrialAsync(actor.OperatorId, firmId, req.Days, NowUtc, ip, ct);
        if (newEnd is null) return null;

        SubscriptionGate.InvalidateFirm(cache, firmId);
        log.LogInformation("Operator {OperatorEmail} extended trial by {Days}d (until {End:O}) for firm {FirmId}",
            actor.Email, req.Days, newEnd.Value, firmId);
        return new OpsExtendTrialResponse(firmId, newEnd.Value, $"Trial extended until {newEnd.Value:dd MMM yyyy}.");
    }

    public async Task<OpsSuspensionResponse?> SetFirmSuspensionAsync(
        OpsIdentity actor, Guid firmId, bool suspend, string? reason, IPAddress? ip, CancellationToken ct)
    {
        var newStatus = await opsDb.SetFirmSuspensionAsync(actor.OperatorId, firmId, suspend, reason, NowUtc, ip, ct);
        if (newStatus is null) return null;

        SubscriptionGate.InvalidateFirm(cache, firmId);
        log.LogInformation("Operator {OperatorEmail} set firm {FirmId} suspended={Suspend} status={Status}",
            actor.Email, firmId, suspend, newStatus);
        return new OpsSuspensionResponse(firmId, newStatus,
            suspend ? "Firm suspended and locked out of writes." : $"Firm restored to '{newStatus}'.");
    }

    public async Task<OpsActionMessageResponse?> ResetUserMfaAsync(
        OpsIdentity actor, Guid firmId, Guid userId, IPAddress? ip, CancellationToken ct)
    {
        var target = await opsDb.ResetUserMfaAsync(actor.OperatorId, firmId, userId, NowUtc, ip, ct);
        if (target is null) return null;

        await emailSender.SendMfaResetNoticeAsync(target.Email, target.FirmName, $"CaDesk Operator ({actor.Email})", ct);
        log.LogInformation("Operator {OperatorEmail} reset MFA for user {UserEmail} in firm {FirmId}",
            actor.Email, target.Email, firmId);
        return new OpsActionMessageResponse($"MFA reset and sessions revoked for {target.Email}.");
    }

    public async Task<OpsActionMessageResponse?> ResendVerificationAsync(
        OpsIdentity actor, Guid firmId, Guid userId, IPAddress? ip, CancellationToken ct)
    {
        var rawToken = SecureTokens.New();
        var tokenHash = SecureTokens.Hash(rawToken);
        var expiresAt = NowUtc.Add(AuthService.EmailVerificationLifetime);

        var target = await opsDb.IssueEmailVerificationTokenAsync(
            actor.OperatorId, firmId, userId, tokenHash, expiresAt, NowUtc, ip, ct);
        if (target is null) return null;

        await emailSender.SendEmailVerificationAsync(target.Email, target.FirmName, rawToken, ct);
        log.LogInformation("Operator {OperatorEmail} re-sent email verification to {UserEmail} in firm {FirmId}",
            actor.Email, target.Email, firmId);
        return new OpsActionMessageResponse($"Verification email queued for {target.Email}.");
    }

    public Task<IReadOnlyList<OpsProblemReportRow>> ListProblemReportsAsync(
        string? status, int limit, CancellationToken ct) =>
        opsDb.ListProblemReportsAsync(status, limit, ct);

    public async Task<bool> UpdateProblemReportStatusAsync(
        OpsIdentity actor, Guid reportId, OpsProblemReportStatusRequest req, IPAddress? ip, CancellationToken ct)
    {
        var firmId = await opsDb.UpdateProblemReportStatusAsync(actor.OperatorId, reportId, req.Status, NowUtc, ip, ct);
        if (firmId is null) return false;
        log.LogInformation("Operator {OperatorEmail} marked problem report {ReportId} as {Status}",
            actor.Email, reportId, req.Status);
        return true;
    }

    private static OpsOperatorDto ToDto(PlatformOperatorRecord op) =>
        new(op.Id, op.Email, op.Name, op.MfaEnabled, op.LastLoginAt);
}
