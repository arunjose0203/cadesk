using System.Text.Json;
using CaDesk.Api.Configuration;
using CaDesk.Api.Endpoints;
using Xunit;

namespace CaDesk.UnitTests;

public class StartupGuardsAndReadinessUnitTests
{
    private const string ValidProdCs = "Host=10.0.0.5;Port=5432;Database=cadesk;Username=cadesk_app;Password=StrongProdPassword123";
    private const string ValidProdKey = "prod-signing-key-64-chars-random-secret-value-0123456789abcdef";

    [Fact]
    public void Production_RefusesToStart_WithRepoDevJwtSigningKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            StartupGuards.Validate(
                isProductionLike: true,
                appConnectionString: ValidProdCs,
                ownerConnectionString: ValidProdCs,
                jwtSigningKey: StartupGuards.RepoDevJwtSigningKey,
                emailMode: "Smtp",
                whatsAppMode: "Log",
                whatsAppVerifyToken: null));

        Assert.Contains("default development key", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Production_RefusesToStart_WhenEmailModeIsLog()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            StartupGuards.Validate(
                isProductionLike: true,
                appConnectionString: ValidProdCs,
                ownerConnectionString: ValidProdCs,
                jwtSigningKey: ValidProdKey,
                emailMode: "Log",
                whatsAppMode: "Log",
                whatsAppVerifyToken: null));

        Assert.Contains("Notifications:Email:Mode", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Production_RefusesToStart_WhenWhatsAppCloudHasNoVerifyToken()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            StartupGuards.Validate(
                isProductionLike: true,
                appConnectionString: ValidProdCs,
                ownerConnectionString: ValidProdCs,
                jwtSigningKey: ValidProdKey,
                emailMode: "Smtp",
                whatsAppMode: "Cloud",
                whatsAppVerifyToken: ""));

        Assert.Contains("VerifyToken", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Production_StartsCleanly_WhenAllGuardsSatisfied()
    {
        StartupGuards.Validate(
            isProductionLike: true,
            appConnectionString: ValidProdCs,
            ownerConnectionString: ValidProdCs,
            jwtSigningKey: ValidProdKey,
            emailMode: "Smtp",
            whatsAppMode: "Cloud",
            whatsAppVerifyToken: "prod_wa_verify_token_abc");
    }

    [Fact]
    public void Development_AllowsDevKeyAndLogEmail()
    {
        StartupGuards.Validate(
            isProductionLike: false,
            appConnectionString: "Host=localhost;Database=cadesk",
            ownerConnectionString: "Host=localhost;Database=cadesk",
            jwtSigningKey: StartupGuards.RepoDevJwtSigningKey,
            emailMode: "Log",
            whatsAppMode: "Cloud",
            whatsAppVerifyToken: null);
    }

    [Fact]
    public void BaseAppSettings_ContainsNoDevSigningKeyOrSupabaseStrings()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var text = File.ReadAllText(path);

        Assert.DoesNotContain(StartupGuards.RepoDevJwtSigningKey, text, StringComparison.Ordinal);
        Assert.DoesNotContain("supabase", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadinessUnhealthyCheck_DoesNotContainErrorField()
    {
        var payload = SystemEndpoints.UnhealthyCheck("Database connectivity check failed.");
        var json = JsonSerializer.Serialize(payload);
        Assert.DoesNotContain("\"error\"", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Database connectivity check failed.", json, StringComparison.Ordinal);
    }
}
