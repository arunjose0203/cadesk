using CaDesk.Api.Auth;
using CaDesk.Application.Abstractions;
using CaDesk.Infrastructure.Audit;
using Microsoft.AspNetCore.Authorization;

namespace CaDesk.Api.Tenancy;

/// <summary>
/// Reads firm_id from the signed token and sets the tenant for this request.
/// An authenticated user without a valid firm_id is refused (403).
/// Anonymous requests pass through with no tenant: they can't see firm data.
/// Anonymous endpoints (sign-up, login, refresh ...) are skipped even if a token is sent:
/// they pick the firm themselves.
/// </summary>
public sealed class TenantMiddleware(RequestDelegate next)
{
    /// <summary>Role on tokens issued to a firm's clients by the client portal login.</summary>
    public const string ClientPortalRole = "client_portal";

    /// <summary>
    /// Routes a client-portal token may call: the client's own portal API. Everything else (staff desks, firm
    /// settings, the staff side of the portal under /api/portal/users) belongs to the firm's own users.
    /// </summary>
    public static bool IsClientPortalPath(PathString path) =>
        path.StartsWithSegments("/api/portal") && !path.StartsWithSegments("/api/portal/users");

    public async Task InvokeAsync(HttpContext ctx, ITenantSetter tenant, RequestContext request)
    {
        request.Ip = ctx.Connection.RemoteIpAddress; // for the audit log (real client IP behind the proxy)
        var anonymousEndpoint = ctx.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null;
        if (ctx.User.Identity?.IsAuthenticated == true && !anonymousEndpoint)
        {
            var firm = ctx.User.FindFirst(AppClaims.FirmId)?.Value;
            if (!Guid.TryParse(firm, out var firmId) || firmId == Guid.Empty)
            {
                await Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                        title: "No firm in token", detail: "This token is not linked to a firm.")
                    .ExecuteAsync(ctx);
                return;
            }

            // A firm's client signed in to the client portal must never reach staff routes, whatever permissions
            // the token carries (it shares the firm id, so RLS alone would let it read the whole firm).
            if (ctx.User.HasClaim(AppClaims.Role, ClientPortalRole) && !IsClientPortalPath(ctx.Request.Path))
            {
                await Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                        title: "Not available in the client portal",
                        detail: "Client portal sign-in can only be used for the client portal.")
                    .ExecuteAsync(ctx);
                return;
            }

            Guid? userId = Guid.TryParse(ctx.User.FindFirst(AppClaims.Subject)?.Value, out var u) ? u : null;
            tenant.Set(firmId, userId, ctx.User.FindFirst(AppClaims.Role)?.Value);
        }

        await next(ctx);
    }
}
