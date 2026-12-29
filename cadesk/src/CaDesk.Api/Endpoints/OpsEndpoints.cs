using CaDesk.Api.Auth;
using CaDesk.Api.Ops;

namespace CaDesk.Api.Endpoints;

public static class OpsEndpoints
{
    private const string OpsIdentityKey = "__CaDeskOpsIdentity";

    public static WebApplication MapOpsEndpoints(this WebApplication app)
    {
        var root = app.MapGroup("/api/ops")
            .AllowAnonymous()
            .AddEndpointFilter(OpsIpFilter)
            .AddEndpointFilter(OpsExceptionFilter)
            .WithTags("Operator Console");

        var auth = root.MapGroup("/auth");

        auth.MapPost("/login", async (OpsLoginRequest req, OpsService ops, CancellationToken ct) =>
            Results.Ok(await ops.LoginAsync(req, ct)));

        auth.MapPost("/verify-mfa", async (OpsMfaVerifyRequest req, OpsService ops, CancellationToken ct) =>
            Results.Ok(await ops.VerifyMfaAsync(req, ct)));

        var secured = root.MapGroup("")
            .AddEndpointFilter(OpsJwtFilter);

        secured.MapGet("/auth/me", async (HttpContext http, OpsService ops, CancellationToken ct) =>
        {
            var actor = GetIdentity(http);
            var dto = await ops.GetCurrentOperatorAsync(actor.OperatorId, ct);
            return dto is null ? Results.Unauthorized() : Results.Ok(dto);
        });

        secured.MapGet("/firms", async (string? q, string? status, string? plan, int? limit, OpsService ops, CancellationToken ct) =>
            Results.Ok(await ops.SearchFirmsAsync(q, status, plan, limit ?? 50, ct)));

        secured.MapGet("/firms/{firmId:guid}", async (Guid firmId, OpsService ops, CancellationToken ct) =>
            await ops.GetFirmDetailAsync(firmId, ct) is { } detail ? Results.Ok(detail) : Results.NotFound());

        secured.MapPost("/firms/{firmId:guid}/set-plan", async (
            Guid firmId, OpsSetPlanRequest req, HttpContext http, OpsService ops, CancellationToken ct) =>
        {
            var ok = await ops.SetFirmPlanAsync(GetIdentity(http), firmId, req, http.Connection.RemoteIpAddress, ct);
            return ok ? Results.Ok(new OpsActionMessageResponse($"Plan updated to {req.PlanCode.Trim().ToUpperInvariant()}.")) : Results.NotFound();
        });

        secured.MapPost("/firms/{firmId:guid}/extend-trial", async (
            Guid firmId, OpsExtendTrialRequest req, HttpContext http, OpsService ops, CancellationToken ct) =>
            await ops.ExtendFirmTrialAsync(GetIdentity(http), firmId, req, http.Connection.RemoteIpAddress, ct) is { } res
                ? Results.Ok(res)
                : Results.NotFound());

        secured.MapPost("/firms/{firmId:guid}/suspend", async (
            Guid firmId, OpsSuspendRequest? req, HttpContext http, OpsService ops, CancellationToken ct) =>
            await ops.SetFirmSuspensionAsync(GetIdentity(http), firmId, suspend: true, req?.Reason, http.Connection.RemoteIpAddress, ct) is { } res
                ? Results.Ok(res)
                : Results.NotFound());

        secured.MapPost("/firms/{firmId:guid}/unsuspend", async (
            Guid firmId, OpsSuspendRequest? req, HttpContext http, OpsService ops, CancellationToken ct) =>
            await ops.SetFirmSuspensionAsync(GetIdentity(http), firmId, suspend: false, req?.Reason, http.Connection.RemoteIpAddress, ct) is { } res
                ? Results.Ok(res)
                : Results.NotFound());

        secured.MapPost("/firms/{firmId:guid}/users/{userId:guid}/reset-mfa", async (
            Guid firmId, Guid userId, HttpContext http, OpsService ops, CancellationToken ct) =>
            await ops.ResetUserMfaAsync(GetIdentity(http), firmId, userId, http.Connection.RemoteIpAddress, ct) is { } res
                ? Results.Ok(res)
                : Results.NotFound());

        secured.MapPost("/firms/{firmId:guid}/users/{userId:guid}/resend-verification", async (
            Guid firmId, Guid userId, HttpContext http, OpsService ops, CancellationToken ct) =>
            await ops.ResendVerificationAsync(GetIdentity(http), firmId, userId, http.Connection.RemoteIpAddress, ct) is { } res
                ? Results.Ok(res)
                : Results.NotFound());

        secured.MapGet("/problem-reports", async (string? status, int? limit, OpsService ops, CancellationToken ct) =>
            Results.Ok(await ops.ListProblemReportsAsync(status, limit ?? 50, ct)));

        secured.MapPost("/problem-reports/{reportId:guid}/status", async (
            Guid reportId, OpsProblemReportStatusRequest req, HttpContext http, OpsService ops, CancellationToken ct) =>
        {
            var ok = await ops.UpdateProblemReportStatusAsync(GetIdentity(http), reportId, req, http.Connection.RemoteIpAddress, ct);
            return ok ? Results.Ok(new OpsActionMessageResponse($"Problem report marked {req.Status}.")) : Results.NotFound();
        });

        return app;
    }

    private static OpsIdentity GetIdentity(HttpContext http) =>
        (OpsIdentity)http.Items[OpsIdentityKey]!;

    private static async ValueTask<object?> OpsIpFilter(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var allowlist = ctx.HttpContext.RequestServices.GetRequiredService<OpsIpAllowlist>();
        if (!allowlist.IsAllowed(ctx.HttpContext.Connection.RemoteIpAddress))
        {
            return Results.Problem(
                title: "Operator console access is not permitted from this network address.",
                statusCode: StatusCodes.Status403Forbidden);
        }
        return await next(ctx);
    }

    private static async ValueTask<object?> OpsJwtFilter(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var header = ctx.HttpContext.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Results.Unauthorized();

        var token = header["Bearer ".Length..].Trim();
        var issuer = ctx.HttpContext.RequestServices.GetRequiredService<OpsTokenIssuer>();
        var (identity, _) = await issuer.ValidateAsync(token, OpsTokenIssuer.OpsAudience);
        if (identity is null)
            return Results.Unauthorized();

        ctx.HttpContext.Items[OpsIdentityKey] = identity;
        return await next(ctx);
    }

    private static async ValueTask<object?> OpsExceptionFilter(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        try
        {
            return await next(ctx);
        }
        catch (AuthFailedException ex)
        {
            return Results.Problem(title: ex.Message, statusCode: ex.StatusCode);
        }
        catch (ArgumentException ex)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [ex.Message] });
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(title: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
