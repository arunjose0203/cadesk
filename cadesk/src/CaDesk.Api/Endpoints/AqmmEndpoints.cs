using CaDesk.Api.Auth;
using CaDesk.Application.Aqmm;
using CaDesk.Domain.Users;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CaDesk.Api.Endpoints;

public static class AqmmEndpoints
{
    public static IEndpointRouteBuilder MapAqmmEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/aqmm").RequirePlanDesk("aqmm")
            .RequireAuthorization(Policies.FirmMember);

        // Get current firm's AQMM assessment summary
        group.MapGet("/current", async (AqmmService service, string? fy, CancellationToken ct) =>
        {
            var summary = await service.GetOrCreateAssessmentAsync(fy, ct);
            return Results.Ok(summary);
        }).RequirePermission(Perms.AqmmRead);

        // Get all 21 questions with awarded points and criteria
        group.MapGet("/questions", async (AqmmService service, string? fy, CancellationToken ct) =>
        {
            var questions = await service.GetQuestionsAsync(fy, ct);
            return Results.Ok(questions);
        }).RequirePermission(Perms.AqmmRead);

        // Update a single question's response (points, remarks, evidence)
        group.MapPost("/responses", async (AqmmService service, UpdateAqmmResponseRequest req, string? fy, CancellationToken ct) =>
        {
            var summary = await service.UpdateResponseAsync(fy, req, ct);
            return Results.Ok(summary);
        }).RequirePermission(Perms.AqmmManage);

        // Collect live telemetry evidence for AQMM criteria (without auto-awarding partner marks)
        group.MapPost("/auto-score", async (AqmmService service, string? fy, CancellationToken ct) =>
        {
            var result = await service.AutoScoreFromSystemDataAsync(fy, ct);
            return Results.Ok(result);
        }).RequirePermission(Perms.AqmmManage);

        // Get Gap Analysis and recommendations for Level 2 & 3
        group.MapGet("/gap-analysis", async (AqmmService service, string? fy, CancellationToken ct) =>
        {
            var gap = await service.GetGapAnalysisAsync(fy, ct);
            return Results.Ok(gap);
        }).RequirePermission(Perms.AqmmRead);

        // Certify assessment with Lead Partner details and 18-digit UDIN
        group.MapPost("/certify", async (AqmmService service, CertifyAqmmAssessmentRequest req, string? fy, CancellationToken ct) =>
        {
            var summary = await service.CertifyAssessmentAsync(fy, req, ct);
            return Results.Ok(summary);
        }).RequirePermission(Perms.AqmmManage);

        // Export official HTML Peer Review Dossier & Scorecard
        group.MapGet("/dossier", async (AqmmService service, string? fy, CancellationToken ct) =>
        {
            var html = await service.GenerateDossierHtmlAsync(fy, ct);
            return Results.Content(html, "text/html; charset=utf-8");
        }).RequirePermission(Perms.AqmmRead);

        return app;
    }
}
