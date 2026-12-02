using CaDesk.Api.Auth;
using CaDesk.Application.Notifications;
using CaDesk.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace CaDesk.Api.Endpoints;

public static class CommunicationGatewayEndpoints
{
    public static IEndpointRouteBuilder MapCommunicationGatewayEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/communications").WithTags("CommunicationsGateway");

        // Gateway Status & Health
        g.MapGet("/gateway/status", async (CommunicationGatewayService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetGatewayStatusAsync(ct)))
            .RequirePermission(Perms.SettingsManage);

        // Test Dispatches
        g.MapPost("/gateway/test-whatsapp", async ([FromBody] TestWhatsAppRequest req, CommunicationGatewayService svc, CancellationToken ct) =>
            Results.Ok(await svc.SendTestWhatsAppAsync(req, ct)))
            .RequirePermission(Perms.SettingsManage);

        g.MapPost("/gateway/test-email", async ([FromBody] TestEmailRequest req, CommunicationGatewayService svc, CancellationToken ct) =>
            Results.Ok(await svc.SendTestEmailAsync(req, ct)))
            .RequirePermission(Perms.SettingsManage);

        // Statutory Deadlines Campaign Dispatch
        g.MapPost("/deadlines/dispatch", async ([FromBody] StatutoryDispatchFilter filter, CommunicationGatewayService svc, CancellationToken ct) =>
            Results.Ok(await svc.DispatchStatutoryDeadlinesAsync(filter, ct)))
            .RequirePermission(Perms.SettingsManage);

        // SA 505 Confirmations Dispatch
        g.MapPost("/sa505/dispatch", async ([FromBody] Sa505DispatchFilter filter, CommunicationGatewayService svc, CancellationToken ct) =>
            Results.Ok(await svc.DispatchSa505CampaignAsync(filter, ct)))
            .RequirePermission(Perms.AuditManage)
            .RequireFeature(CaDesk.Domain.Features.FeatureKeys.Sa505Public);

        // Portal OTP Dispatch
        g.MapPost("/portal/otp", async ([FromBody] SendPortalOtpRequest req, CommunicationGatewayService svc, CancellationToken ct) =>
            Results.Ok(await svc.SendPortalOtpAsync(req, ct)))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Otp)
            .RequireFeature(CaDesk.Domain.Features.FeatureKeys.PortalOtp);

        // Invoice Delivery Dispatch
        g.MapPost("/invoices/dispatch", async ([FromBody] DispatchInvoiceNotificationRequest req, CommunicationGatewayService svc, CancellationToken ct) =>
            Results.Ok(await svc.DispatchInvoiceAsync(req, ct)))
            .RequirePermission(Perms.BillingManage);

        // Meta WhatsApp Cloud API Webhook Listener
        g.MapGet("/webhook/whatsapp", (
            [FromQuery(Name = "hub.mode")] string? mode,
            [FromQuery(Name = "hub.verify_token")] string? token,
            [FromQuery(Name = "hub.challenge")] string? challenge,
            IConfiguration config) =>
        {
            var expectedToken = config["Notifications:WhatsApp:VerifyToken"];
            if (!string.IsNullOrWhiteSpace(expectedToken) && mode == "subscribe" && token == expectedToken)
            {
                return Results.Content(challenge ?? "", "text/plain");
            }
            return Results.StatusCode(403);
        }).AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Webhook)
            .RequireFeature(CaDesk.Domain.Features.FeatureKeys.WhatsAppWebhook);

        // 76.1: only deliveries signed by Meta with our app secret are processed (X-Hub-Signature-256 over the raw body)
        g.MapPost("/webhook/whatsapp", async (HttpRequest request, IConfiguration config, CommunicationGatewayService svc, CancellationToken ct) =>
        {
            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, ct);
            var raw = buffer.ToArray();
            if (!CaDesk.Api.Notifications.WhatsAppWebhookSignature.IsValid(
                    config["Notifications:WhatsApp:AppSecret"],
                    request.Headers[CaDesk.Api.Notifications.WhatsAppWebhookSignature.Header].ToString(),
                    raw))
            {
                return Results.Unauthorized();
            }

            var json = System.Text.Encoding.UTF8.GetString(raw);
            var ok = await svc.ProcessWhatsAppWebhookAsync(json, ct);
            return Results.Ok(new { status = ok ? "processed" : "ignored" });
        }).AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Webhook)
            .RequireFeature(CaDesk.Domain.Features.FeatureKeys.WhatsAppWebhook);

        return app;
    }
}
