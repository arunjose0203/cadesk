using System.Net;
using System.Net.Http.Json;
using CaDesk.Application.Clients;
using CaDesk.Application.Portal;
using CaDesk.Application.Privacy;
using CaDesk.Domain.Portal;

namespace CaDesk.IntegrationTests;

/// <summary>
/// A client signed in to the client portal shares the firm id, so it must be kept on the portal routes
/// (it used to carry clients.read and could list every client of the firm). Plus Sprint 77.2 DPDP requests.
/// </summary>
public class PortalSecurityAndDataRequestTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Staff, HttpClient Portal, ClientDto Client)> FirmWithPortalUserAsync(string firmName)
    {
        var firm = await api.SignUpAsync(firmName);
        var staff = api.WithToken(firm.AccessToken);
        var clientRes = await staff.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, $"Portal Co {Guid.NewGuid():N}"[..20], null, null, "Company",
            new Dictionary<string, string> { ["PAN"] = "AAACP1234F" }, null, null, null, null));
        clientRes.EnsureSuccessStatusCode();
        var client = (await clientRes.Content.ReadFromJsonAsync<ClientDto>())!;

        var email = $"portal-{Guid.NewGuid():N}@client.example";
        (await staff.PostAsJsonAsync("/api/portal/users", new CreatePortalUserRequest(
            client.Id, email, "Meera Nair", "+919800000001", "SecurePass#2026", PortalRole.ClientAdmin))).EnsureSuccessStatusCode();
        var login = await staff.PostAsJsonAsync("/api/portal/auth/login", new PortalLoginRequest(email, "SecurePass#2026"));
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<PortalAuthResult>())!.AccessToken;
        return (staff, api.WithToken(token), client);
    }

    [Fact]
    public async Task Portal_token_cannot_reach_staff_routes()
    {
        var (_, portal, _) = await FirmWithPortalUserAsync("Portal Guard Firm");

        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync("/api/portal/dashboard")).StatusCode);

        foreach (var staffRoute in new[] { "/api/clients", "/api/service-requests", "/api/portal/users", "/api/users", "/api/firm/export", "/api/data-requests" })
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(staffRoute)).StatusCode);
    }

    [Fact]
    public async Task Client_files_an_erasure_request_and_the_firm_closes_it_with_a_resolution()
    {
        var (staff, portal, client) = await FirmWithPortalUserAsync("DPDP Firm");
        var (otherStaff, _, _) = await FirmWithPortalUserAsync("Other DPDP Firm");

        Assert.Equal(HttpStatusCode.BadRequest,
            (await portal.PostAsJsonAsync("/api/portal/data-requests", new PortalDataRequestInput("delete-everything", "x"))).StatusCode);

        var filed = await portal.PostAsJsonAsync("/api/portal/data-requests",
            new PortalDataRequestInput("erasure", "Please delete my Aadhaar copy; the loan is closed."));
        Assert.Equal(HttpStatusCode.Created, filed.StatusCode);
        var request = (await filed.Content.ReadFromJsonAsync<DataRequestDto>())!;
        Assert.Equal("open", request.Status);
        Assert.Equal("portal", request.Source);
        Assert.Equal(client.Id, request.ClientId);
        Assert.InRange((request.DueAt - request.CreatedAt).TotalDays, 29.9, 30.1);

        // the firm sees it in its queue; another firm does not
        var queue = await staff.GetFromJsonAsync<List<DataRequestDto>>("/api/data-requests");
        Assert.Contains(queue!, r => r.Id == request.Id);
        var otherQueue = await otherStaff.GetFromJsonAsync<List<DataRequestDto>>("/api/data-requests");
        Assert.DoesNotContain(otherQueue!, r => r.Id == request.Id);

        // closing needs a written resolution
        Assert.Equal(HttpStatusCode.BadRequest,
            (await staff.PutAsJsonAsync($"/api/data-requests/{request.Id}", new UpdateDataRequestInput("completed", null))).StatusCode);
        var done = await staff.PutAsJsonAsync($"/api/data-requests/{request.Id}",
            new UpdateDataRequestInput("completed", "Aadhaar copy deleted on request; KYC record keeps the masked number only."));
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.NotNull((await done.Content.ReadFromJsonAsync<DataRequestDto>())!.CompletedAt);

        // closed stays closed
        Assert.Equal(HttpStatusCode.Conflict,
            (await staff.PutAsJsonAsync($"/api/data-requests/{request.Id}", new UpdateDataRequestInput("open", null))).StatusCode);

        // the client sees the outcome
        var mine = await portal.GetFromJsonAsync<List<DataRequestDto>>("/api/portal/data-requests");
        Assert.Contains(mine!, r => r.Id == request.Id && r.Status == "completed");
    }

    [Fact]
    public async Task Staff_record_a_request_received_by_phone()
    {
        var firm = await api.SignUpAsync("Phone Request Firm");
        var staff = api.WithToken(firm.AccessToken);
        var res = await staff.PostAsJsonAsync("/api/data-requests",
            new CreateDataRequestInput("grievance", "Ravi Menon", "ravi@example.com", null, "Received a reminder meant for someone else.", null));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var created = (await res.Content.ReadFromJsonAsync<DataRequestDto>())!;
        Assert.Equal("staff", created.Source);
        Assert.False(created.Overdue);
    }
}
