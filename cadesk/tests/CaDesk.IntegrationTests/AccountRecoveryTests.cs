using System.Net;
using System.Net.Http.Json;
using System.Text;
using CaDesk.Api.Audit;
using CaDesk.Api.Auth;
using CaDesk.Api.Ops;
using CaDesk.Api.Users;
using CaDesk.Application.Clients;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CaDesk.IntegrationTests;

/// <summary>Sprint 74.1-74.3: forgot password, sign-up email verification gate, and MFA recovery.</summary>
public sealed class AccountRecoveryTests : IClassFixture<ApiFactory>, IDisposable
{
    private readonly ApiFactory _api;

    public AccountRecoveryTests(ApiFactory api)
    {
        _api = api;
        _api.Clock.Offset = TimeSpan.Zero;
    }

    public void Dispose() => _api.Clock.Offset = TimeSpan.Zero;

    private DevEmailMailbox Mailbox => _api.Services.GetRequiredService<DevEmailMailbox>();

    private static MultipartFormDataContent ValidClientCsv()
    {
        const string csv = "Name,Entity type,PAN,Email\r\nMalabar Export Pvt Ltd,Company,AAACA1234F,tax@malabar.example\r\n";
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new("text/csv");
        return new MultipartFormDataContent { { file, "file", "clients.csv" } };
    }

    // ------------------------------------------------------------------ 74.1 Forgot password

