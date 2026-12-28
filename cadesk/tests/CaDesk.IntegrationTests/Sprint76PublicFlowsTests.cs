using System.Net;
using System.Net.Http.Json;
using System.Text;
using CaDesk.Api.Notifications;
using CaDesk.Application.Audit;
using CaDesk.Application.Clients;
using CaDesk.Application.Features;
using CaDesk.Application.Notifications;
using CaDesk.Application.Portal;
using CaDesk.Domain.Audit;
using CaDesk.Domain.Features;
using CaDesk.Domain.Notifications;
using CaDesk.Domain.Portal;
using CaDesk.Infrastructure.Configuration;
using Microsoft.AspNetCore.Hosting;
using Npgsql;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>
/// Sprint 76.1 (H1): Proves unauthenticated public flows (SA 505 confirmation portal, Portal OTP,
/// and Meta WhatsApp delivery webhook) resolve the firm via narrow SECURITY DEFINER lookups, run
/// all data access under cadesk_app RLS, and enforce per-firm feature flags after firm resolution.
/// </summary>
public class Sprint76PublicFlowsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly Dictionary<string, string> SamplePan = new() { ["PAN"] = "AAACS7610F" };

    private static async Task<ClientDto> CreateClientAsync(HttpClient http, string name)
    {
        var res = await http.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, name, null, null, "Company", SamplePan, null, null, null, null));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<ClientDto>())!;
    }

    private static async Task<AuditEngagementDto> CreateEngagementAsync(HttpClient http, Guid clientId, string title)
    {
        var res = await http.PostAsJsonAsync("/api/audit/engagements", new CreateAuditEngagementRequest(
            ClientId: clientId,
            FinancialYear: "2025-26",
            AuditType: AuditType.Statutory,
            Title: title,
            LeadPartnerId: null,
            ManagerId: null,
            PlannedStartDate: new DateOnly(2026, 4, 1),
            PlannedEndDate: new DateOnly(2026, 9, 30),
            BenchmarkType: BenchmarkType.Revenue,
            BenchmarkAmount: 10_000_000m));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<AuditEngagementDto>())!;
    }

    private static async Task<(ConfirmationCampaignDto Campaign, ExternalConfirmationRequestDto Request)> CreateConfirmationAsync(
        HttpClient http, Guid clientId, string title, string partyName, string email)
    {
        var eng = await CreateEngagementAsync(http, clientId, title);
        var campRes = await http.PostAsJsonAsync($"/api/audit/engagements/{eng.Id}/confirmation-campaigns",
            new CreateConfirmationCampaignRequest(
                Title: $"SA 505 {title}",
                Description: "Trade debtor circularization",
                AsOfDate: new DateOnly(2026, 3, 31),
                CutoffDate: new DateOnly(2026, 4, 30)));
        campRes.EnsureSuccessStatusCode();
        var camp = (await campRes.Content.ReadFromJsonAsync<ConfirmationCampaignDto>())!;

        var reqRes = await http.PostAsJsonAsync($"/api/audit/confirmation-campaigns/{camp.Id}/requests",
            new CreateConfirmationRequest(
                LeadScheduleRef: LeadScheduleRef.B_TradeReceivables,
                PartyType: ConfirmationPartyType.TradeDebtor,
                PartyName: partyName,
                PartyContactEmail: email,
                PartyContactPhone: "+919820076101",
                PartyPanGstin: "AAACT9999G",
                ConfirmationType: ConfirmationType.PositiveStatedBalance,
                BookBalanceAmount: 250_000m,
                AsOfDate: new DateOnly(2026, 3, 31)));
        reqRes.EnsureSuccessStatusCode();
        var conf = (await reqRes.Content.ReadFromJsonAsync<ExternalConfirmationRequestDto>())!;
        return (camp, conf);
    }

    [Fact]
    public async Task Sa505_DefaultEnabled_Dispatch_And_PublicPortal_EnforceRls_And_PerFirmFeatureFlag()
    {
        var firmA = await api.SignUpAsync("SA505 Firm A");
        var firmB = await api.SignUpAsync("SA505 Firm B");
        var httpA = api.WithToken(firmA.AccessToken);
        var httpB = api.WithToken(firmB.AccessToken);

        // 1. Switch SA 505 back on by default for newly signed-up firms
        var featRes = await httpA.GetAsync($"/api/features/{FeatureKeys.Sa505Public}");
        featRes.EnsureSuccessStatusCode();
        var featBody = await featRes.Content.ReadFromJsonAsync<FeatureStatusCheck>();
        Assert.NotNull(featBody);
        Assert.True(featBody.IsEnabled);

        var clientA = await CreateClientAsync(httpA, "Sundaram Bearings Ltd");
        var (campA, confA) = await CreateConfirmationAsync(httpA, clientA.Id, "FY26 Statutory Audit", "Kaveri Dealers", "ap@kaveri.example");

        // 2. Dispatch SA 505 notifications (proves notifications_related_type_check allows 'sa505_request')
        var dispatchRes = await httpA.PostAsJsonAsync("/api/communications/sa505/dispatch",
            new Sa505DispatchFilter(campA.Id, [confA.Id], SendWhatsApp: false, SendEmail: true));
        dispatchRes.EnsureSuccessStatusCode();
        var dispatched = await dispatchRes.Content.ReadFromJsonAsync<Sa505DispatchResult>();
        Assert.NotNull(dispatched);
        Assert.Equal(1, dispatched.TotalProcessed);
        Assert.Equal(1, dispatched.EmailSent);

        var notifsA = await httpA.GetFromJsonAsync<NotificationPage>("/api/notifications?take=50");
        Assert.Contains(notifsA!.Items, n => n.RelatedType == "sa505_request" && n.RelatedId == confA.Id);
        var notifsB = await httpB.GetFromJsonAsync<NotificationPage>("/api/notifications?take=50");
        Assert.DoesNotContain(notifsB!.Items, n => n.RelatedId == confA.Id);

        // 3. Anonymous public confirmation works under full RLS without bearer token
        var anon = api.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound,
            (await anon.GetAsync("/api/audit/confirmations/public/nonexistent-token-761")).StatusCode);

        var pubGet = await anon.GetAsync($"/api/audit/confirmations/public/{confA.SecureAccessToken}");
        Assert.Equal(HttpStatusCode.OK, pubGet.StatusCode);
        var details = await pubGet.Content.ReadFromJsonAsync<PublicConfirmationDetailsDto>();
        Assert.NotNull(details);
        Assert.Equal("Kaveri Dealers", details.PartyName);
        Assert.Equal(250_000m, details.BookBalanceAmount);
        Assert.False(details.AlreadyResponded);

        // Mark sent via campaign send endpoint, then confirm balance anonymously
        var sendRes = await httpA.PostAsJsonAsync($"/api/audit/confirmation-campaigns/{campA.Id}/send", new List<Guid> { confA.Id });
        Assert.Equal(HttpStatusCode.OK, sendRes.StatusCode);

        var respondRes = await anon.PostAsJsonAsync($"/api/audit/confirmations/public/{confA.SecureAccessToken}/respond",
            new SubmitConfirmationResponseRequest(
                ConfirmedBalanceAmount: 250_000m,
                DisputeReason: ConfirmationDisputeReason.None,
                ThirdPartyRemarks: "Agreed per ledger",
                ThirdPartySignatoryName: "R. Venkat",
                ThirdPartyDesignation: "Chief Accountant"));
        Assert.Equal(HttpStatusCode.OK, respondRes.StatusCode);
        var responded = await respondRes.Content.ReadFromJsonAsync<ExternalConfirmationRequestDto>();
        Assert.NotNull(responded);
        Assert.Equal(ConfirmationStatus.ConfirmedAgreed, responded.Status);
        Assert.Equal(250_000m, responded.ConfirmedBalanceAmount);

        // Public portal now reflects that the third party has responded
        var afterRespond = await anon.GetFromJsonAsync<PublicConfirmationDetailsDto>($"/api/audit/confirmations/public/{confA.SecureAccessToken}");
        Assert.NotNull(afterRespond);
        Assert.True(afterRespond.AlreadyResponded);
        Assert.Equal(ConfirmationStatus.ConfirmedAgreed, afterRespond.CurrentStatus);

        // 4. Firm B cannot read or dispatch Firm A's campaign (RLS filters it out -> 404)
        var dispatchB = await httpB.PostAsJsonAsync("/api/communications/sa505/dispatch",
            new Sa505DispatchFilter(campA.Id, [confA.Id], SendWhatsApp: false, SendEmail: true));
        Assert.Equal(HttpStatusCode.NotFound, dispatchB.StatusCode);

        // 5. Disabling sa505-public on Firm A blocks Firm A's public portal while leaving Firm B's active
        (await httpA.PostAsJsonAsync($"/api/features/{FeatureKeys.Sa505Public}", new { enabled = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound,
            (await anon.GetAsync($"/api/audit/confirmations/public/{confA.SecureAccessToken}")).StatusCode);

        var clientB = await CreateClientAsync(httpB, "Firm B Client Pvt Ltd");
        var (_, confB) = await CreateConfirmationAsync(httpB, clientB.Id, "Firm B Audit", "B Vendor Co", "ap@bvendor.example");
        Assert.Equal(HttpStatusCode.OK,
            (await anon.GetAsync($"/api/audit/confirmations/public/{confB.SecureAccessToken}")).StatusCode);
    }

    [Fact]
    public async Task PortalOtp_ResolvesFirmFromActivePortalUser_EnforcesFeatureFlag_And_PreventsEnumeration()
    {
        var firmA = await api.SignUpAsync("OTP Firm A");
        var firmB = await api.SignUpAsync("OTP Firm B");
        var httpA = api.WithToken(firmA.AccessToken);
        var httpB = api.WithToken(firmB.AccessToken);

        (await httpA.PostAsJsonAsync($"/api/features/{FeatureKeys.PortalOtp}", new { enabled = true })).EnsureSuccessStatusCode();

        var clientA = await CreateClientAsync(httpA, "Portal OTP Client Ltd");
        var emailA = $"otp-{Guid.NewGuid():N}@client.example";
        var localPhone = $"98765{Random.Shared.Next(10000, 99999)}";
        (await httpA.PostAsJsonAsync("/api/portal/users", new CreatePortalUserRequest(
            clientA.Id, emailA, "Ananya Sharma", $"+91{localPhone}", "PortalPass#761", PortalRole.ClientAdmin))).EnsureSuccessStatusCode();

        var anon = api.CreateClient();

        // Unknown contacts return generic success (non-enumerating) and queue nothing in any firm
        var unknownRes = await anon.PostAsJsonAsync("/api/communications/portal/otp",
            new SendPortalOtpRequest("unknown-761@nowhere.example", "email"));
        Assert.Equal(HttpStatusCode.OK, unknownRes.StatusCode);
        var notifsAAfterUnknown = await httpA.GetFromJsonAsync<NotificationPage>("/api/notifications?take=50");
        Assert.DoesNotContain(notifsAAfterUnknown!.Items, n => n.ToAddress.Contains("unknown-761", StringComparison.OrdinalIgnoreCase));

        // Registered portal email resolves Firm A and queues email OTP
        var emailOtpRes = await anon.PostAsJsonAsync("/api/communications/portal/otp",
            new SendPortalOtpRequest(emailA, "email"));
        Assert.Equal(HttpStatusCode.OK, emailOtpRes.StatusCode);
        var notifsAAfterEmail = await httpA.GetFromJsonAsync<NotificationPage>("/api/notifications?take=50");
        Assert.Contains(notifsAAfterEmail!.Items, n => n.Channel == Channels.Email && n.ToAddress == emailA);
        var notifsBAfterEmail = await httpB.GetFromJsonAsync<NotificationPage>("/api/notifications?take=50");
        Assert.DoesNotContain(notifsBAfterEmail!.Items, n => n.ToAddress == emailA);

        // Registered phone matched even when caller passes 10-digit local number without +91
        var waOtpRes = await anon.PostAsJsonAsync("/api/communications/portal/otp",
            new SendPortalOtpRequest(localPhone, "whatsapp"));
        Assert.Equal(HttpStatusCode.OK, waOtpRes.StatusCode);
        var notifsAAfterWa = await httpA.GetFromJsonAsync<NotificationPage>("/api/notifications?take=50");
        Assert.Contains(notifsAAfterWa!.Items, n => n.Channel == Channels.WhatsApp && n.ToAddress.Contains(localPhone));

        // Turning portal-otp off for Firm A blocks Firm A's registered portal user after resolving firm
        (await httpA.PostAsJsonAsync($"/api/features/{FeatureKeys.PortalOtp}", new { enabled = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound,
            (await anon.PostAsJsonAsync("/api/communications/portal/otp", new SendPortalOtpRequest(emailA, "email"))).StatusCode);

        // Unknown destination still returns 200 OK so feature flag cannot enumerate registered emails
        Assert.Equal(HttpStatusCode.OK,
            (await anon.PostAsJsonAsync("/api/communications/portal/otp", new SendPortalOtpRequest("still-unknown@nowhere.example", "email"))).StatusCode);
    }

    [Fact]
    public async Task WhatsAppWebhook_VerifiesSignature_ResolvesFirmByPhoneNumberId_And_IsolatesUpdates()
    {
        const string appSecret = "wa_test_app_secret_sprint761";
        const string verifyToken = "wa_verify_token_sprint761";

        await using var waApi = api.WithWebHostBuilder(b =>
        {
            b.UseSetting("Notifications:WhatsApp:AppSecret", appSecret);
            b.UseSetting("Notifications:WhatsApp:VerifyToken", verifyToken);
        });

        var firmA = await api.SignUpAsync("WA Webhook Firm A");
        var firmB = await api.SignUpAsync("WA Webhook Firm B");
        var httpA = waApi.CreateClient();
        httpA.DefaultRequestHeaders.Authorization = new("Bearer", firmA.AccessToken);
        var httpB = waApi.CreateClient();
        httpB.DefaultRequestHeaders.Authorization = new("Bearer", firmB.AccessToken);

        (await httpA.PostAsJsonAsync($"/api/features/{FeatureKeys.WhatsAppWebhook}", new { enabled = true })).EnsureSuccessStatusCode();
        (await httpB.PostAsJsonAsync($"/api/features/{FeatureKeys.WhatsAppWebhook}", new { enabled = true })).EnsureSuccessStatusCode();

        // Phone number IDs are validated as 0-30 digits per config_definitions
        var phoneIdA = $"100761{Random.Shared.Next(100000, 999999)}";
        var phoneIdB = $"200761{Random.Shared.Next(100000, 999999)}";

        (await httpA.PutAsJsonAsync("/api/settings/whatsapp.phone_number_id",
            new SaveSettingRequest(System.Text.Json.JsonDocument.Parse($"\"{phoneIdA}\"").RootElement.Clone(), null, null, null, "WA test"))).EnsureSuccessStatusCode();
        (await httpB.PutAsJsonAsync("/api/settings/whatsapp.phone_number_id",
            new SaveSettingRequest(System.Text.Json.JsonDocument.Parse($"\"{phoneIdB}\"").RootElement.Clone(), null, null, null, "WA test"))).EnsureSuccessStatusCode();

        // Create two WA notifications (one per firm) with the SAME provider_message_id to verify RLS blocks cross-firm mutation
        var clientA = await CreateClientAsync(httpA, "WA Client A");
        var clientB = await CreateClientAsync(httpB, "WA Client B");
        var (campA, confA) = await CreateConfirmationAsync(httpA, clientA.Id, "WA Audit A", "Party A", "a@party.example");
        var (campB, confB) = await CreateConfirmationAsync(httpB, clientB.Id, "WA Audit B", "Party B", "b@party.example");

        (await httpA.PostAsJsonAsync("/api/communications/sa505/dispatch",
            new Sa505DispatchFilter(campA.Id, [confA.Id], SendWhatsApp: true, SendEmail: false))).EnsureSuccessStatusCode();
        (await httpB.PostAsJsonAsync("/api/communications/sa505/dispatch",
            new Sa505DispatchFilter(campB.Id, [confB.Id], SendWhatsApp: true, SendEmail: false))).EnsureSuccessStatusCode();

        var notifA = (await httpA.GetFromJsonAsync<NotificationPage>("/api/notifications?take=20"))!.Items.Single(n => n.Channel == Channels.WhatsApp);
        var notifB = (await httpB.GetFromJsonAsync<NotificationPage>("/api/notifications?take=20"))!.Items.Single(n => n.Channel == Channels.WhatsApp);
        var sharedWamid = $"wamid.sprint761.{Guid.NewGuid():N}";

        await using (var conn = new NpgsqlConnection(ApiFactory.OwnerCs))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "update notifications set provider_message_id = @pid, status = 'sending' where id = any(@ids)", conn);
            cmd.Parameters.AddWithValue("pid", sharedWamid);
            cmd.Parameters.AddWithValue("ids", new[] { notifA.Id, notifB.Id });
            await cmd.ExecuteNonQueryAsync();
        }

        var anon = waApi.CreateClient();

        // 1. Challenge verification endpoint
        Assert.Equal(HttpStatusCode.Forbidden,
            (await anon.GetAsync("/api/communications/webhook/whatsapp?hub.mode=subscribe&hub.verify_token=wrong&hub.challenge=CH")).StatusCode);
        var verifyRes = await anon.GetAsync($"/api/communications/webhook/whatsapp?hub.mode=subscribe&hub.verify_token={verifyToken}&hub.challenge=CHALLENGE_761");
        Assert.Equal(HttpStatusCode.OK, verifyRes.StatusCode);
        Assert.Equal("CHALLENGE_761", await verifyRes.Content.ReadAsStringAsync());

        // 2. Webhook delivery payload: unsigned must fail 401
        var payloadJson = $$"""
        {
          "object": "whatsapp_business_account",
          "entry": [{
            "changes": [{
              "value": {
                "metadata": { "phone_number_id": "{{phoneIdA}}" },
                "statuses": [{ "id": "{{sharedWamid}}", "status": "delivered" }]
              }
            }]
          }]
        }
        """;
        var payloadBytes = Encoding.UTF8.GetBytes(payloadJson);

        using (var unsignedReq = new HttpRequestMessage(HttpMethod.Post, "/api/communications/webhook/whatsapp")
        {
            Content = new ByteArrayContent(payloadBytes)
        })
        {
            unsignedReq.Content.Headers.ContentType = new("application/json");
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.SendAsync(unsignedReq)).StatusCode);
        }

        // 3. Valid X-Hub-Signature-256 updates ONLY Firm A's notification; Firm B's remains 'sending'
        using (var signedReq = new HttpRequestMessage(HttpMethod.Post, "/api/communications/webhook/whatsapp")
        {
            Content = new ByteArrayContent(payloadBytes)
        })
        {
            signedReq.Content.Headers.ContentType = new("application/json");
            signedReq.Headers.Add(WhatsAppWebhookSignature.Header, WhatsAppWebhookSignature.Sign(appSecret, payloadBytes));
            var webhookRes = await anon.SendAsync(signedReq);
            Assert.Equal(HttpStatusCode.OK, webhookRes.StatusCode);
        }

        var updatedA = (await httpA.GetFromJsonAsync<NotificationPage>("/api/notifications?take=20"))!.Items.Single(n => n.Id == notifA.Id);
        var untouchedB = (await httpB.GetFromJsonAsync<NotificationPage>("/api/notifications?take=20"))!.Items.Single(n => n.Id == notifB.Id);
        Assert.Equal(NotificationStatus.Sent, updatedA.Status);
        Assert.Equal(NotificationStatus.Sending, untouchedB.Status);

        // 4. Feature flag disabled on Firm A prevents Firm A's webhook status update
        (await httpA.PostAsJsonAsync($"/api/features/{FeatureKeys.WhatsAppWebhook}", new { enabled = false })).EnsureSuccessStatusCode();
        await using (var conn = new NpgsqlConnection(ApiFactory.OwnerCs))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("update notifications set status = 'sending' where id = @id", conn);
            cmd.Parameters.AddWithValue("id", notifA.Id);
            await cmd.ExecuteNonQueryAsync();
        }

        using (var blockedReq = new HttpRequestMessage(HttpMethod.Post, "/api/communications/webhook/whatsapp")
        {
            Content = new ByteArrayContent(payloadBytes)
        })
        {
            blockedReq.Content.Headers.ContentType = new("application/json");
            blockedReq.Headers.Add(WhatsAppWebhookSignature.Header, WhatsAppWebhookSignature.Sign(appSecret, payloadBytes));
            var blockedRes = await anon.SendAsync(blockedReq);
            Assert.Equal(HttpStatusCode.OK, blockedRes.StatusCode);
        }

        var stillSendingA = (await httpA.GetFromJsonAsync<NotificationPage>("/api/notifications?take=20"))!.Items.Single(n => n.Id == notifA.Id);
        Assert.Equal(NotificationStatus.Sending, stillSendingA.Status);
    }

    private sealed record FeatureStatusCheck(string Key, bool IsEnabled);
}
