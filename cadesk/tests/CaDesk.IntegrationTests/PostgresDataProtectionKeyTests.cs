using System.Xml.Linq;
using CaDesk.Api.Configuration;
using CaDesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CaDesk.IntegrationTests;

/// <summary>Verifies PostgreSQL-backed Data Protection key storage for stateless free PaaS deployments.</summary>
public sealed class PostgresDataProtectionKeyTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task DataProtection_persists_keys_in_dp_keys_across_providers_and_denies_app_role()
    {
        _ = api.Server; // ensures migration 0074_dp_keys.sql ran

        var dbOpts = new DatabaseOptions
        {
            AppConnectionString = ApiFactory.AppCs,
            OwnerConnectionString = ApiFactory.OwnerCs,
        };
        var repo = new PostgresDataProtectionKeyRepository(dbOpts);

        // Protect with provider 1 backed by Postgres
        var sc1 = new ServiceCollection();
        sc1.AddDataProtection().SetApplicationName("CaDeskTest")
            .Services.Configure<KeyManagementOptions>(o => o.XmlRepository = repo);
        await using var sp1 = sc1.BuildServiceProvider();
        var cipher = sp1.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("CaDesk.Secrets.v1", Guid.NewGuid().ToString())
            .Protect("razorpay_secret_test_value");

        // Unprotect with a fresh provider 2 reading from dp_keys (simulates stateless container restart)
        var sc2 = new ServiceCollection();
        sc2.AddDataProtection().SetApplicationName("CaDeskTest")
            .Services.Configure<KeyManagementOptions>(o => o.XmlRepository = repo);
        await using var sp2 = sc2.BuildServiceProvider();

        // Find the same protector purpose? Better: test repository StoreElement/GetAllElements + DataProtection roundtrip with same purpose
        var elements = repo.GetAllElements();
        Assert.NotEmpty(elements);
        Assert.All(elements, e => Assert.IsType<XElement>(e));

        var purposeId = Guid.NewGuid().ToString();
        var protectedPayload = sp1.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("CaDesk.Secrets.v1", purposeId)
            .Protect("razorpay_live_secret_xyz");
        var unprotectedPayload = sp2.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("CaDesk.Secrets.v1", purposeId)
            .Unprotect(protectedPayload);
        Assert.Equal("razorpay_live_secret_xyz", unprotectedPayload);
        Assert.NotEmpty(cipher);

        // Security invariant: cadesk_app cannot read dp_keys
        await using var appConn = new NpgsqlConnection(ApiFactory.AppCs);
        await appConn.OpenAsync();
        await using var cmd = new NpgsqlCommand("select count(*) from dp_keys", appConn);
        var pgEx = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteScalarAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, pgEx.SqlState);
    }
}