    [Fact]
    public async Task Forgot_password_returns_identical_response_for_existing_and_unknown_emails()
    {
        var u = await _api.SignUpAsync("Forgot Same Co");
        var unknownEmail = $"nobody-{Guid.NewGuid():N}@test.example";

        var knownRes = await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(u.Email));
        var unknownRes = await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(unknownEmail));

        Assert.Equal(HttpStatusCode.OK, knownRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unknownRes.StatusCode);

        var knownBody = await knownRes.Content.ReadFromJsonAsync<EmailActionResponse>();
        var unknownBody = await unknownRes.Content.ReadFromJsonAsync<EmailActionResponse>();
        Assert.Equal(knownBody!.Message, unknownBody!.Message);
        Assert.NotEmpty(Mailbox.ForRecipient(u.Email));
        Assert.Empty(Mailbox.ForRecipient(unknownEmail));
    }

    [Fact]
    public async Task Password_reset_link_works_once_invalidates_prior_token_and_audits_and_logs()
    {
        var u = await _api.SignUpAsync("Reset Once Co");
        await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(u.Email));
        var firstMail = Mailbox.ForRecipient(u.Email).First(m => m.ActionUrl?.Contains("?reset=") == true);
        var firstToken = firstMail.Token!;

        // Requesting a second reset keeps only one open token per user and supersedes the first
        await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(u.Email));
        var latestMail = Mailbox.ForRecipient(u.Email).First(m => m.ActionUrl?.Contains("?reset=") == true);
        var secondToken = latestMail.Token!;
        Assert.NotEqual(firstToken, secondToken);

        // First superseded token is refused
        var superseded = await _api.Raw().PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(firstToken, "Brand-New-Pass-88"));
        Assert.Equal(HttpStatusCode.Gone, superseded.StatusCode);

        // Second token completes reset once
        var reset = await _api.Raw().PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(secondToken, "Brand-New-Pass-88"));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        // Old password no longer works; new password does
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _api.Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(u.Email, ApiFactory.Password, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await _api.Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(u.Email, "Brand-New-Pass-88", null))).StatusCode);

        // Reusing the same reset link is refused
        var reuse = await _api.Raw().PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(secondToken, "Another-New-Pass-99"));
        Assert.Equal(HttpStatusCode.Gone, reuse.StatusCode);

        // Login events + audit logs both record password_reset
        var partner = _api.WithToken(u.AccessToken);
        var events = await partner.GetFromJsonAsync<List<LoginEventItem>>("/api/login-events");
        Assert.Contains(events!, e => e.Succeeded && e.Reason == "password_reset");

        var audits = (await partner.GetFromJsonAsync<AuditPage>($"/api/audit-logs?entity=users&entityId={u.UserId}"))!.Items;
        Assert.Contains(audits, a => a.NewValues?.ToString()?.Contains("password_reset") == true);
    }

    [Fact]
    public async Task Password_reset_link_expires_after_30_minutes()
    {
        var u = await _api.SignUpAsync("Reset Expiry Co");
        await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(u.Email));
        var token = Mailbox.ForRecipient(u.Email).First(m => m.ActionUrl?.Contains("?reset=") == true).Token!;

        _api.Clock.Offset += AuthService.PasswordResetLifetime + TimeSpan.FromMinutes(1);
        var expired = await _api.Raw().PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(token, "After-Expiry-Pass-99"));
        Assert.Equal(HttpStatusCode.Gone, expired.StatusCode);
    }

    [Fact]
    public async Task Password_reset_revokes_all_active_refresh_tokens()
    {
        var u = await _api.SignUpAsync("Revoke Sessions Co");
        var secondLogin = await _api.Raw().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(u.Email, ApiFactory.Password, null));
        secondLogin.EnsureSuccessStatusCode();
        var secondRefresh = TestData.RefreshCookie(secondLogin)!;

        await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(u.Email));
        var token = Mailbox.ForRecipient(u.Email).First(m => m.ActionUrl?.Contains("?reset=") == true).Token!;
        var reset = await _api.Raw().PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(token, "Revoke-Check-Pass-99"));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _api.Raw().SendAsync(TestData.WithRefreshCookie("/api/auth/refresh", u.RefreshToken))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _api.Raw().SendAsync(TestData.WithRefreshCookie("/api/auth/refresh", secondRefresh))).StatusCode);
    }

    [Fact]
    public async Task Forgot_password_rate_limits_per_email_equally()
    {
        var existing = await _api.SignUpAsync("Throttle Co");
        var unknown = $"throttle-{Guid.NewGuid():N}@test.example";

        for (var i = 0; i < AuthService.ForgotPasswordEmailLimit; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(existing.Email))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(unknown))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(existing.Email))).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await _api.Raw().PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(unknown))).StatusCode);
    }

    // ------------------------------------------------------------------ 74.2 Email verification

    [Fact]
    public async Task Unverified_partner_cannot_invite_or_import_clients_until_email_verified()
    {
        var u = await _api.SignUpAsync("Verify Gate Co", verifyEmail: false);
        var client = _api.WithToken(u.AccessToken);

        var meBefore = await client.GetFromJsonAsync<UserProfile>("/api/auth/me");
        Assert.False(meBefore!.EmailVerified);

        var roles = await client.GetFromJsonAsync<List<RoleItem>>("/api/roles");
        var staffRole = roles!.Single(r => r.Name == "Staff");

        // Inviting team members is blocked with 403
        var inviteBlocked = await client.PostAsJsonAsync("/api/invitations",
            new InviteRequest($"{Guid.NewGuid():N}@staff.example", "Staff", staffRole.Id));
        Assert.Equal(HttpStatusCode.Forbidden, inviteBlocked.StatusCode);

        // Bulk client import is blocked with 403
        var importBlocked = await client.PostAsync("/api/clients/import/commit", ValidClientCsv());
        Assert.Equal(HttpStatusCode.Forbidden, importBlocked.StatusCode);

        // Verify via emailed single-use token
        var verifyMail = Mailbox.ForRecipient(u.Email).First(m => m.ActionUrl?.Contains("?verify=") == true);
        var verifyRes = await _api.Raw().PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(verifyMail.Token!));
        Assert.Equal(HttpStatusCode.OK, verifyRes.StatusCode);

        // Reusing verification token fails
        var reuseRes = await _api.Raw().PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(verifyMail.Token!));
        Assert.Equal(HttpStatusCode.Gone, reuseRes.StatusCode);

        var meAfter = await client.GetFromJsonAsync<UserProfile>("/api/auth/me");
        Assert.True(meAfter!.EmailVerified);

        // Both invite and import now succeed
        var inviteOk = await client.PostAsJsonAsync("/api/invitations",
            new InviteRequest($"{Guid.NewGuid():N}@staff.example", "Staff", staffRole.Id));
        Assert.Equal(HttpStatusCode.OK, inviteOk.StatusCode);

        var importOk = await client.PostAsync("/api/clients/import/commit", ValidClientCsv());
        Assert.Equal(HttpStatusCode.OK, importOk.StatusCode);
        var imported = await importOk.Content.ReadFromJsonAsync<ImportResult>();
        Assert.Equal(1, imported!.Created);
    }

    [Fact]
    public async Task Resend_verification_rotates_token_and_is_rate_limited()
    {
        var u = await _api.SignUpAsync("Resend Co", verifyEmail: false);
        var c = _api.WithToken(u.AccessToken);
        var initialToken = Mailbox.ForRecipient(u.Email).First(m => m.ActionUrl?.Contains("?verify=") == true).Token!;

        for (var i = 0; i < AuthService.ResendVerificationEmailLimit; i++)
            Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/auth/resend-verification", null)).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsync("/api/auth/resend-verification", null)).StatusCode);

        // Initial token was superseded by latest resend
        Assert.Equal(HttpStatusCode.Gone,
            (await _api.Raw().PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(initialToken))).StatusCode);

        var latestToken = Mailbox.ForRecipient(u.Email).First(m => m.ActionUrl?.Contains("?verify=") == true).Token!;
        Assert.Equal(HttpStatusCode.OK,
            (await _api.Raw().PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(latestToken))).StatusCode);
    }

    // ------------------------------------------------------------------ 74.3 MFA recovery

    [Fact]
    public async Task Partner_can_reset_staff_mfa_and_it_is_audited_and_emailed()
    {
        var firm = await _api.SignUpAsync("MFA Reset Co");
        var partner = _api.WithToken(firm.AccessToken);
        var roles = await partner.GetFromJsonAsync<List<RoleItem>>("/api/roles");
        var staffRole = roles!.Single(r => r.Name == "Staff");

        var staffEmail = $"{Guid.NewGuid():N}@staff.example";
        var invRes = await partner.PostAsJsonAsync("/api/invitations", new InviteRequest(staffEmail, "Staff One", staffRole.Id));
        invRes.EnsureSuccessStatusCode();
        var inv = (await invRes.Content.ReadFromJsonAsync<InviteCreated>())!;

        var acceptRes = await _api.Raw().PostAsJsonAsync("/api/auth/accept-invite",
            new AcceptInviteRequest(inv.InviteToken, "Staff One", "Staff-Strong-Pass-99"));
        acceptRes.EnsureSuccessStatusCode();
        var staffAuth = (await acceptRes.Content.ReadFromJsonAsync<AuthResult>())!;
        var staffClient = _api.WithToken(staffAuth.AccessToken!);

        // Staff enables MFA
        var setup = (await (await staffClient.PostAsync("/api/auth/mfa/setup", null)).Content.ReadFromJsonAsync<MfaSetupResult>())!;
        var code = Totp.Code(Base32.Decode(setup.Secret), Totp.CurrentStep(_api.Clock.GetUtcNow()));
        var enable = await staffClient.PostAsJsonAsync("/api/auth/mfa/enable", new MfaCodeRequest(code));
        enable.EnsureSuccessStatusCode();

        // Login requires MFA before reset
        var beforeLogin = await (await _api.Raw().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(staffEmail, "Staff-Strong-Pass-99", null))).Content.ReadFromJsonAsync<AuthResult>();
        Assert.Equal(AuthStatus.MfaRequired, beforeLogin!.Status);

        // Staff cannot self-reset via partner admin endpoint
        Assert.Equal(HttpStatusCode.Forbidden,
            (await staffClient.PostAsync($"/api/users/{staffAuth.User!.Id}/mfa/reset", null)).StatusCode);

        // Partner resets Staff MFA
        var resetRes = await partner.PostAsync($"/api/users/{staffAuth.User!.Id}/mfa/reset", null);
        Assert.Equal(HttpStatusCode.NoContent, resetRes.StatusCode);

        // Staff can now sign in with password alone
        var afterLogin = await (await _api.Raw().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(staffEmail, "Staff-Strong-Pass-99", null))).Content.ReadFromJsonAsync<AuthResult>();
        Assert.Equal(AuthStatus.Ok, afterLogin!.Status);
        Assert.False(afterLogin.User!.MfaEnabled);

        // Audited + emailed to staff
        var audits = (await partner.GetFromJsonAsync<AuditPage>($"/api/audit-logs?entity=user_mfa&entityId={staffAuth.User!.Id}"))!.Items;
        Assert.Contains(audits, a => a.Action == "revoke" && a.NewValues?.ToString()?.Contains("mfa_reset") == true);
        Assert.Contains(Mailbox.ForRecipient(staffEmail), m => m.Subject.Contains("Two-step sign-in", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Ops_cli_reset_mfa_clears_sole_partner_mfa_and_writes_audit_log()
    {
        var firm = await _api.SignUpAsync("Ops MFA Co");
        var partner = _api.WithToken(firm.AccessToken);

        var setup = (await (await partner.PostAsync("/api/auth/mfa/setup", null)).Content.ReadFromJsonAsync<MfaSetupResult>())!;
        var code = Totp.Code(Base32.Decode(setup.Secret), Totp.CurrentStep(_api.Clock.GetUtcNow()));
        (await partner.PostAsJsonAsync("/api/auth/mfa/enable", new MfaCodeRequest(code))).EnsureSuccessStatusCode();

        var mfaLogin = await (await _api.Raw().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(firm.Email, ApiFactory.Password, null))).Content.ReadFromJsonAsync<AuthResult>();
        Assert.Equal(AuthStatus.MfaRequired, mfaLogin!.Status);

        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:App"] = ApiFactory.AppCs,
                ["ConnectionStrings:Owner"] = ApiFactory.OwnerCs,
            })
            .Build();

        var exitCode = await OpsCli.RunAsync(["ops", "reset-mfa", "--firm", firm.FirmId.ToString(), "--email", firm.Email], cfg);
        Assert.Equal(0, exitCode);

        var afterLogin = await (await _api.Raw().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(firm.Email, ApiFactory.Password, null))).Content.ReadFromJsonAsync<AuthResult>();
        Assert.Equal(AuthStatus.Ok, afterLogin!.Status);

        var audits = (await _api.WithToken(afterLogin.AccessToken!).GetFromJsonAsync<AuditPage>(
            $"/api/audit-logs?entity=user_mfa&entityId={firm.UserId}"))!.Items;
        Assert.Contains(audits, a => a.Action == "revoke" && a.NewValues?.ToString()?.Contains("mfa_reset_ops") == true);
    }
}
