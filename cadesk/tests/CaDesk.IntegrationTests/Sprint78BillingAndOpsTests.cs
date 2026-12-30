using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CaDesk.Api.Auth;
using CaDesk.Api.Endpoints;
using CaDesk.Api.Ops;
using CaDesk.Api.Subscriptions;
using CaDesk.Application.Billing;
using CaDesk.Application.Clients;
using CaDesk.Application.Subscriptions;
using CaDesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CaDesk.IntegrationTests;

/// <summary>
/// Sprint 78.1–78.4 end-to-end integration tests:
/// - Self-serve Razorpay checkout + idempotent platform webhook + sequential GST invoice PDF & email
/// - Trial expiry 402 read-only enforcement, 7/3/1-day reminder job idempotency, downgrade over-cap gating
/// - Isolated /ops console: IP CIDR allowlist, two-step TOTP MFA + lockout, audited cross-firm actions
/// </summary>
public sealed class Sprint78BillingAndOpsTests : IClassFixture<ApiFactory>, IDisposable
{
    private const string PlatformWebhookSecret = "whsec_cadesk_platform_test_78";
    private const string SupplierGstin = "32AAACC1234D1ZL";

    private readonly ApiFactory _api;

    public Sprint78BillingAndOpsTests(ApiFactory api)
    {
        _api = api;
        _api.Clock.Offset = TimeSpan.Zero;
    }

    public void Dispose() => _api.Clock.Offset = TimeSpan.Zero;

    private sealed class StubRazorpayClient : IRazorpayClient
    {
        private int _seq;
        public List<PaymentLinkRequest> Requests { get; } = [];
        public string? LastLinkId { get; private set; }

        public Task<PaymentLinkCreated> CreatePaymentLinkAsync(
            RazorpayCredentials credentials, PaymentLinkRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            var n = Interlocked.Increment(ref _seq);
            var linkId = $"plink_sub_{n}_{Guid.NewGuid():N}"[..24];
            LastLinkId = linkId;
            return Task.FromResult(new PaymentLinkCreated(linkId, $"https://rzp.io/i/{linkId}", "created"));
        }

        public Task<PaymentLinkState> FetchPaymentLinkAsync(RazorpayCredentials credentials, string linkId, CancellationToken ct) =>
            Task.FromResult(new PaymentLinkState(linkId, "created", 0, "INR", null, null, null));
    }

