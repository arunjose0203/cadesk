using CaDesk.Application.Abstractions;
using CaDesk.Domain.Firms;
using CaDesk.Domain.Subscriptions;
using CaDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CaDesk.Api.Tenancy;

/// <summary>
/// Sprint 78.3: after the trial (or a lapsed paid period plus grace) a firm is read-only. Reads, exports, paying,
/// signing in and closing the account still work; every other change gets 402 Payment Required.
/// Off unless Subscriptions:EnforceExpiry=true: switch it on together with self-serve purchase (78.1), so a firm
/// whose trial ends always has a way to pay. Decisions are cached per firm for a minute.
/// </summary>
public sealed class SubscriptionGate(RequestDelegate next, IConfiguration config, IMemoryCache cache)
{
    /// <summary>Routes that keep working for a read-only firm (all of them under these prefixes).</summary>
    private static readonly string[] AlwaysAllowed =
    [
        "/api/auth", "/api/subscriptions", "/api/firm", "/api/legal", "/api/problem-reports", "/api/invoices", "/api/portal",
    ];

    public static string CacheKey(Guid firmId) => $"subscription-access:{firmId:N}";

    public static void InvalidateFirm(IMemoryCache cache, Guid firmId) => cache.Remove(CacheKey(firmId));

    public async Task InvokeAsync(HttpContext ctx, ITenantContext tenant, AppDbContext db, TimeProvider clock)
    {
        if (!config.GetValue("Subscriptions:EnforceExpiry", false) || !tenant.HasTenant || IsRead(ctx.Request.Method) ||
            AlwaysAllowed.Any(p => ctx.Request.Path.StartsWithSegments(p)))
        {
            await next(ctx);
            return;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var key = CacheKey(tenant.FirmId);
        if (!cache.TryGetValue(key, out SubscriptionAccessDecision? decision) ||
            decision is null ||
            (decision.AccessEndsAt is { } until && until <= nowUtc))
        {
            var firm = await db.Firms.AsNoTracking()
                .Where(f => f.Id == tenant.FirmId)
                .Select(f => new { f.PlanCode, f.Status, f.CreatedAt, f.TrialEndsAt })
                .FirstOrDefaultAsync(ctx.RequestAborted);
            var sub = await db.FirmSubscriptions.AsNoTracking()
                .FirstOrDefaultAsync(s => s.FirmId == tenant.FirmId, ctx.RequestAborted);
            var effectiveSub = sub ?? (firm is null ? null : new FirmSubscription
            {
                FirmId = tenant.FirmId,
                PlanTier = firm.PlanCode,
                Status = firm.Status == FirmStatus.Suspended ? SubscriptionStatus.Expired : SubscriptionStatus.Trialing,
                TrialStartsAt = firm.CreatedAt,
                TrialEndsAt = firm.TrialEndsAt ?? firm.CreatedAt.AddDays(SubscriptionAccess.TrialDays)
            });
            decision = firm?.Status == FirmStatus.Suspended
                ? new SubscriptionAccessDecision(SubscriptionAccessLevel.ReadOnly, "Firm account suspended.", null)
                : SubscriptionAccess.Evaluate(firm?.PlanCode, firm?.CreatedAt ?? nowUtc, effectiveSub, nowUtc);
            cache.Set(key, decision, TimeSpan.FromMinutes(1));
        }

        if (decision is { Level: SubscriptionAccessLevel.ReadOnly })
        {
            await Results.Problem(statusCode: StatusCodes.Status402PaymentRequired,
                    title: "Your CaDesk subscription needs attention",
                    detail: $"{decision.Reason} You can still view and export your data. Choose a plan to make changes again.")
                .ExecuteAsync(ctx);
            return;
        }

        await next(ctx);
    }

    private static bool IsRead(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
}
