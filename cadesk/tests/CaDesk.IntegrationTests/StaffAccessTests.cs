using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CaDesk.Api.Auth;
using CaDesk.Application.Clients;
using CaDesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CaDesk.IntegrationTests;

/// <summary>Being logged in is not enough: what a person may do in one screen they must not be able to do through another.</summary>
public class StaffAccessTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private HttpClient Staff(Guid firmId, params string[] perms) =>
        api.WithToken(api.Services.GetRequiredService<TokenIssuer>().Issue(Guid.NewGuid(), firmId, ["Staff"], perms));

    private static async Task SqlAsync(string sql, params object[] args)
    {
        await using var conn = new NpgsqlConnection(ApiFactory.OwnerCs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var a in args) cmd.Parameters.Add(new NpgsqlParameter { Value = a });
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<Guid> DraftInvoiceAsync(HttpClient partner)
    {
        var client = await partner.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, "Malabar Spices", null, null, "Company", new Dictionary<string, string> { ["PAN"] = "AAACB1234F" }, null, null, null, null));
        client.EnsureSuccessStatusCode();
        var clientId = (await client.Content.ReadFromJsonAsync<ClientDto>())!.Id;
        var res = await partner.PostAsJsonAsync("/api/invoices", new
        {
            clientId, issueDate = "2026-06-01", dueDate = "2026-06-15",
            items = new[] { new { description = "Audit fee", quantity = 1m, unitPrice = 1000m, taxRate = 18m } },
        });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Theory]
    [InlineData("timesheet/quick-approve")]
    [InlineData("invoice/{id}/quick-approve")]
    [InlineData("forensic-alert/{id}/triage")]
    public async Task Staff_cannot_approve_from_the_partner_desk(string path)
    {
        var res = await Staff(api.FirmA.FirmId, "clients.read").PostAsJsonAsync(
            "/api/partner-companion/" + path.Replace("{id}", Guid.NewGuid().ToString()), new { timeEntryIds = Array.Empty<Guid>(), status = "Dismissed" });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task The_partner_desk_hides_fees_from_staff_who_cannot_read_billing()
    {
        var firm = await api.SignUpAsync("Pulse LLP");
        var partner = api.WithToken(firm.AccessToken);
        await DraftInvoiceAsync(partner);

        var mine = await partner.GetFromJsonAsync<JsonElement>("/api/partner-companion/pulse");
        Assert.Equal(1, mine.GetProperty("pendingInvoices").GetArrayLength());

        var theirs = await Staff(firm.FirmId, "clients.read").GetFromJsonAsync<JsonElement>("/api/partner-companion/pulse");
        foreach (var list in new[] { "pendingInvoices", "pendingTimesheets", "pendingAudits", "forensicAlerts" })
            Assert.Equal(0, theirs.GetProperty(list).GetArrayLength());
        Assert.Equal(JsonValueKind.Null, theirs.GetProperty("pulse").GetProperty("monthCollections").ValueKind);
        Assert.Equal(JsonValueKind.Null, theirs.GetProperty("pulse").GetProperty("unbilledWipAmount").ValueKind);
    }

    [Fact]
    public async Task Only_a_draft_invoice_can_be_approved_so_a_paid_or_cancelled_one_never_reopens()
    {
        var partner = api.WithToken((await api.SignUpAsync("Approve LLP")).AccessToken);
        var id = await DraftInvoiceAsync(partner);
        var url = $"/api/partner-companion/invoice/{id}/quick-approve";
        Assert.Equal(HttpStatusCode.OK, (await partner.PostAsJsonAsync(url, new { })).StatusCode);
        await SqlAsync("update invoices set status = 'paid' where id = $1", id);
        Assert.Equal(HttpStatusCode.Conflict, (await partner.PostAsJsonAsync(url, new { })).StatusCode);
    }

    /// <summary>Every route that changes firm data and asks only for a login. Add to this list only when any staff member may do it.</summary>
    private static readonly string[] OpenToAllStaff =
    [
        "/api/legal/accept", "/api/problem-reports", "/api/timesheets", "/api/office/attendance", "/api/office/leave/apply", "/api/office/expenses",
        "/api/me/settings", "/api/partner-companion/quick-pin", "/api/auth", "/api/portal", "/api/ops",
    ];

    [Fact]
    public void Every_route_that_changes_firm_data_needs_a_permission()
    {
        var open = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Any(m => m is "POST" or "PUT" or "DELETE" or "PATCH") == true)
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Where(e => !e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy is not null && a.Policy != "FirmMember"))
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => !OpenToAllStaff.Any(ok => r.StartsWith(ok, StringComparison.Ordinal)))
            .Distinct().Order().ToList();
        Assert.True(open.Count == 0, "These need RequirePermission:\n" + string.Join("\n", open));
    }
}
