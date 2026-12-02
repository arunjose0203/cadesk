using CaDesk.Api.Auth;
using CaDesk.Application.Privacy;
using CaDesk.Domain.Users;

namespace CaDesk.Api.Endpoints;

/// <summary>Sprint 77.2: the firm's queue of DPDP data-principal requests (from the portal or recorded by staff).</summary>
public static class DataRequestEndpoints
{
    public static IEndpointRouteBuilder MapDataRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/data-requests").WithTags("Data protection requests");

        g.MapGet("", async (string? status, DataPrincipalRequestService svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(status, ct)))
            .RequirePermission(Perms.ClientsRead);

        // received by email, phone or letter: a staff member records it so the clock starts
        g.MapPost("", async (CreateDataRequestInput input, DataPrincipalRequestService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateByStaffAsync(input, ct);
            return Results.Created($"/api/data-requests/{created.Id}", created);
        }).RequirePermission(Perms.ClientsWrite);

        // deciding and closing a request is for whoever manages the firm's settings (partners)
        g.MapPut("/{id:guid}", async (Guid id, UpdateDataRequestInput input, DataPrincipalRequestService svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateAsync(id, input, ct)))
            .RequirePermission(Perms.SettingsManage);

        return app;
    }
}