    private static string SignWebhook(string rawBody, string secret) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(rawBody)));

    private static string ExtractLinkIdFromUrl(string? paymentUrl) =>
        paymentUrl!.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();

    private static HttpClient WithBearer(HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static string MakeValidGstin(string first14)
    {
        const string base36 = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var sum = 0;
        for (var i = 0; i < 14; i++)
        {
            var v = base36.IndexOf(first14[i]);
            var product = v * (i % 2 == 0 ? 1 : 2);
            sum += product / 36 + product % 36;
        }
        return first14 + base36[(36 - sum % 36) % 36];
    }

    private static SaveClientRequest SampleClientRequest(string name) =>
        new(null, name, null, null, "Company", new Dictionary<string, string> { ["PAN"] = "AAACA1234F" }, null, null, null, null);

    private static async Task<SignedUp> SignUpOnAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string firmName, string plan = "STARTER")
    {
        var email = $"{Guid.NewGuid():N}@s78.example";
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        var res = await client.PostAsJsonAsync("/api/auth/signup",
            new SignUpRequest($"{firmName} {Guid.NewGuid():N}"[..22], "IN", "CA Partner", email, ApiFactory.Password));
        res.EnsureSuccessStatusCode();
        var body = (await res.Content.ReadFromJsonAsync<AuthResult>())!;

        await using var conn = new Npgsql.NpgsqlConnection(ApiFactory.OwnerCs);
        await conn.OpenAsync();
        await using (var ucmd = new Npgsql.NpgsqlCommand("update users set email_verified_at = now() where id = @uid", conn))
        {
            ucmd.Parameters.AddWithValue("uid", body.User!.Id);
            await ucmd.ExecuteNonQueryAsync();
        }
        if (plan != "STARTER")
        {
            await using var pcmd = new Npgsql.NpgsqlCommand("update firms set plan_code = @plan where id = @id", conn);
            pcmd.Parameters.AddWithValue("plan", plan);
            pcmd.Parameters.AddWithValue("id", body.User!.FirmId);
            await pcmd.ExecuteNonQueryAsync();
        }
        return new SignedUp(body.User!.FirmId, body.User.Id, email, body.AccessToken!, TestData.RefreshCookie(res)!);
    }

    // ------------------------------------------------------------------ 78.1 & 78.2

    [Fact]
    public async Task Self_serve_razorpay_checkout_webhook_gst_invoice_pdf_and_email_work_end_to_end()
    {
        var stubRazorpay = new StubRazorpayClient();
        using var factory = _api.WithWebHostBuilder(b =>
        {
            b.UseSetting("Subscriptions:EnforceExpiry", "true");
            b.UseSetting("Subscriptions:Supplier:Name", "CaDesk Technologies Pvt. Ltd.");
            b.UseSetting("Subscriptions:Supplier:Gstin", SupplierGstin);
            b.UseSetting("Subscriptions:Supplier:Address", "Infopark Phase II, Kochi, Kerala 682042");
            b.UseSetting("Subscriptions:Razorpay:KeyId", "rzp_test_78");
            b.UseSetting("Subscriptions:Razorpay:KeySecret", "rzp_secret_78");
            b.UseSetting("Subscriptions:Razorpay:WebhookSecret", PlatformWebhookSecret);
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IRazorpayClient>();
                s.AddSingleton<IRazorpayClient>(stubRazorpay);
            });
        });

        var keralaFirm = await SignUpOnAsync(factory, "Kochi Audit LLP");
        var mahaFirm = await SignUpOnAsync(factory, "Mumbai Tax Co");
        var keralaHttp = WithBearer(factory.CreateClient(), keralaFirm.AccessToken);
        var mahaHttp = WithBearer(factory.CreateClient(), mahaFirm.AccessToken);

        // Invalid GSTIN must be rejected with 400
        var badGstinRes = await keralaHttp.PostAsJsonAsync("/api/subscriptions/upgrade",
            new UpgradePlanRequest("GROWTH", "Monthly", "Razorpay", "NOT-A-GSTIN"));
        Assert.Equal(HttpStatusCode.BadRequest, badGstinRes.StatusCode);

        // Intra-state Kerala GSTIN -> CGST (9%) + SGST (9%), Payment Link created, NOT yet active before webhook
        var keralaUp = await keralaHttp.PostAsJsonAsync("/api/subscriptions/upgrade",
            new UpgradePlanRequest("GROWTH", "Monthly", "Razorpay", "32AAACB1234F1ZI"));
        keralaUp.EnsureSuccessStatusCode();
        var keralaRes = (await keralaUp.Content.ReadFromJsonAsync<UpgradePlanResponseDto>())!;
        Assert.True(keralaRes.CheckoutReady);
        Assert.Equal("CheckoutReady", keralaRes.Status);
        Assert.NotNull(keralaRes.PaymentUrl);
        Assert.NotNull(keralaRes.InvoiceId);
        Assert.True(keralaRes.CgstAmount > 0m);
        Assert.Equal(keralaRes.CgstAmount, keralaRes.SgstAmount);
        Assert.Equal(0m, keralaRes.IgstAmount);
        Assert.Matches(@"^CD/\d{4}-\d{2}/\d{4}$", keralaRes.InvoiceNumber);

        var preWebhookStatus = (await keralaHttp.GetFromJsonAsync<SubscriptionStatusDto>("/api/subscriptions/status"))!;
        Assert.Equal("STARTER", preWebhookStatus.PlanTier);

        var linkId1 = ExtractLinkIdFromUrl(keralaRes.PaymentUrl);
        var paymentId1 = $"pay_sub_{Guid.NewGuid():N}"[..24];
        var webhookPayload = $$"""
            {
              "event": "payment_link.paid",
              "payload": {
                "payment_link": { "entity": { "id": "{{linkId1}}" } },
                "payment": { "entity": { "id": "{{paymentId1}}", "amount": 589882, "currency": "INR", "method": "upi" } }
              }
            }
            """;

        // Bad HMAC signature -> 401
        var rawAnon = factory.CreateClient();
        var badSigReq = new HttpRequestMessage(HttpMethod.Post, "/api/subscriptions/webhooks/razorpay")
        {
            Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json")
        };
        badSigReq.Headers.Add("X-Razorpay-Signature", "0000000000000000");
        Assert.Equal(HttpStatusCode.Unauthorized, (await rawAnon.SendAsync(badSigReq)).StatusCode);

        // Valid signed webhook -> activates plan + firms.plan_code + marks invoice Paid + emails PDF
        var validSigReq = new HttpRequestMessage(HttpMethod.Post, "/api/subscriptions/webhooks/razorpay")
        {
            Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json")
        };
        validSigReq.Headers.Add("X-Razorpay-Signature", SignWebhook(webhookPayload, PlatformWebhookSecret));
        var whRes = await rawAnon.SendAsync(validSigReq);
        whRes.EnsureSuccessStatusCode();
        var whBody = await whRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Recorded", whBody.GetProperty("outcome").GetString());

        var postWebhookStatus = (await keralaHttp.GetFromJsonAsync<SubscriptionStatusDto>("/api/subscriptions/status"))!;
        Assert.Equal("GROWTH", postWebhookStatus.PlanTier);
        Assert.Equal("Active", postWebhookStatus.Status);
        Assert.False(postWebhookStatus.IsReadOnly);

        var desks = await keralaHttp.GetFromJsonAsync<JsonElement>("/api/subscriptions/desks");
        Assert.Equal("GROWTH", desks.GetProperty("planTier").GetString());

        // Download Rule 46 GST Tax Invoice PDF
        var pdfRes = await keralaHttp.GetAsync($"/api/subscriptions/invoices/{keralaRes.InvoiceId}/pdf");
        pdfRes.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdfRes.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfRes.Content.ReadAsByteArrayAsync();
        var pdfAscii = Encoding.ASCII.GetString(pdfBytes);
        Assert.StartsWith("%PDF-1.4", pdfAscii);
        Assert.Contains(keralaRes.InvoiceNumber, pdfAscii);
        Assert.Contains("SAC Code: 998311", pdfAscii);

        // Partner received invoice email with attached PDF
        var mailbox = factory.Services.GetRequiredService<DevEmailMailbox>();
        var invoiceEmails = mailbox.ForRecipient(keralaFirm.Email)
            .Where(m => m.Subject.Contains(keralaRes.InvoiceNumber, StringComparison.Ordinal))
            .ToList();
        Assert.Single(invoiceEmails);
        Assert.NotNull(invoiceEmails[0].AttachmentNames);
        Assert.Contains(invoiceEmails[0].AttachmentNames!, n => n.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));

        // Replaying exact webhook is idempotent ("Duplicate") and sends no duplicate email
        var replayReq = new HttpRequestMessage(HttpMethod.Post, "/api/subscriptions/webhooks/razorpay")
        {
            Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json")
        };
        replayReq.Headers.Add("X-Razorpay-Signature", SignWebhook(webhookPayload, PlatformWebhookSecret));
        var replayRes = await rawAnon.SendAsync(replayReq);
        replayRes.EnsureSuccessStatusCode();
        Assert.Equal("Duplicate", (await replayRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("outcome").GetString());
        Assert.Single(mailbox.ForRecipient(keralaFirm.Email),
            m => m.Subject.Contains(keralaRes.InvoiceNumber, StringComparison.Ordinal));

        // Inter-state Maharashtra GSTIN -> IGST (18%), global FY sequence increments monotonically across firms
        var mahaGstin = MakeValidGstin("27AABCU9603R1Z");
        var mahaUp = await mahaHttp.PostAsJsonAsync("/api/subscriptions/upgrade",
            new UpgradePlanRequest("ENTERPRISE", "Annual", "Razorpay", mahaGstin));
        mahaUp.EnsureSuccessStatusCode();
        var mahaRes = (await mahaUp.Content.ReadFromJsonAsync<UpgradePlanResponseDto>())!;
        Assert.Equal(0m, mahaRes.CgstAmount);
        Assert.Equal(0m, mahaRes.SgstAmount);
        Assert.True(mahaRes.IgstAmount > 0m);
        var seq1 = int.Parse(Regex.Match(keralaRes.InvoiceNumber, @"(\d{4})$").Groups[1].Value);
        var seq2 = int.Parse(Regex.Match(mahaRes.InvoiceNumber, @"(\d{4})$").Groups[1].Value);
        Assert.Equal(seq1 + 1, seq2);
    }

    // ------------------------------------------------------------------ 78.3

    [Fact]
    public async Task Trial_expiry_enforces_402_read_only_until_upgrade_and_reminder_job_fires_at_7_3_1_days()
    {
        var stubRazorpay = new StubRazorpayClient();
        using var factory = _api.WithWebHostBuilder(b =>
        {
            b.UseSetting("Subscriptions:EnforceExpiry", "true");
            b.UseSetting("Subscriptions:Razorpay:KeyId", "rzp_test_78");
            b.UseSetting("Subscriptions:Razorpay:KeySecret", "rzp_secret_78");
            b.UseSetting("Subscriptions:Razorpay:WebhookSecret", PlatformWebhookSecret);
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IRazorpayClient>();
                s.AddSingleton<IRazorpayClient>(stubRazorpay);
            });
        });

        var firm = await SignUpOnAsync(factory, "Trial Gate Firm");
        var http = WithBearer(factory.CreateClient(), firm.AccessToken);
        var job = factory.Services.GetRequiredService<SubscriptionLifecycleJob>();
        var mailbox = factory.Services.GetRequiredService<DevEmailMailbox>();

        // Active trial allows reads & writes
        var createWhileActive = await http.PostAsJsonAsync("/api/clients", SampleClientRequest("Active Client"));
        Assert.Equal(HttpStatusCode.Created, createWhileActive.StatusCode);

        // Day 7 before expiry -> 7d reminder sent once
        _api.Clock.Offset = TimeSpan.FromDays(7);
        await job.RunTrialRemindersAsync();
        Assert.Single(mailbox.ForRecipient(firm.Email), m => m.Subject.Contains("7 days", StringComparison.Ordinal));
        await job.RunTrialRemindersAsync();
        Assert.Single(mailbox.ForRecipient(firm.Email), m => m.Subject.Contains("7 days", StringComparison.Ordinal));

        // Day 3 before expiry -> 3d reminder sent once
        _api.Clock.Offset = TimeSpan.FromDays(11);
        await job.RunTrialRemindersAsync();
        Assert.Single(mailbox.ForRecipient(firm.Email), m => m.Subject.Contains("3 days", StringComparison.Ordinal));

        // Day 1 before expiry -> 1d reminder sent once
        _api.Clock.Offset = TimeSpan.FromDays(13);
        await job.RunTrialRemindersAsync();
        Assert.Single(mailbox.ForRecipient(firm.Email), m => m.Subject.Contains("tomorrow", StringComparison.Ordinal));

        // Past trial expiry (day 15): expired trial users can still sign in fresh, GETs stay 200, writes return 402, upgrade stays allowed!
        _api.Clock.Offset = TimeSpan.FromDays(15);
        await job.RunTrialRemindersAsync(); // no post-expiry reminder noise

        var loginAtDay15 = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(firm.Email, ApiFactory.Password, firm.FirmId));
        loginAtDay15.EnsureSuccessStatusCode();
        var freshToken = (await loginAtDay15.Content.ReadFromJsonAsync<AuthResult>())!.AccessToken!;
        http = WithBearer(factory.CreateClient(), freshToken);

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/clients")).StatusCode);

        var desks = await http.GetFromJsonAsync<JsonElement>("/api/subscriptions/desks");
        Assert.True(desks.GetProperty("isReadOnly").GetBoolean());

        var blockedWrite = await http.PostAsJsonAsync("/api/clients", SampleClientRequest("Blocked Expired Client"));
        Assert.Equal(HttpStatusCode.PaymentRequired, blockedWrite.StatusCode);

        // Upgrade remains accessible while read-only, then signed webhook immediately restores write access
        var upRes = (await (await http.PostAsJsonAsync("/api/subscriptions/upgrade",
            new UpgradePlanRequest("STARTER", "Monthly", "Razorpay", null))).Content.ReadFromJsonAsync<UpgradePlanResponseDto>())!;
        var linkId = ExtractLinkIdFromUrl(upRes.PaymentUrl);
        var unlockPayId = $"pay_sub_{Guid.NewGuid():N}"[..24];
        var whPayload = $$"""
            {
              "event": "payment_link.paid",
              "payload": {
                "payment_link": { "entity": { "id": "{{linkId}}" } },
                "payment": { "entity": { "id": "{{unlockPayId}}", "amount": 176882, "currency": "INR", "method": "upi" } }
              }
            }
            """;
        var whReq = new HttpRequestMessage(HttpMethod.Post, "/api/subscriptions/webhooks/razorpay")
        {
            Content = new StringContent(whPayload, Encoding.UTF8, "application/json")
        };
        whReq.Headers.Add("X-Razorpay-Signature", SignWebhook(whPayload, PlatformWebhookSecret));
        (await factory.CreateClient().SendAsync(whReq)).EnsureSuccessStatusCode();

        var afterUnlock = await http.PostAsJsonAsync("/api/clients", SampleClientRequest("Unlocked After Payment"));
        Assert.Equal(HttpStatusCode.Created, afterUnlock.StatusCode);
    }

    [Fact]
    public async Task Downgrade_keeps_existing_clients_readable_while_blocking_additions_over_lower_cap()
    {
        var firm = await _api.SignUpAsync("Downgrade Co", plan: "ENTERPRISE");
        var http = _api.WithToken(firm.AccessToken);

        // Ensure a Subscription row on ENTERPRISE & seed 100 SQL clients + 1 API client (Starter cap is 100)
        (await http.GetAsync("/api/subscriptions/status")).EnsureSuccessStatusCode();
        await using (var conn = new Npgsql.NpgsqlConnection(ApiFactory.OwnerCs))
        {
            await conn.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand("""
                insert into clients (id, firm_id, code, name, country_code, entity_type, tax_ids)
                select gen_random_uuid(), @firm, 'DG-' || lpad(g::text, 3, '0'), 'Downgrade Client ' || g, 'IN', 'Company', '{"PAN":"AAACA1234F"}'::jsonb
                from generate_series(1, 100) as g
                """, conn);
            cmd.Parameters.AddWithValue("firm", firm.FirmId);
            await cmd.ExecuteNonQueryAsync();
        }
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/clients", SampleClientRequest("Client 101"))).StatusCode);

        // Explicitly downgrade from ENTERPRISE to STARTER
        var downRes = await http.PostAsJsonAsync("/api/subscriptions/downgrade", new DowngradePlanRequest("STARTER"));
        downRes.EnsureSuccessStatusCode();
        var status = (await downRes.Content.ReadFromJsonAsync<SubscriptionStatusDto>())!;
        Assert.Equal("STARTER", status.PlanTier);
        Assert.True(status.IsOverClientLimit);
        Assert.Equal(101, status.CurrentClientsCount);

        // Trying to "downgrade" upward (STARTER -> GROWTH) fails cleanly with 400
        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PostAsJsonAsync("/api/subscriptions/downgrade", new DowngradePlanRequest("GROWTH"))).StatusCode);

        var desks = await http.GetFromJsonAsync<JsonElement>("/api/subscriptions/desks");
        Assert.True(desks.GetProperty("isOverClientLimit").GetBoolean());

        // Existing clients stay readable, but creating client #102 is blocked
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/clients")).StatusCode);
        var blockedAdd = await http.PostAsJsonAsync("/api/clients", SampleClientRequest("Client 102 Over Limit"));
        Assert.Equal(HttpStatusCode.Forbidden, blockedAdd.StatusCode);
    }

    // ------------------------------------------------------------------ 78.4

    [Fact]
    public async Task Operator_console_enforces_ip_allowlist_and_tenant_jwt_isolation()
    {
        using var restrictedFactory = _api.WithWebHostBuilder(b =>
            b.UseSetting("Ops:AllowedCidrs", "203.0.113.10/32"));

        // Requests outside configured CIDR (including TestServer null IP) get 403
        var blockedRes = await restrictedFactory.CreateClient().PostAsJsonAsync("/api/ops/auth/login",
            new OpsLoginRequest("nobody@cadesk.in", "Correct-Horse-42"));
        Assert.Equal(HttpStatusCode.Forbidden, blockedRes.StatusCode);

        // Firm JWT (aud: cadesk-api) must be rejected by /api/ops/firms
        var firmClient = _api.WithToken(_api.FirmA.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await firmClient.GetAsync("/api/ops/firms")).StatusCode);
    }

    [Fact]
    public async Task Operator_cli_two_step_mfa_lockout_and_audited_cross_firm_support_work_end_to_end()
    {
        var opEmail = $"ops-{Guid.NewGuid():N}@cadesk.in";
        const string opPass = "Ops-Strong-Secret-78!";

        var cliConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Owner"] = ApiFactory.OwnerCs,
                ["ConnectionStrings:App"] = ApiFactory.AppCs
            })
            .Build();
        Assert.Equal(0, await OpsCli.RunAsync(
            ["ops", "create-operator", "--email", opEmail, "--name", "Support Lead", "--password", opPass], cliConfig));

        var raw = _api.Raw();

        // 5 wrong passwords trigger lockout; 6th attempt with right password fails until 15-min lockout passes
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await raw.PostAsJsonAsync("/api/ops/auth/login", new OpsLoginRequest(opEmail, "wrong-password"))).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await raw.PostAsJsonAsync("/api/ops/auth/login", new OpsLoginRequest(opEmail, opPass))).StatusCode);

        _api.Clock.Offset = TimeSpan.FromMinutes(16);
        var loginRes = await raw.PostAsJsonAsync("/api/ops/auth/login", new OpsLoginRequest(opEmail, opPass));
        loginRes.EnsureSuccessStatusCode();
        var challenge = (await loginRes.Content.ReadFromJsonAsync<OpsLoginResponse>())!;
        Assert.Equal("mfa_setup_required", challenge.Status);
        Assert.False(string.IsNullOrWhiteSpace(challenge.Secret));

        var code = Totp.Code(Base32.Decode(challenge.Secret!), Totp.CurrentStep(_api.Clock.GetUtcNow()));
        var mfaRes = await raw.PostAsJsonAsync("/api/ops/auth/verify-mfa", new OpsMfaVerifyRequest(challenge.MfaToken, code));
        mfaRes.EnsureSuccessStatusCode();
        var session = (await mfaRes.Content.ReadFromJsonAsync<OpsAuthSessionResponse>())!;
        Assert.Equal("ok", session.Status);
        Assert.True(session.Operator.MfaEnabled);
        Assert.NotNull(session.RecoveryCodes);
        Assert.Equal(8, session.RecoveryCodes!.Count);

        var opsHttp = _api.WithToken(session.AccessToken);

        // Prepare a target firm + open problem report + user with unverified email
        var targetFirm = await _api.SignUpAsync("Ops Target Co", plan: "STARTER", verifyEmail: false);
        var targetClient = _api.WithToken(targetFirm.AccessToken);
        var reportCreate = await targetClient.PostAsJsonAsync("/api/problem-reports", new
        {
            kind = "crash",
            message = "Test crash in reconciliation view",
            page = "gst-recon",
            detail = "NullReferenceException simulated"
        });
        reportCreate.EnsureSuccessStatusCode();

        // /api/ops/firms search & detail
        var meRes = await opsHttp.GetAsync("/api/ops/auth/me");
        meRes.EnsureSuccessStatusCode();
        var foundFirms = (await opsHttp.GetFromJsonAsync<List<OpsFirmSummary>>($"/api/ops/firms?q={Uri.EscapeDataString("Ops Target")}"))!;
        Assert.Contains(foundFirms, f => f.Id == targetFirm.FirmId);

        var detail = (await opsHttp.GetFromJsonAsync<OpsFirmDetail>($"/api/ops/firms/{targetFirm.FirmId}"))!;
        Assert.Equal("STARTER", detail.Summary.PlanCode);
        Assert.Single(detail.Users);

        // Set plan to GROWTH & extend trial
        (await opsHttp.PostAsJsonAsync($"/api/ops/firms/{targetFirm.FirmId}/set-plan",
            new OpsSetPlanRequest("GROWTH"))).EnsureSuccessStatusCode();
        (await opsHttp.PostAsJsonAsync($"/api/ops/firms/{targetFirm.FirmId}/extend-trial",
            new OpsExtendTrialRequest(10))).EnsureSuccessStatusCode();

        var afterPlan = await targetClient.GetFromJsonAsync<JsonElement>("/api/subscriptions/desks");
        Assert.Equal("GROWTH", afterPlan.GetProperty("planTier").GetString());

        // Suspend -> blocked, Unsuspend -> restored
        (await opsHttp.PostAsJsonAsync($"/api/ops/firms/{targetFirm.FirmId}/suspend",
            new OpsSuspendRequest("Billing review"))).EnsureSuccessStatusCode();
        var suspendedDesks = await targetClient.GetFromJsonAsync<JsonElement>("/api/subscriptions/desks");
        Assert.True(suspendedDesks.GetProperty("isReadOnly").GetBoolean());

        (await opsHttp.PostAsJsonAsync($"/api/ops/firms/{targetFirm.FirmId}/unsuspend",
            new OpsSuspendRequest("Resolved"))).EnsureSuccessStatusCode();
        var unsuspendedDesks = await targetClient.GetFromJsonAsync<JsonElement>("/api/subscriptions/desks");
        Assert.False(unsuspendedDesks.GetProperty("isReadOnly").GetBoolean());

        // Resend verification & reset 2FA
        (await opsHttp.PostAsync($"/api/ops/firms/{targetFirm.FirmId}/users/{targetFirm.UserId}/resend-verification", null))
            .EnsureSuccessStatusCode();
        (await opsHttp.PostAsync($"/api/ops/firms/{targetFirm.FirmId}/users/{targetFirm.UserId}/reset-mfa", null))
            .EnsureSuccessStatusCode();

        var mailbox = _api.Services.GetRequiredService<DevEmailMailbox>();
        Assert.Contains(mailbox.ForRecipient(targetFirm.Email), m => m.Subject.Contains("Verify your email", StringComparison.Ordinal));
        Assert.Contains(mailbox.ForRecipient(targetFirm.Email), m => m.Subject.Contains("Two-step sign-in was reset", StringComparison.Ordinal));

        // Cross-firm problem reports queue -> mark resolved
        var openReports = (await opsHttp.GetFromJsonAsync<List<OpsProblemReportRow>>("/api/ops/problem-reports?status=open"))!;
        var targetReport = Assert.Single(openReports, r => r.FirmId == targetFirm.FirmId);
        (await opsHttp.PostAsJsonAsync($"/api/ops/problem-reports/{targetReport.Id}/status",
            new OpsProblemReportStatusRequest("resolved"))).EnsureSuccessStatusCode();

        var resolvedReports = (await opsHttp.GetFromJsonAsync<List<OpsProblemReportRow>>("/api/ops/problem-reports?status=resolved"))!;
        Assert.Contains(resolvedReports, r => r.Id == targetReport.Id);

        // Audit logs recorded under platform_admin
        var detailAfter = (await opsHttp.GetFromJsonAsync<OpsFirmDetail>($"/api/ops/firms/{targetFirm.FirmId}"))!;
        Assert.Contains(detailAfter.RecentAudits, a => a.ActorType == "platform_admin" && a.Entity == "firms");
        Assert.Contains(detailAfter.RecentAudits, a => a.ActorType == "platform_admin" && a.Entity == "user_mfa" && a.Action == "revoke");
        Assert.Contains(detailAfter.RecentAudits, a => a.ActorType == "platform_admin" && a.Entity == "problem_reports");
    }
}
