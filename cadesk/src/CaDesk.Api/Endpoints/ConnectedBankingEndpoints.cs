using System.Security.Claims;
using CaDesk.Api.Auth;
using CaDesk.Application.ConnectedBanking;
using CaDesk.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace CaDesk.Api.Endpoints;

public static class ConnectedBankingEndpoints
{
    public static IEndpointRouteBuilder MapConnectedBankingEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/connected-banking")
            .WithTags("ConnectedBanking")
            .RequireFeature(CaDesk.Domain.Features.FeatureKeys.ConnectedBanking)
            .RequirePlanDesk("banking");

        // Batches
        g.MapGet("/payouts", async ([FromQuery] Guid? clientId, [FromQuery] string? status, ConnectedBankingService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetPayoutBatchesAsync(clientId, status, ct)))
            .RequireAuthorization(Policies.FirmMember);

        // Prepare (maker)
        g.MapPost("/payouts", async ([FromBody] CreatePayoutBatchRequest req, ClaimsPrincipal user, ConnectedBankingService svc, CancellationToken ct) =>
        {
            var userId = GetUserId(user);
            try
            {
                var batch = await svc.CreatePayoutBatchAsync(req, userId, ct);
                return Results.Ok(batch);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.BankingPayoutCreate);

        // Send for approval (maker)
        g.MapPost("/payouts/{id:guid}/submit", async (Guid id, ClaimsPrincipal user, ConnectedBankingService svc, CancellationToken ct) =>
        {
            var userId = GetUserId(user);
            try
            {
                var success = await svc.SubmitBatchForApprovalAsync(id, userId, ct);
                return success ? Results.Ok(new { success = true, message = "Batch submitted for Partner authorization." }) : Results.NotFound();
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.BankingPayoutCreate);

        // Approve (someone other than the maker, who signs in again)
        g.MapPost("/payouts/{id:guid}/authorize", async (Guid id, [FromBody] AuthorizePayoutBatchRequest req, ClaimsPrincipal user, AuthService auth, ConnectedBankingService svc, CancellationToken ct) =>
        {
            var userId = GetUserId(user);
            var method = await auth.ConfirmIdentityAsync(userId, req.Password, req.Code, ct);
            return Results.Ok(await svc.AuthorizePayoutBatchAsync(id, userId, method, ct));
        }).RequirePermission(Perms.BankingPayoutApprove);

        // Reject (approver)
        g.MapPost("/payouts/{id:guid}/reject", async (Guid id, [FromBody] RejectPayoutBatchRequest req, ClaimsPrincipal user, ConnectedBankingService svc, CancellationToken ct) =>
        {
            var userId = GetUserId(user);
            try
            {
                var success = await svc.RejectPayoutBatchAsync(id, userId, req, ct);
                return success ? Results.Ok(new { success = true, message = "Batch rejected and returned to maker." }) : Results.NotFound();
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.BankingPayoutApprove);

        // A tax payment from a challan already created on the portal
        g.MapPost("/payouts/tax-challan", async ([FromBody] CreateTaxChallanPayoutRequest req, ClaimsPrincipal user, ConnectedBankingService svc, CancellationToken ct) =>
            Results.Ok(await svc.CreateTaxChallanPayoutAsync(req, GetUserId(user), ct))).RequirePermission(Perms.BankingPayoutCreate);

        // The file for the bank's bulk payment screen
        g.MapPost("/payouts/{id:guid}/bank-file", async (Guid id, ConnectedBankingService svc, CancellationToken ct) =>
            Results.Ok(await svc.BuildBankFileAsync(id, ct))).RequirePermission(Perms.BankingPayoutCreate);

        // The bank's result for each payment
        g.MapPost("/payouts/{id:guid}/results", async (Guid id, [FromBody] RecordPayoutResultsRequest req, ConnectedBankingService svc, CancellationToken ct) =>
            Results.Ok(await svc.RecordResultsAsync(id, req, ct))).RequirePermission(Perms.BankingPayoutCreate);

        return app;
    }

    private static Guid GetUserId(ClaimsPrincipal user)
    {
        var sub = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out var id) ? id : Guid.Empty;
    }
}
