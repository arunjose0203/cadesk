using System.Text;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Clients;
using CaDesk.Application.Documents;
using CaDesk.Domain.Aqmm;
using CaDesk.Domain.Audit;
using CaDesk.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.Aqmm;

public class AqmmService(IAppDbContext db, ITenantContext tenant)
{
    private static string ResolveFinancialYear(string? financialYear)
    {
        if (string.IsNullOrWhiteSpace(financialYear))
            return NumberFormat.FinancialYear(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5)), 4);

        var trimmed = financialYear.Trim();
        if (!DocumentRules.IsValidFy(trimmed, 4))
            throw new RequestValidationException("fy", "Financial year must be in YYYY-YY format (e.g. 2026-27).");

        return trimmed;
    }

    public async Task<AqmmAssessmentSummaryDto> GetOrCreateAssessmentAsync(string? financialYear = null, CancellationToken ct = default)
    {
        var resolvedFy = ResolveFinancialYear(financialYear);
        var assessment = await db.AqmmAssessments
            .FirstOrDefaultAsync(a => a.FirmId == tenant.FirmId && a.FinancialYear == resolvedFy, ct);

        if (assessment == null)
        {
            assessment = new AqmmAssessment
            {
                FinancialYear = resolvedFy,
                Status = AqmmAssessmentStatus.Draft,
                MaxPossibleScore = AqmmEngine.MaxTotal,
                TotalScore = 0,
                OverallPercentage = 0m,
                MaturityLevel = AqmmMaturityLevel.Level1,
                SectionAScore = 0,
                SectionBScore = 0,
                SectionCScore = 0
            };
            db.AqmmAssessments.Add(assessment);
            await db.SaveChangesAsync(ct);

            // Seed standard 21 questions for this assessment
            foreach (var q in AqmmEngine.StandardQuestions)
            {
                var response = new AqmmResponse
                {
                    AssessmentId = assessment.Id,
                    QuestionCode = q.Code,
                    Section = q.Section,
                    MaxPoints = q.MaxPoints,
                    AwardedPoints = 0,
                    PartnerRemarks = null,
                    EvidenceReference = null,
                    IsAutoEvaluated = false
                };
                db.AqmmResponses.Add(response);
            }
            await db.SaveChangesAsync(ct);
        }

        return await BuildSummaryDtoAsync(assessment, ct);
    }

    public async Task<IReadOnlyList<AqmmQuestionResponseDto>> GetQuestionsAsync(string? financialYear = null, CancellationToken ct = default)
    {
        var resolvedFy = ResolveFinancialYear(financialYear);
        var assessment = await GetOrCreateAssessmentEntityAsync(resolvedFy, ct);
        var responses = await db.AqmmResponses
            .AsNoTracking()
            .Where(r => r.FirmId == tenant.FirmId && r.AssessmentId == assessment.Id)
            .ToDictionaryAsync(r => r.QuestionCode, ct);

        var list = new List<AqmmQuestionResponseDto>();
        foreach (var def in AqmmEngine.StandardQuestions)
        {
            responses.TryGetValue(def.Code, out var resp);
            list.Add(new AqmmQuestionResponseDto(
                ResponseId: resp?.Id,
                QuestionCode: def.Code,
                Section: def.Section,
                Title: def.Title,
                Description: def.Description,
                MaxPoints: def.MaxPoints,
                AwardedPoints: resp?.AwardedPoints ?? 0,
                Criteria: def.Criteria,
                PartnerRemarks: resp?.PartnerRemarks,
                EvidenceReference: resp?.EvidenceReference,
                IsAutoEvaluated: resp?.IsAutoEvaluated ?? false,
                AutoEvaluationKey: def.AutoEvaluationKey
            ));
        }

        return list;
    }

    public async Task<AqmmAssessmentSummaryDto> UpdateResponseAsync(string? financialYear, UpdateAqmmResponseRequest req, CancellationToken ct = default)
    {
        var resolvedFy = ResolveFinancialYear(financialYear);
        var assessment = await GetOrCreateAssessmentEntityAsync(resolvedFy, ct);
        var qDef = AqmmEngine.StandardQuestions.FirstOrDefault(q => q.Code == req.QuestionCode)
            ?? throw new ArgumentException($"Unknown AQMM question code '{req.QuestionCode}'");

        if (req.AwardedPoints < 0 || req.AwardedPoints > qDef.MaxPoints)
            throw new RequestValidationException("awardedPoints", $"Awarded points for {qDef.Code} must be between 0 and {qDef.MaxPoints}.");

        var response = await db.AqmmResponses
            .FirstOrDefaultAsync(r => r.FirmId == tenant.FirmId && r.AssessmentId == assessment.Id && r.QuestionCode == req.QuestionCode, ct);

        if (response == null)
        {
            response = new AqmmResponse
            {
                AssessmentId = assessment.Id,
                QuestionCode = qDef.Code,
                Section = qDef.Section,
                MaxPoints = qDef.MaxPoints
            };
            db.AqmmResponses.Add(response);
        }

        response.AwardedPoints = req.AwardedPoints;
        response.PartnerRemarks = req.PartnerRemarks?.Trim();
        response.EvidenceReference = req.EvidenceReference?.Trim();
        response.IsAutoEvaluated = response.EvidenceReference?.StartsWith(EvidencePrefix, StringComparison.Ordinal) == true;
        if (assessment.Status == AqmmAssessmentStatus.Certified)
        {
            // the UDIN certified the old figures
            assessment.Status = AqmmAssessmentStatus.Draft;
            assessment.Udin = null;
            assessment.CertifiedAt = null;
        }

        await db.SaveChangesAsync(ct);

        // Recompute section totals and overall level
        await RecalculateAssessmentTotalsAsync(assessment, ct);

        return await BuildSummaryDtoAsync(assessment, ct);
    }

    public async Task<AutoScoreResultDto> AutoScoreFromSystemDataAsync(string? financialYear = null, CancellationToken ct = default)
    {
        var resolvedFy = ResolveFinancialYear(financialYear);
        var assessment = await GetOrCreateAssessmentEntityAsync(resolvedFy, ct);
        var responses = await db.AqmmResponses // tracked: the evidence is written onto these rows
            .Where(r => r.FirmId == tenant.FirmId && r.AssessmentId == assessment.Id)
            .ToDictionaryAsync(r => r.QuestionCode, ct);

        if (assessment.Status == AqmmAssessmentStatus.Certified)
            throw new BusinessRuleException("This assessment is certified. Change a score to reopen it before collecting evidence.");

        var collected = 0;
        foreach (var def in AqmmEngine.StandardQuestions)
        {
            if (string.IsNullOrEmpty(def.AutoEvaluationKey) || !responses.TryGetValue(def.Code, out var resp)) continue;
            // the partner's own evidence is never replaced
            if (!string.IsNullOrWhiteSpace(resp.EvidenceReference) && !resp.EvidenceReference.StartsWith(EvidencePrefix, StringComparison.Ordinal)) continue;
            if (await CollectEvidenceAsync(def.AutoEvaluationKey, resolvedFy, ct) is not { } evidence) continue;

            resp.EvidenceReference = $"{EvidencePrefix} on {DateTime.UtcNow.AddHours(5.5):dd-MM-yyyy}: {evidence}";
            resp.IsAutoEvaluated = true;
            collected++;
        }

        await db.SaveChangesAsync(ct);

        return new AutoScoreResultDto(
            TotalScoreBefore: assessment.TotalScore,
            TotalScoreAfter: assessment.TotalScore,
            AutoScoredCount: collected,
            MaturityLevel: assessment.MaturityLevel,
            Message: $"Evidence from CaDesk added to {collected} questions. No marks were given: read the evidence and choose each score yourself."
        );
    }

    public async Task<AqmmGapAnalysisDto> GetGapAnalysisAsync(string? financialYear = null, CancellationToken ct = default)
    {
        var resolvedFy = ResolveFinancialYear(financialYear);
        var assessment = await GetOrCreateAssessmentEntityAsync(resolvedFy, ct);
        var responses = await db.AqmmResponses
            .AsNoTracking()
            .Where(r => r.FirmId == tenant.FirmId && r.AssessmentId == assessment.Id)
            .ToDictionaryAsync(r => r.QuestionCode, ct);

        var (l2Gap, l3Gap) = AqmmEngine.CalculateGaps(assessment.TotalScore);
        var recommendations = new List<AqmmRecommendationDto>();

        foreach (var def in AqmmEngine.StandardQuestions)
        {
            responses.TryGetValue(def.Code, out var resp);
            var awarded = resp?.AwardedPoints ?? 0;
            var gain = def.MaxPoints - awarded;

            if (gain > 0)
            {
                var priority = gain >= 20 ? "High" : (gain >= 10 ? "Medium" : "Low");
                var remedialAction = GetRemedialActionForQuestion(def.Code);

                recommendations.Add(new AqmmRecommendationDto(
                    QuestionCode: def.Code,
                    Title: def.Title,
                    Section: def.Section,
                    CurrentPoints: awarded,
                    MaxPoints: def.MaxPoints,
                    PotentialGain: gain,
                    RemedialAction: remedialAction,
                    Priority: priority
                ));
            }
        }

        // Sort by potential gain descending (highest impact actions first)
        recommendations = recommendations.OrderByDescending(r => r.PotentialGain).ToList();

        return new AqmmGapAnalysisDto(
            CurrentScore: assessment.TotalScore,
            CurrentLevel: assessment.MaturityLevel,
            PointsNeededForLevel2: l2Gap,
            PointsNeededForLevel3: l3Gap,
            TopRecommendations: recommendations
        );
    }

    public async Task<AqmmAssessmentSummaryDto> CertifyAssessmentAsync(string? financialYear, CertifyAqmmAssessmentRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.LeadPartnerName))
            throw new ArgumentException("Lead Partner Name is required for certification.");
        if (string.IsNullOrWhiteSpace(req.PartnerMembershipNo))
            throw new ArgumentException("Partner Membership Number is required.");
        if (string.IsNullOrWhiteSpace(req.FirmRegistrationNo))
            throw new ArgumentException("Firm Registration Number (FRN) is required.");
        if (!AuditorReportEngine.IsValidUdin(req.Udin))
            throw new ArgumentException($"UDIN '{req.Udin}' is invalid. ICAI UDIN must be exactly 18 alphanumeric characters.");

        var resolvedFy = ResolveFinancialYear(financialYear);
        var assessment = await GetOrCreateAssessmentEntityAsync(resolvedFy, ct);
        assessment.LeadPartnerName = req.LeadPartnerName.Trim();
        assessment.PartnerMembershipNo = req.PartnerMembershipNo.Trim();
        assessment.FirmRegistrationNo = req.FirmRegistrationNo.Trim();
        assessment.Udin = req.Udin.Trim().ToUpperInvariant();
        assessment.Status = AqmmAssessmentStatus.Certified;
        assessment.CertifiedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return await BuildSummaryDtoAsync(assessment, ct);
    }

    public async Task<string> GenerateDossierHtmlAsync(string? financialYear = null, CancellationToken ct = default)
    {
        var resolvedFy = ResolveFinancialYear(financialYear);
        var assessment = await GetOrCreateAssessmentEntityAsync(resolvedFy, ct);
        var questions = await GetQuestionsAsync(resolvedFy, ct);
        var gap = await GetGapAnalysisAsync(resolvedFy, ct);
        var firm = await db.Firms.FirstOrDefaultAsync(f => f.Id == tenant.FirmId, ct);
        var firmName = firm?.Name ?? "Chartered Accountants";

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"en\">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset=\"utf-8\">");
        sb.AppendLine($"<title>ICAI AQMM v1.0 Evaluation Dossier - {Html.E(firmName)} (FY {Html.E(resolvedFy)})</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { font-family: 'Segoe UI', Arial, sans-serif; margin: 40px; color: #1e293b; background: #fff; line-height: 1.5; }");
        sb.AppendLine(".header-box { border: 2px solid #0f172a; padding: 24px; border-radius: 8px; margin-bottom: 28px; background: #f8fafc; }");
        sb.AppendLine(".title { font-size: 24px; font-weight: 700; color: #0f172a; margin: 0 0 6px 0; text-transform: uppercase; }");
        sb.AppendLine(".subtitle { font-size: 14px; color: #475569; margin: 0 0 16px 0; }");
        sb.AppendLine(".badge { display: inline-block; padding: 6px 14px; font-weight: 700; border-radius: 20px; font-size: 13px; text-transform: uppercase; }");
        sb.AppendLine(".level-3 { background: #dcfce7; color: #15803d; border: 1px solid #86efac; }");
        sb.AppendLine(".level-2 { background: #fef3c7; color: #b45309; border: 1px solid #fcd34d; }");
        sb.AppendLine(".level-1 { background: #fee2e2; color: #b91c1c; border: 1px solid #fca5a5; }");
        sb.AppendLine(".metrics-grid { display: grid; grid-template-columns: repeat(4, 1fr); gap: 16px; margin: 24px 0; }");
        sb.AppendLine(".metric-card { border: 1px solid #e2e8f0; padding: 16px; border-radius: 6px; text-align: center; background: #fff; }");
        sb.AppendLine(".metric-val { font-size: 26px; font-weight: 700; color: #0f172a; margin: 6px 0 2px 0; }");
        sb.AppendLine(".metric-lbl { font-size: 12px; color: #64748b; text-transform: uppercase; letter-spacing: 0.5px; }");
        sb.AppendLine("table { width: 100%; border-collapse: collapse; margin: 18px 0; font-size: 13px; }");
        sb.AppendLine("th, td { border: 1px solid #cbd5e1; padding: 10px 12px; text-align: left; }");
        sb.AppendLine("th { background: #f1f5f9; font-weight: 600; color: #334155; }");
        sb.AppendLine(".sec-header { background: #e2e8f0; font-weight: 700; color: #0f172a; font-size: 14px; }");
        sb.AppendLine(".sign-box { margin-top: 40px; border-top: 2px dashed #94a3b8; padding-top: 20px; display: flex; justify-content: space-between; }");
        sb.AppendLine("@media print { body { margin: 15mm; } .no-print { display: none; } }");
        sb.AppendLine("</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");

        var levelClass = assessment.MaturityLevel == AqmmMaturityLevel.Level3 ? "level-3" : (assessment.MaturityLevel == AqmmMaturityLevel.Level2 ? "level-2" : "level-1");

        // Header
        sb.AppendLine("<div class=\"header-box\">");
        sb.AppendLine($"<div class=\"title\">ICAI Audit Quality Maturity Model (AQMM v1.0) Self-Assessment Dossier</div>");
        sb.AppendLine($"<div class=\"subtitle\">Centre for Audit Quality (CAQ) Directorate — The Institute of Chartered Accountants of India</div>");
        sb.AppendLine($"<p style=\"margin: 0;\"><strong>Audit Firm:</strong> {Html.E(firmName)} &nbsp;|&nbsp; <strong>Financial Year:</strong> {Html.E(resolvedFy)} &nbsp;|&nbsp; <strong>Evaluation Date:</strong> {DateTime.UtcNow:dd MMMM yyyy}</p>");
        sb.AppendLine($"<div style=\"margin-top: 14px;\"><span class=\"badge {levelClass}\">ICAI AQMM Classification: {Html.E(assessment.MaturityLevel)} ({assessment.TotalScore} / 600 Points — {assessment.OverallPercentage}%)</span></div>");
        sb.AppendLine("</div>");

        // Summary Scorecards Grid
        sb.AppendLine("<div class=\"metrics-grid\">");
        sb.AppendLine($"<div class=\"metric-card\"><div class=\"metric-lbl\">Section A: Operations</div><div class=\"metric-val\">{assessment.SectionAScore} <span style=\"font-size:14px;color:#64748b;\">/ 190</span></div><div style=\"font-size:12px;color:#047857;\">{(assessment.SectionAScore * 100.0 / 190):F1}%</div></div>");
        sb.AppendLine($"<div class=\"metric-card\"><div class=\"metric-lbl\">Section B: Human Resources</div><div class=\"metric-val\">{assessment.SectionBScore} <span style=\"font-size:14px;color:#64748b;\">/ 110</span></div><div style=\"font-size:12px;color:#047857;\">{(assessment.SectionBScore * 100.0 / 110):F1}%</div></div>");
        sb.AppendLine($"<div class=\"metric-card\"><div class=\"metric-lbl\">Section C: Audit Execution</div><div class=\"metric-val\">{assessment.SectionCScore} <span style=\"font-size:14px;color:#64748b;\">/ 300</span></div><div style=\"font-size:12px;color:#047857;\">{(assessment.SectionCScore * 100.0 / 300):F1}%</div></div>");
        sb.AppendLine($"<div class=\"metric-card\"><div class=\"metric-lbl\">Overall Maturity</div><div class=\"metric-val\">{assessment.TotalScore} <span style=\"font-size:14px;color:#64748b;\">/ 600</span></div><div style=\"font-size:12px;font-weight:700;\">{Html.E(assessment.MaturityLevel)}</div></div>");
        sb.AppendLine("</div>");

        // Questionnaire Breakdown Table
        sb.AppendLine("<h3>Detailed Questionnaire Evaluation Matrix</h3>");
        sb.AppendLine("<table>");
        sb.AppendLine("<thead><tr><th style=\"width:10%;\">Code</th><th style=\"width:30%;\">Criteria & Parameters</th><th style=\"width:10%;text-align:center;\">Max Pts</th><th style=\"width:10%;text-align:center;\">Awarded</th><th style=\"width:25%;\">Partner Remarks</th><th style=\"width:15%;\">Evidence Cited</th></tr></thead>");
        sb.AppendLine("<tbody>");

        string currentSection = "";
        foreach (var q in questions)
        {
            if (q.Section != currentSection)
            {
                currentSection = q.Section;
                var secTitle = currentSection == AqmmSection.PracticeManagement ? "SECTION A: Practice Management - Operations (Max 190 Pts)" :
                               (currentSection == AqmmSection.HumanResources ? "SECTION B: Human Resource Management (Max 110 Pts)" : "SECTION C: Audit Execution & Review (Max 300 Pts)");
                sb.AppendLine($"<tr class=\"sec-header\"><td colspan=\"6\">{Html.E(secTitle)}</td></tr>");
            }

            sb.AppendLine("<tr>");
            sb.AppendLine($"<td><strong>{Html.E(q.QuestionCode)}</strong></td>");
            sb.AppendLine($"<td><strong>{Html.E(q.Title)}</strong><br/><span style=\"color:#64748b;font-size:11px;\">{Html.E(q.Description)}</span></td>");
            sb.AppendLine($"<td style=\"text-align:center;\">{q.MaxPoints}</td>");
            sb.AppendLine($"<td style=\"text-align:center;font-weight:700;color:{(q.AwardedPoints == q.MaxPoints ? "#166534" : "#b45309")};\">{q.AwardedPoints}</td>");
            sb.AppendLine($"<td>{Html.E(q.PartnerRemarks ?? "No remark entered")}</td>");
            sb.AppendLine($"<td><span style=\"font-size:11px;color:#475569;\">{Html.E(q.EvidenceReference ?? "No evidence entered")}</span></td>");
            sb.AppendLine("</tr>");
        }
        sb.AppendLine("</tbody></table>");

        // Gap Analysis & Action Plan
        if (gap.TopRecommendations.Count > 0)
        {
            sb.AppendLine("<h3>Gap Analysis & Quality Enhancement Roadmap</h3>");
            sb.AppendLine($"<p>To achieve <strong>Level 3 Excellence (&ge; 510 Points)</strong>, the firm requires an additional <strong>{gap.PointsNeededForLevel3} points</strong>. Priority remediation roadmap:</p>");
            sb.AppendLine("<table>");
            sb.AppendLine("<thead><tr><th>Code</th><th>Audit Quality Area</th><th>Current</th><th>Max</th><th>Potential Gain</th><th>Priority</th><th>Remedial Action Required</th></tr></thead>");
            sb.AppendLine("<tbody>");
            foreach (var r in gap.TopRecommendations.Take(5))
            {
                sb.AppendLine("<tr>");
                sb.AppendLine($"<td><strong>{Html.E(r.QuestionCode)}</strong></td>");
                sb.AppendLine($"<td>{Html.E(r.Title)}</td>");
                sb.AppendLine($"<td style=\"text-align:center;\">{r.CurrentPoints}</td>");
                sb.AppendLine($"<td style=\"text-align:center;\">{r.MaxPoints}</td>");
                sb.AppendLine($"<td style=\"text-align:center;font-weight:700;color:#15803d;\">+{r.PotentialGain}</td>");
                sb.AppendLine($"<td style=\"text-align:center;\"><strong>{Html.E(r.Priority)}</strong></td>");
                sb.AppendLine($"<td>{Html.E(r.RemedialAction)}</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
        }

        // Partner Certification & UDIN Seal
        sb.AppendLine("<div class=\"sign-box\">");
        sb.AppendLine("<div>");
        sb.AppendLine($"<p><strong>Firm Registration No (FRN):</strong> {Html.E(assessment.FirmRegistrationNo ?? "[FRN not entered]")}</p>");
        sb.AppendLine($"<p><strong>Lead Partner:</strong> {Html.E(assessment.LeadPartnerName ?? "[Not certified]")}</p>");
        sb.AppendLine($"<p><strong>ICAI Membership No:</strong> {Html.E(assessment.PartnerMembershipNo ?? "[Membership No. not entered]")}</p>");
        sb.AppendLine("</div>");
        sb.AppendLine("<div style=\"text-align: right;\">");
        sb.AppendLine($"<p><strong>UDIN:</strong> <span style=\"font-family: monospace; font-weight:700; font-size:14px; background:#f1f5f9; padding:4px 8px; border:1px solid #cbd5e1;\">{Html.E(assessment.Udin ?? "PENDING CERTIFICATION")}</span></p>");
        sb.AppendLine($"<p><strong>Certified On:</strong> {assessment.CertifiedAt?.ToString("dd-MMM-yyyy HH:mm:ss 'UTC'") ?? "Draft"}</p>");
        sb.AppendLine("<p style=\"color: #64748b; font-size: 11px;\">Self-assessment prepared in CaDesk.</p>");
        sb.AppendLine("</div>");
        sb.AppendLine("</div>");

        sb.AppendLine("</body>");
        sb.AppendLine("</html>");

        return sb.ToString();
    }

    private async Task<AqmmAssessment> GetOrCreateAssessmentEntityAsync(string financialYear, CancellationToken ct)
    {
        var assessment = await db.AqmmAssessments
            .FirstOrDefaultAsync(a => a.FirmId == tenant.FirmId && a.FinancialYear == financialYear, ct);
        if (assessment == null)
        {
            await GetOrCreateAssessmentAsync(financialYear, ct);
            assessment = await db.AqmmAssessments
                .FirstAsync(a => a.FirmId == tenant.FirmId && a.FinancialYear == financialYear, ct);
        }
        return assessment;
    }

    private async Task RecalculateAssessmentTotalsAsync(AqmmAssessment assessment, CancellationToken ct)
    {
        var responses = await db.AqmmResponses
            .Where(r => r.FirmId == tenant.FirmId && r.AssessmentId == assessment.Id)
            .ToListAsync(ct);

        var secA = responses.Where(r => r.Section == AqmmSection.PracticeManagement).Sum(r => r.AwardedPoints);
        var secB = responses.Where(r => r.Section == AqmmSection.HumanResources).Sum(r => r.AwardedPoints);
        var secC = responses.Where(r => r.Section == AqmmSection.AuditExecution).Sum(r => r.AwardedPoints);

        assessment.SectionAScore = Math.Min(secA, AqmmEngine.MaxSectionA);
        assessment.SectionBScore = Math.Min(secB, AqmmEngine.MaxSectionB);
        assessment.SectionCScore = Math.Min(secC, AqmmEngine.MaxSectionC);
        assessment.TotalScore = assessment.SectionAScore + assessment.SectionBScore + assessment.SectionCScore;
        assessment.OverallPercentage = Math.Round((decimal)assessment.TotalScore * 100m / AqmmEngine.MaxTotal, 2);
        assessment.MaturityLevel = AqmmEngine.CalculateMaturityLevel(assessment.TotalScore);

        await db.SaveChangesAsync(ct);
    }

    private async Task<AqmmAssessmentSummaryDto> BuildSummaryDtoAsync(AqmmAssessment assessment, CancellationToken ct)
    {
        var (l2Gap, l3Gap) = AqmmEngine.CalculateGaps(assessment.TotalScore);
        var responses = await db.AqmmResponses
            .AsNoTracking()
            .Where(r => r.FirmId == tenant.FirmId && r.AssessmentId == assessment.Id)
            .ToListAsync(ct);

        var totalQuestions = AqmmEngine.StandardQuestions.Count;
        var answeredQuestions = responses.Count(r => r.AwardedPoints > 0);

        return new AqmmAssessmentSummaryDto(
            Id: assessment.Id,
            FinancialYear: assessment.FinancialYear,
            Status: assessment.Status,
            TotalScore: assessment.TotalScore,
            MaxPossibleScore: assessment.MaxPossibleScore,
            OverallPercentage: assessment.OverallPercentage,
            MaturityLevel: assessment.MaturityLevel,
            SectionAScore: assessment.SectionAScore,
            SectionBScore: assessment.SectionBScore,
            SectionCScore: assessment.SectionCScore,
            SectionAPercentage: Math.Round((decimal)assessment.SectionAScore * 100m / AqmmEngine.MaxSectionA, 1),
            SectionBPercentage: Math.Round((decimal)assessment.SectionBScore * 100m / AqmmEngine.MaxSectionB, 1),
            SectionCPercentage: Math.Round((decimal)assessment.SectionCScore * 100m / AqmmEngine.MaxSectionC, 1),
            Level2Gap: l2Gap,
            Level3Gap: l3Gap,
            LeadPartnerName: assessment.LeadPartnerName,
            PartnerMembershipNo: assessment.PartnerMembershipNo,
            FirmRegistrationNo: assessment.FirmRegistrationNo,
            Udin: assessment.Udin,
            CertifiedAt: assessment.CertifiedAt,
            TotalQuestionsCount: totalQuestions,
            AnsweredQuestionsCount: answeredQuestions
        );
    }

    private const string EvidencePrefix = "CaDesk records";

    /// <summary>
    /// What this firm's own records show for a question, as counts, or null where CaDesk holds nothing about it.
    /// It never awards marks: having a feature is not evidence that the firm uses it, and the score is the partner's to give.
    /// </summary>
    private async Task<string?> CollectEvidenceAsync(string key, string fy, CancellationToken ct)
    {
        var from = int.TryParse(fy.Split('-')[0], out var start) && start is > 1900 and < 2200
            ? new DateOnly(start, 4, 1) : throw new RequestValidationException("fy", $"'{fy}' is not a financial year.");
        var to = from.AddYears(1);
        var audits = db.AuditEngagements.Where(a => a.FinancialYear == fy);
        switch (key)
        {
            case "KYC_COMPLETION":
                var active = db.Clients.Where(c => c.IsActive);
                var clients = await active.CountAsync(ct);
                var signed = await active.CountAsync(c => db.EngagementLetters.Any(l => l.ClientId == c.Id && l.FinancialYear == fy
                    && (l.Status == Domain.Engagements.EngagementStatus.Accepted || l.Status == Domain.Engagements.EngagementStatus.SignedDigitally)), ct);
                var verified = await active.CountAsync(c => db.ClientKycRecords.Any(k => k.ClientId == c.Id
                    && k.VerificationStatus == Domain.Engagements.KycVerificationStatus.Verified), ct);
                return $"{signed} of {clients} clients have an accepted engagement letter for FY {fy}; {verified} of {clients} have verified KYC.";
            case "FEE_RELIANCE":
                var fees = await db.Invoices.Where(i => i.IssueDate >= from && i.IssueDate < to
                        && i.Status != Domain.Billing.InvoiceStatus.Draft && i.Status != Domain.Billing.InvoiceStatus.Cancelled)
                    .GroupBy(i => i.ClientId).Select(g => g.Sum(i => i.Subtotal)).ToListAsync(ct);
                return fees.Sum() > 0 ? $"The largest client is {fees.Max() * 100m / fees.Sum():F1}% of the fees invoiced in FY {fy}, across {fees.Count} clients." : $"No fees were invoiced in FY {fy}.";
            case "CLIENT_PORTAL":
                return $"{await db.ClientPortalUsers.CountAsync(u => u.IsActive, ct)} active client portal users.";
            case "RESOURCE_ALLOCATION":
                var hours = db.TimeEntries.Where(x => x.Date >= from && x.Date < to);
                return $"{await hours.SumAsync(x => x.Hours, ct):0.#} hours recorded by {await hours.Select(x => x.UserId).Distinct().CountAsync(ct)} people in FY {fy}.";
            case "SQC1_FRAMEWORK":
                return $"{await audits.CountAsync(a => a.IsArchived, ct)} of {await audits.CountAsync(ct)} audits for FY {fy} are archived.";
            case "MATERIALITY_CALC":
                return $"{await audits.CountAsync(a => a.OverallMateriality > 0, ct)} of {await audits.CountAsync(ct)} audits for FY {fy} have materiality worked out.";
            case "EQR_REVIEWS":
                return $"{await audits.CountAsync(a => a.EqrRequired && a.EqrStatus == EqrReviewStatus.ClearanceGranted, ct)} of {await audits.CountAsync(a => a.EqrRequired, ct)} audits needing a quality review for FY {fy} are cleared.";
            case "SA230_DOSSIER":
                return $"{await db.AuditWorkingPapers.CountAsync(w => audits.Any(a => a.Id == w.EngagementId), ct)} working papers across {await audits.CountAsync(ct)} audits for FY {fy}.";
            case "AUTOMATED_AUDIT_TOOLS":
                return $"{await db.TrialBalanceImports.CountAsync(x => x.FinancialYear == fy, ct)} trial balances imported for FY {fy}.";
            case "SA505_CONFIRMATIONS":
                var sent = db.ExternalConfirmations.Where(c => audits.Any(a => a.Id == c.AuditEngagementId) && c.Status != ConfirmationStatus.Draft && c.Status != ConfirmationStatus.Cancelled);
                return $"{await sent.CountAsync(c => c.Status != ConfirmationStatus.Sent, ct)} of {await sent.CountAsync(ct)} external confirmations sent for FY {fy} are resolved.";
            case "SA700_REPORTING":
                return $"{await db.AuditorReports.CountAsync(r => r.Status == "IssuedWithUdin" && audits.Any(a => a.Id == r.AuditEngagementId), ct)} audit reports issued with a UDIN for FY {fy}.";
            default: // independence declarations and IT security are not recorded in CaDesk
                return null;
        }
    }

    private string GetRemedialActionForQuestion(string code)
    {
        return code switch
        {
            "AQMM-A1" => "Formalize audit quality policy in writing, appoint a designated Quality Partner, and document quarterly quality review minutes.",
            "AQMM-A6" => "Establish segregated practice verticals for Assurance vs Non-Assurance with dedicated partner leads to avoid conflict of interest.",
            "AQMM-B2" => "Implement mandatory ICAI credential verification and standard non-disclosure agreements (NDAs) for all joining audit staff.",
            "AQMM-B3" => "Ensure all partners complete mandatory 25 structured CPE hours and organize at least 4 internal technical workshops annually on Ind AS / SAs.",
            "AQMM-B4" => "Revise staff appraisal criteria to explicitly weigh technical workpaper quality and peer-review findings over billing volume.",
            "AQMM-B5" => "Conduct annual employee satisfaction reviews and establish transparent progression criteria from senior assistant to partner.",
            "AQMM-C7" => "Establish a formal technical consultation protocol with documented memos for complex Ind AS accounting or going-concern issues.",
            "AQMM-C8" => "Perform annual Root Cause Analysis (RCA) on peer review and internal quality review findings with documented corrective action plans.",
            _ => "Review ICAI AQMM v1.0 guidance notes and upgrade internal firm standard operating procedures."
        };
    }
}
