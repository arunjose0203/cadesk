using System.Security.Claims;
using System.Text;
using CaDesk.Api.Auth;
using CaDesk.Application.Billing;
using CaDesk.Application.Subscriptions;
using CaDesk.Domain.Users;

namespace CaDesk.Api.Endpoints;

public static class SubscriptionEndpoints
{
    public static IEndpointRouteBuilder MapSubscriptionEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/subscriptions").WithTags("Subscriptions");

        // 1. Get current firm subscription status, limits, trial countdown
        g.MapGet("/status", async (SubscriptionService svc, CancellationToken ct) =>
        {
            var status = await svc.GetSubscriptionStatusAsync(ct);
            return Results.Ok(status);
        });

        // 1b. Which desks the plan opens, and its user and client limits (Sprint 71)
        g.MapGet("/desks", async (PlanAccessService plans, CancellationToken ct) => Results.Ok(await plans.GetDesksAsync(ct)));

        // 2. Get available pricing plans and features
        g.MapGet("/plans", (SubscriptionService svc) =>
        {
            var plans = svc.GetAvailablePlans();
            return Results.Ok(plans);
        });

        // 3. Upgrade / create self-serve checkout link and GST pro-forma invoice
        g.MapPost("/upgrade", async (UpgradePlanRequest req, SubscriptionService svc, TransactionalEmailSender urls, CancellationToken ct) =>
        {
            var result = await svc.UpgradePlanAsync(req, ct, urls.ResolveBaseUrl());
            return Results.Ok(result);
        }).RequirePermission(Perms.SettingsManage);

        // 3b. Downgrade commercial tier while preserving existing data (Sprint 78.3)
        g.MapPost("/downgrade", async (DowngradePlanRequest req, SubscriptionService svc, CancellationToken ct) =>
        {
            var status = await svc.DowngradePlanAsync(req.TargetTier, ct);
            return Results.Ok(status);
        }).RequirePermission(Perms.SettingsManage);

        // 4. Get invoice history
        g.MapGet("/invoices", async (SubscriptionService svc, CancellationToken ct) =>
        {
            var invoices = await svc.GetSubscriptionInvoicesAsync(ct);
            return Results.Ok(invoices);
        }).RequirePermission(Perms.SettingsManage);

        // 4b. Download official SAC 998311 GST tax invoice PDF (Sprint 78.2)
        g.MapGet("/invoices/{id:guid}/pdf", async (Guid id, SubscriptionService svc, CancellationToken ct) =>
        {
            var (pdf, fileName) = await svc.GetInvoicePdfAsync(id, ct);
            return Results.File(pdf, "application/pdf", fileName);
        }).RequirePermission(Perms.SettingsManage);

        // 4d. Ask Razorpay whether this order has been paid (return from the payment page, or "Check payment")
        g.MapPost("/invoices/{id:guid}/confirm-payment", async (Guid id, SubscriptionService svc, CancellationToken ct) =>
            Results.Ok(await svc.ConfirmPaymentAsync(id, ct)))
            .RequirePermission(Perms.SettingsManage);

        // 4c. CaDesk platform Razorpay webhook (Sprint 78.1: HMAC-signed, idempotent)
        app.MapPost("/api/subscriptions/webhooks/razorpay", async (HttpRequest req, SubscriptionService svc, CancellationToken ct) =>
        {
            string body;
            using (var reader = new StreamReader(req.Body, Encoding.UTF8))
                body = await reader.ReadToEndAsync(ct);
            var outcome = await svc.HandlePlatformRazorpayWebhookAsync(body, req.Headers["X-Razorpay-Signature"].ToString(), ct);
            return outcome switch
            {
                WebhookOutcome.BadSignature => Results.Unauthorized(),
                WebhookOutcome.NotConfigured => Results.StatusCode(StatusCodes.Status503ServiceUnavailable),
                WebhookOutcome.UnknownFirm => Results.NotFound(),
                _ => Results.Ok(new { outcome = outcome.ToString() }),
            };
        })
        .AllowAnonymous()
        .DisableAntiforgery()
        .RequireRateLimiting(RateLimitPolicies.Webhook)
        .WithTags("Subscriptions");

        // 5. 1-Click Demo Firm Seeder (pre-loads Apex Global, Bharat Steel, Vanguard Diagnostics)
        g.MapPost("/seed-demo", async (ClaimsPrincipal user, SubscriptionService svc, CancellationToken ct) =>
        {
            var userId = Guid.Parse(user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await svc.SeedDemoDataAsync(userId, ct);
            return Results.Ok(result);
        }).RequirePermission(Perms.SettingsManage);

        // 6. Purge Demo Data
        g.MapPost("/purge-demo", async (SubscriptionService svc, CancellationToken ct) =>
        {
            var result = await svc.PurgeDemoDataAsync(ct);
            return Results.Ok(result);
        }).RequirePermission(Perms.SettingsManage);

        return app;
    }
}

public sealed record DowngradePlanRequest(string TargetTier);
