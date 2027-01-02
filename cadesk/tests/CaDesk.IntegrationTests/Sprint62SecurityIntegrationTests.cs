using System.Net;
using System.Net.Http.Json;
using CaDesk.Api.Auth;
using CaDesk.Application.Aqmm;
using CaDesk.Application.PartnerCompanion;
using CaDesk.Domain.Features;
using CaDesk.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CaDesk.IntegrationTests;

public class Sprint62SecurityIntegrationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task DisabledDesks_Return404FromApi_ByDefault()
    {
        var firmA = await api.SignUpAsync("SecDefault A", plan: "ENTERPRISE");
        var clientA = api.ClientFor(firmA.FirmId);

        // All 9 unfinished desks must return 404 Not Found by default
        var desks = new[]
        {
            "/api/connected-banking/accounts",
            "/api/einvoicing/summary",
            "/api/tax-copilot/precedents",
            "/api/uae-tax/profiles",
            "/api/practice-health/telemetry",
            "/api/ledger-sync/agents",
            "/api/tax-litigation/appeals",
            "/api/esg-csr/assessments",
            "/api/ibc-cirp/cases"
        };

        foreach (var deskUrl in desks)
        {
            var res = await clientA.GetAsync(deskUrl);
            Assert.True(res.StatusCode == HttpStatusCode.NotFound,
                $"Expected 404 for disabled desk '{deskUrl}', but got {res.StatusCode}");
        }
    }

    [Fact]
    public async Task StaffUser_Gets403_OnPartnerQuickSignAndPayoutApprove()
    {
        // Issue staff token without partner permissions
        var staffToken = api.Services.GetRequiredService<TokenIssuer>()
            .Issue(Guid.NewGuid(), api.FirmA.FirmId, ["Staff"], ["clients.read", "audit.read"]);
        var staffClient = api.WithToken(staffToken);

        // 1. Quick-Sign endpoint requires Perms.AuditSignoff -> 403 Forbidden
        var signRes = await staffClient.PostAsJsonAsync($"/api/partner-companion/audit/{Guid.NewGuid()}/quick-sign",
            new QuickSignAuditRequest("24123456AAAA123456", "054321", "Attested"));
        Assert.Equal(HttpStatusCode.Forbidden, signRes.StatusCode);

        // 2. Authorize Payout endpoint requires Perms.BankingPayoutApprove -> 403 Forbidden
        var payoutRes = await staffClient.PostAsJsonAsync($"/api/connected-banking/payouts/{Guid.NewGuid()}/authorize",
            new { AuthMethod = "OTP", OtpCode = "123456" });
        Assert.Equal(HttpStatusCode.Forbidden, payoutRes.StatusCode);

        // 3. Old admin apply-upgrade route was deleted in Sprint 73.1 (B1) -> 404 for staff and partners alike
        var upgradeRes = await staffClient.PostAsJsonAsync("/api/subscriptions/admin/apply-upgrade",
            new { FirmId = api.FirmA.FirmId, TargetTier = "INTERNAL", InvoiceNumber = "INV-1" });
        Assert.Equal(HttpStatusCode.NotFound, upgradeRes.StatusCode);
    }

    [Fact]
    public async Task PartnerCannotSelfUpgradePlan_AndUpgradeEndpointOnlyCreatesPendingOrder()
    {
        var firm = await api.SignUpAsync("PartnerNoSelfUpgrade", plan: "STARTER");
        var partner = api.WithToken(firm.AccessToken);

        var adminRes = await partner.PostAsJsonAsync("/api/subscriptions/admin/apply-upgrade",
            new { FirmId = firm.FirmId, TargetTier = "INTERNAL", InvoiceNumber = "INV-FAKE" });
        Assert.Equal(HttpStatusCode.NotFound, adminRes.StatusCode);

        var orderRes = await partner.PostAsJsonAsync("/api/subscriptions/upgrade",
            new { TargetTier = "ENTERPRISE", BillingInterval = "Annual", PaymentMethod = "UPI AutoPay" });
        orderRes.EnsureSuccessStatusCode();
        var body = await orderRes.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("OrderCreated", body.GetProperty("status").GetString());
        Assert.Equal("STARTER", body.GetProperty("planTier").GetString());
        Assert.Equal(0m, body.GetProperty("totalAmountPaid").GetDecimal());
    }

    [Fact]
    public async Task FeatureFlags_EnablingForFirmA_DoesNotEnableForFirmB()
    {
        var firmA = await api.SignUpAsync("SecFlag A", plan: "ENTERPRISE");
        var firmB = await api.SignUpAsync("SecFlag B", plan: "ENTERPRISE");
        var clientA = api.ClientFor(firmA.FirmId);
        var clientB = api.ClientFor(firmB.FirmId);

        // Initially both get 404 for E-Invoicing
        var aInit = await clientA.GetAsync("/api/einvoicing/summary");
        Assert.Equal(HttpStatusCode.NotFound, aInit.StatusCode);

        var bInit = await clientB.GetAsync("/api/einvoicing/summary");
        Assert.Equal(HttpStatusCode.NotFound, bInit.StatusCode);

        // Enable einvoicing feature flag for Firm A
        var enableRes = await clientA.PostAsJsonAsync("/api/features/einvoicing", new { Enabled = true });
        Assert.Equal(HttpStatusCode.OK, enableRes.StatusCode);

        // Firm A can now access E-Invoicing (HTTP 200)
        var aAfter = await clientA.GetAsync("/api/einvoicing/summary");
        Assert.Equal(HttpStatusCode.OK, aAfter.StatusCode);

        // Multi-tenant isolation: Firm B still gets 404 Not Found
        var bAfter = await clientB.GetAsync("/api/einvoicing/summary");
        Assert.Equal(HttpStatusCode.NotFound, bAfter.StatusCode);
    }

    [Fact]
    public async Task GrowthFirm_CannotOpenSwitchedOffPilotFeatures_Returns403Or404()
    {
        var growthFirm = await api.SignUpAsync("Growth Pilot Guard", plan: "GROWTH");
        var partner = api.WithToken(growthFirm.AccessToken);
        var anon = api.Raw();

        // SA 505 was switched back on by default in Sprint 76.1; portal OTP and WhatsApp webhook enforce
        // firm-scoped feature flags after signature / contact resolution (tested in Sprint76PublicFlowsTests).
        var gatedCalls = new (HttpClient Client, HttpMethod Method, string Url, object? Body)[]
        {
            (partner, HttpMethod.Get, "/api/ledger-sync/agents", null),
            (partner, HttpMethod.Get, "/api/connected-banking/accounts", null),
            (partner, HttpMethod.Post, "/api/connected-banking/payouts", new { }),
            (partner, HttpMethod.Get, "/api/einvoicing/summary", null),
            (partner, HttpMethod.Get, "/api/tax-copilot/precedents", null),
            (partner, HttpMethod.Get, "/api/uae-tax/profiles", null),
            (partner, HttpMethod.Get, "/api/tax-litigation/appeals", null),
            (partner, HttpMethod.Get, "/api/esg-csr/assessments", null),
            (partner, HttpMethod.Get, "/api/ibc-cirp/cases", null),
            (anon, HttpMethod.Get, "/api/communications/webhook/whatsapp?hub.mode=subscribe&hub.verify_token=x&hub.challenge=1", null),
        };

        foreach (var (client, method, url, body) in gatedCalls)
        {
            using var req = new HttpRequestMessage(method, url);
            if (body is not null)
                req.Content = JsonContent.Create(body);

            var res = await client.SendAsync(req);
            Assert.True(
                res.StatusCode == HttpStatusCode.NotFound || res.StatusCode == HttpStatusCode.Forbidden,
                $"Expected 403/404 for '{method} {url}', but got {res.StatusCode}");
        }
    }

    [Fact]
    public async Task Aqmm_Endpoints_Enforce_ReadAndManagePermissions()
    {
        var staffToken = api.Services.GetRequiredService<TokenIssuer>()
            .Issue(Guid.NewGuid(), api.FirmA.FirmId, ["Staff"], [Perms.ClientsRead, Perms.AuditRead]);
        var staff = api.WithToken(staffToken);

        foreach (var readUrl in new[] { "/api/aqmm/current", "/api/aqmm/questions", "/api/aqmm/gap-analysis", "/api/aqmm/dossier" })
        {
            var res = await staff.GetAsync(readUrl);
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        }

        var managerToken = api.Services.GetRequiredService<TokenIssuer>()
            .Issue(Guid.NewGuid(), api.FirmA.FirmId, ["Manager"], [Perms.AqmmRead]);
        var manager = api.WithToken(managerToken);

        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync("/api/aqmm/current")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await manager.PostAsJsonAsync("/api/aqmm/responses", new UpdateAqmmResponseRequest("1.1.1", 0, "Test", "Ref"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await manager.PostAsync("/api/aqmm/auto-score", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await manager.PostAsJsonAsync("/api/aqmm/certify", new CertifyAqmmAssessmentRequest("Partner", "123456", "000001W", "26123456AAAA123456"))).StatusCode);
    }
}
