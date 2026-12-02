using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Api.Auth;
using CaDesk.Api.Firms;
using CaDesk.Application.Clients;
using Microsoft.Extensions.DependencyInjection;

namespace CaDesk.IntegrationTests;

/// <summary>Sprint 77.3: firm export, closing the account, and erasure after the DPA window.</summary>
public class FirmOffboardingTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Export_has_every_firm_table_and_documents_of_this_firm_only_and_no_secrets()
    {
        var mine = await api.SignUpAsync("Export Firm");
        var other = await api.SignUpAsync("Other Firm");
        var http = api.WithToken(mine.AccessToken);
        var mineName = $"Export Client {Guid.NewGuid():N}"[..28];
        var otherName = $"Other Client {Guid.NewGuid():N}"[..27];
        (await http.PostAsJsonAsync("/api/clients", NewClient(mineName))).EnsureSuccessStatusCode();
        (await api.WithToken(other.AccessToken).PostAsJsonAsync("/api/clients", NewClient(otherName))).EnsureSuccessStatusCode();

        var res = await http.GetAsync("/api/firm/export");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("application/zip", res.Content.Headers.ContentType?.MediaType);

        using var zip = new ZipArchive(new MemoryStream(await res.Content.ReadAsByteArrayAsync()), ZipArchiveMode.Read);
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        Assert.Contains("manifest.json", names);
        Assert.Contains("README.txt", names);
        Assert.Contains("data/clients.jsonl", names);
        Assert.Contains("data/users.jsonl", names);
        Assert.True(names.Count(n => n.StartsWith("data/", StringComparison.Ordinal)) > 100, "expected every firm table");
        Assert.DoesNotContain("data/refresh_tokens.jsonl", names);
        Assert.DoesNotContain("data/user_mfa.jsonl", names);

        var clients = Read(zip, "data/clients.jsonl");
        Assert.Contains(mineName, clients);
        Assert.DoesNotContain(otherName, clients);                       // RLS: never another firm's rows
        Assert.DoesNotContain(other.FirmId.ToString(), clients);

        var users = Read(zip, "data/users.jsonl");
        Assert.Contains(mine.Email, users);
        Assert.DoesNotContain("password_hash", users);                   // credentials are left out

        using var manifest = JsonDocument.Parse(Read(zip, "manifest.json"));
        Assert.Equal(mine.FirmId, manifest.RootElement.GetProperty("firmId").GetGuid());
        Assert.True(manifest.RootElement.GetProperty("tables").GetProperty("clients").GetInt64() >= 1);
    }

    [Fact]
    public async Task Closing_needs_the_firm_name_stops_sign_in_and_is_erased_after_the_window()
    {
        var firm = await api.SignUpAsync("Closing Firm");
        var keep = await api.SignUpAsync("Staying Firm");
        var http = api.WithToken(firm.AccessToken);
        (await http.PostAsJsonAsync("/api/clients", NewClient("Client To Erase"))).EnsureSuccessStatusCode();
        (await api.WithToken(keep.AccessToken).PostAsJsonAsync("/api/clients", NewClient("Client To Keep"))).EnsureSuccessStatusCode();
        var firmName = await ScalarAsync<string>("select name from firms where id = @id", firm.FirmId);

        // the name must be typed to confirm
        var wrong = await http.PostAsJsonAsync("/api/firm/close", new CloseFirmRequest("not the name", null));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var close = await http.PostAsJsonAsync("/api/firm/close", new CloseFirmRequest(firmName.ToUpperInvariant(), "Moving to another tool"));
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);
        var closed = (await close.Content.ReadFromJsonAsync<CloseFirmResult>())!;
        Assert.Equal(90, closed.DeletionDays);
        Assert.InRange((closed.DeletionDueAt - closed.ClosedAt).TotalDays, 89.9, 90.1);
        Assert.Equal("closed", await ScalarAsync<string>("select status from firms where id = @id", firm.FirmId));

        // nobody can sign in any more
        var login = await api.Raw().PostAsJsonAsync("/api/auth/login", new LoginRequest(firm.Email, ApiFactory.Password, null));
        Assert.True(login.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, $"login after closing gave {login.StatusCode}");

        // not erased before the window ends
        var job = api.Services.GetRequiredService<FirmDeletionJob>();
        await job.RunOnceAsync(CancellationToken.None);
        Assert.Equal(1L, await ScalarAsync<long>("select count(*) from firms where id = @id", firm.FirmId));

        // window over: every row of the firm goes, the other firm is untouched, a deletion record stays
        await ExecAsync("update firms set deletion_due_at = now() - interval '1 minute' where id = @id", firm.FirmId);
        Assert.True(await job.RunOnceAsync(CancellationToken.None) >= 1);
        Assert.Equal(0L, await ScalarAsync<long>("select count(*) from firms where id = @id", firm.FirmId));
        Assert.Equal(0L, await ScalarAsync<long>("select count(*) from clients where firm_id = @id", firm.FirmId));
        Assert.Equal(0L, await ScalarAsync<long>("select count(*) from users where firm_id = @id", firm.FirmId));
        Assert.Equal(1L, await ScalarAsync<long>("select count(*) from firm_deletions where deleted_firm_id = @id", firm.FirmId));
        Assert.True(await ScalarAsync<long>("select count(*) from clients where firm_id = @id", keep.FirmId) >= 1);
    }

    // PAN is a required client field by default (client.required_fields)
    private static SaveClientRequest NewClient(string name) =>
        new(null, name, null, null, "Company", new Dictionary<string, string> { ["PAN"] = "AAACP1234F" }, null, null, null, null);

    private static string Read(ZipArchive zip, string name)
    {
        using var r = new StreamReader(zip.GetEntry(name)!.Open());
        return r.ReadToEnd();
    }

    private static async Task<T> ScalarAsync<T>(string sql, Guid id)
    {
        await using var conn = new Npgsql.NpgsqlConnection(ApiFactory.OwnerCs);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", id);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task ExecAsync(string sql, Guid id)
    {
        await using var conn = new Npgsql.NpgsqlConnection(ApiFactory.OwnerCs);
        await conn.OpenAsync();
        await using var cmd = new Npgsql.NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("id", id);
        await cmd.ExecuteNonQueryAsync();
    }
}
