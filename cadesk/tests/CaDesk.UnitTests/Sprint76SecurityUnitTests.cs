using System.Text;
using CaDesk.Api;
using CaDesk.Api.Configuration;
using CaDesk.Api.Notifications;
using CaDesk.Application.Abstractions;
using CaDesk.Application.LedgerSync;
using Xunit;

namespace CaDesk.UnitTests;

/// <summary>Sprint 76: webhook signatures, agent-token hashing and safe error messages.</summary>
public class Sprint76SecurityUnitTests
{
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("""{"object":"whatsapp_business_account","entry":[]}""");

    [Fact]
    public void WhatsAppSignature_AcceptsMetaSignature_AndRejectsEverythingElse()
    {
        const string secret = "meta-app-secret-123";
        var header = WhatsAppWebhookSignature.Sign(secret, Body);
        Assert.StartsWith("sha256=", header);

        Assert.True(WhatsAppWebhookSignature.IsValid(secret, header, Body));
        Assert.True(WhatsAppWebhookSignature.IsValid(secret, header.ToUpperInvariant().Replace("SHA256=", "sha256="), Body));

        Assert.False(WhatsAppWebhookSignature.IsValid(secret, null, Body));                       // unsigned
        Assert.False(WhatsAppWebhookSignature.IsValid(null, header, Body));                       // no secret configured
        Assert.False(WhatsAppWebhookSignature.IsValid("other-secret", header, Body));             // wrong secret
        Assert.False(WhatsAppWebhookSignature.IsValid(secret, header, Encoding.UTF8.GetBytes("{}"))); // body changed
        Assert.False(WhatsAppWebhookSignature.IsValid(secret, "sha256=not-hex", Body));
        Assert.False(WhatsAppWebhookSignature.IsValid(secret, header[7..], Body));                // missing prefix
    }

    [Fact]
    public void Production_RefusesToStart_WhenWhatsAppCloudHasNoAppSecret()
    {
        Assert.Throws<InvalidOperationException>(() => StartupGuards.ValidateWhatsAppWebhook(true, "Cloud", null));
        Assert.Throws<InvalidOperationException>(() => StartupGuards.ValidateWhatsAppWebhook(true, "Cloud", "CHANGE_ME"));
        StartupGuards.ValidateWhatsAppWebhook(true, "Cloud", "real-app-secret");
        StartupGuards.ValidateWhatsAppWebhook(true, "Log", null);
        StartupGuards.ValidateWhatsAppWebhook(false, "Cloud", null);
    }

    [Fact]
    public void AgentTokenHash_IsStableSha256Hex_AndNeverTheToken()
    {
        const string token = "ca_sync_abc";
        var hash = LedgerSyncService.HashAgentToken(token);
        // same value migration 0075 computes in SQL: encode(sha256(convert_to(token,'UTF8')),'hex')
        Assert.Equal("85b732cd8c885b6d7fafca0d508b48f73f76b3c1de9fca0b9f5674d6f45efcdd", hash);
        Assert.Equal(hash, LedgerSyncService.HashAgentToken("  ca_sync_abc "));
        Assert.DoesNotContain("ca_sync", hash);
    }

    [Fact]
    public void SafeErrors_ShowOurMessages_HideFrameworkInternals()
    {
        Assert.Equal("Notice is closed", ApiErrors.Safe(new BusinessRuleException("Notice is closed")));

        // thrown by the framework/EF/Npgsql: details could name tables, constraints or queries
        var framework = Assert.ThrowsAny<Exception>(() => int.Parse("not a number"));
        Assert.Equal(ApiErrors.Generic, ApiErrors.Safe(framework));
        Assert.Equal(ApiErrors.Generic, ApiErrors.Safe(new InvalidOperationException("relation \"clients\" violates constraint")));
    }
}
