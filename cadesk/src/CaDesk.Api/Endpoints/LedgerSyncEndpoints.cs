using CaDesk.Api.Auth;
using CaDesk.Application.LedgerSync;
using CaDesk.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace CaDesk.Api.Endpoints;

public static class LedgerSyncEndpoints
{
    /// <summary>The agent token from its header; tokens in the body or query string are ignored.</summary>
    private static string AgentToken(HttpRequest http) =>
        http.Headers[LedgerSyncService.AgentTokenHeader].ToString();

    public static IEndpointRouteBuilder MapLedgerSyncEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/ledger-sync")
            .WithTags("Ledger Sync & Auto-Reconciliation")
            .RequireFeature(CaDesk.Domain.Features.FeatureKeys.LedgerSync)
            .RequirePlanDesk("ledger-sync");

        // Local sync agents have no sign-in: they authenticate with the X-CaDesk-Agent-Token header only (76.3),
        // and are rate-limited per IP (76.2).
        var agentGateway = app.MapGroup("/api/ledger-sync")
            .WithTags("Ledger Sync Agent Gateway")
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Agent);

        // 1. Agent Configurations (Firm management)
        g.MapGet("/agents", async ([FromQuery] Guid? clientId, ILedgerSyncService svc, CancellationToken ct) =>
        {
            var res = await svc.GetAgentConfigsAsync(clientId, ct);
            return Results.Ok(res);
        }).RequirePermission(Perms.LedgerSyncRead);

        g.MapGet("/agents/{id:guid}", async (Guid id, ILedgerSyncService svc, CancellationToken ct) =>
        {
            var res = await svc.GetAgentConfigByIdAsync(id, ct);
            return res is null ? Results.NotFound() : Results.Ok(res);
        }).RequirePermission(Perms.LedgerSyncRead);

        // POST: downloading a bundle issues a new agent token (only its hash is stored), so the old one stops working
        g.MapPost("/agents/{id:guid}/bridge-bundle", async (Guid id, HttpRequest httpReq, ILedgerSyncService svc, CancellationToken ct) =>
        {
            string baseUrl = $"{httpReq.Scheme}://{httpReq.Host}";
            var bundle = await svc.BuildWindowsBridgeBundleAsync(id, baseUrl, ct);
            return bundle is null ? Results.NotFound() : Results.Ok(bundle);
        }).RequirePermission(Perms.LedgerSyncRead);

        g.MapPost("/agents", async ([FromBody] CreateOrUpdateAgentConfigRequest req, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.SaveAgentConfigAsync(req, ct);
                return Results.Ok(res);
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.LedgerSyncManage);

        g.MapDelete("/agents/{id:guid}", async (Guid id, ILedgerSyncService svc, CancellationToken ct) =>
        {
            var ok = await svc.DeleteAgentConfigAsync(id, ct);
            return ok ? Results.Ok(new { success = true }) : Results.NotFound();
        }).RequirePermission(Perms.LedgerSyncManage);

        // 2. Agent Heartbeat & Diagnostics (Called by local sync agent)
        agentGateway.MapPost("/agents/heartbeat", async ([FromBody] AgentHeartbeatRequest req, HttpRequest http, ILedgerSyncService svc, CancellationToken ct) =>
        {
            var ok = await svc.RecordAgentHeartbeatAsync(req with { AgentToken = AgentToken(http) }, ct);
            return ok ? Results.Ok(new { success = true }) : Results.Unauthorized();
        }).AllowAnonymous();

        // 3. Inbound Voucher Sync & Live Tally Trial Balance Push (Called by local sync agent)
        agentGateway.MapPost("/vouchers/batch-sync", async ([FromBody] BatchSyncVouchersRequest req, HttpRequest http, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.BatchSyncVouchersAsync(req with { AgentToken = AgentToken(http) }, ct);
                return Results.Ok(res);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Unauthorized();
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).AllowAnonymous();

        agentGateway.MapPost("/trial-balance/push", async ([FromBody] PushAgentTrialBalanceRequest req, HttpRequest http, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.PushAgentTrialBalanceAsync(req with { AgentToken = AgentToken(http) }, ct);
                return Results.Ok(res);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Unauthorized();
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).AllowAnonymous();

        g.MapGet("/vouchers", async ([FromQuery] Guid? clientId, [FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, ILedgerSyncService svc, CancellationToken ct) =>
        {
            var res = await svc.GetVouchersAsync(clientId, fromDate, toDate, ct);
            return Results.Ok(res);
        }).RequirePermission(Perms.LedgerSyncRead);

        // 4. 2-Way Outgoing Vouchers (Audit Adjustments)
        g.MapPost("/outgoing-vouchers", async ([FromBody] CreateOutgoingVoucherRequest req, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.CreateOutgoingVoucherAsync(req, ct);
                return Results.Ok(res);
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.LedgerSyncManage);

        g.MapPost("/outgoing-vouchers/{id:guid}/authorize", async (Guid id, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.AuthorizeOutgoingVoucherAsync(id, ct);
                return Results.Ok(res);
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.LedgerSyncPost);

        g.MapGet("/outgoing-vouchers", async ([FromQuery] Guid? clientId, ILedgerSyncService svc, CancellationToken ct) =>
        {
            var res = await svc.GetOutgoingVouchersAsync(clientId, ct);
            return Results.Ok(res);
        }).RequirePermission(Perms.LedgerSyncRead);

        // Agent polling for queued outgoing vouchers
        agentGateway.MapGet("/outgoing-vouchers/pending-queue", async (HttpRequest http, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.GetPendingOutgoingQueueForAgentAsync(AgentToken(http), ct);
                return Results.Ok(res);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Unauthorized();
            }
        }).AllowAnonymous();

        // Agent reports posted voucher status
        agentGateway.MapPost("/outgoing-vouchers/report-status", async ([FromBody] ReportOutgoingVoucherStatusRequest req, HttpRequest http, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var ok = await svc.ReportOutgoingVoucherStatusAsync(req with { AgentToken = AgentToken(http) }, ct);
                return ok ? Results.Ok(new { success = true }) : Results.NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Unauthorized();
            }
        }).AllowAnonymous();

        // 5. AI Bank Feed Auto-Reconciliation Engine
        g.MapPost("/reconciliation/auto-match", async ([FromBody] RunAutoReconciliationRequest req, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.RunAutoReconciliationAsync(req, ct);
                return Results.Ok(res);
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { error = ApiErrors.Safe(ex) });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.LedgerSyncManage);

        g.MapGet("/reconciliation/matches", async ([FromQuery] Guid? clientId, [FromQuery] Guid? bankAccountId, ILedgerSyncService svc, CancellationToken ct) =>
        {
            var res = await svc.GetReconciliationMatchesAsync(clientId, bankAccountId, ct);
            return Results.Ok(res);
        }).RequirePermission(Perms.LedgerSyncRead);

        g.MapPost("/reconciliation/matches/{id:guid}/action", async (Guid id, [FromBody] ReconcileMatchActionRequest req, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.ProcessReconciliationActionAsync(id, req, ct);
                return Results.Ok(res);
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { error = ApiErrors.Safe(ex) });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.LedgerSyncManage);

        g.MapGet("/reconciliation/summary", async ([FromQuery] Guid clientId, [FromQuery] Guid bankAccountId, ILedgerSyncService svc, CancellationToken ct) =>
        {
            try
            {
                var res = await svc.GetReconciliationSummaryAsync(clientId, bankAccountId, ct);
                return Results.Ok(res);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ApiErrors.Safe(ex) });
            }
        }).RequirePermission(Perms.LedgerSyncRead);

        return app;
    }
}
