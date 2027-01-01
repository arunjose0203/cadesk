using System.Text;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Clients;
using CaDesk.Application.Configuration;
using CaDesk.Application.Documents;
using CaDesk.Domain.Common;
using CaDesk.Domain.SecurityCompliance;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.SecurityCompliance;

public sealed class SecurityComplianceService(
    IAppDbContext db,
    ITenantContext tenant,
    TimeProvider clock,
    IVirusScanner scanner,
    Microsoft.Extensions.Configuration.IConfiguration config
)
{
    private DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    /// <summary>The controls this server can check by itself; a partner records the rest.</summary>
    private static readonly string[] CheckedHere = ["AC-01", "AC-03", "OP-01"];

    // The first version marked every control as met without checking it, and left this note on each.
    private const string UncheckedNote = "Verified through automated CI/CD security controls and production container configuration.";

    /// <summary>The financial year asked for, such as 2026-27; the current one in India when none is given.</summary>
    private string PeriodOf(string? period)
    {
        if (string.IsNullOrWhiteSpace(period))
            return NumberFormat.FinancialYear(DateOnly.FromDateTime(NowUtc.AddHours(5.5)), 4);

        var p = period.Trim();
        if (p.Length == 7 && int.TryParse(p[..4], out var start) && start is >= 2000 and < 2100
            && p == NumberFormat.FinancialYear(new DateOnly(start, 4, 1), 4))
            return p;
        throw new RequestValidationException("period", "Give the financial year like 2026-27.");
    }

    public async Task<SecurityAssessment> GetOrCreateAssessmentAsync(string? period = null, CancellationToken ct = default)
    {
        var targetPeriod = PeriodOf(period);

        var assessment = await db.SecurityAssessments
            .FirstOrDefaultAsync(a => a.FirmId == tenant.FirmId && a.AssessmentPeriod == targetPeriod, ct);

        if (assessment is null)
        {
            assessment = new SecurityAssessment
            {
                FirmId = tenant.FirmId,
                AssessmentPeriod = targetPeriod,
                Status = "Active",
                TotalControlsCount = StandardSecurityControls.All.Count
            };

            db.SecurityAssessments.Add(assessment);
            await db.SaveChangesAsync(ct);

            foreach (var def in StandardSecurityControls.All)
            {
                db.SecurityControlEvidences.Add(new SecurityControlEvidence
                {
                    FirmId = tenant.FirmId,
                    AssessmentId = assessment.Id,
                    ControlCode = def.Code,
                    Title = def.Title,
                    Category = def.Category,
                    FrameworkMapping = def.FrameworkMapping,
                    Description = def.Description,
                    VerificationMethod = def.VerificationMethod,
                    Status = SecurityControlStatus.UnderReview,
                    IsAutomatedTelemetry = CheckedHere.Contains(def.Code)
                });
            }

            await db.SaveChangesAsync(ct);
        }
        else
        {
            await ClearUncheckedAsync(assessment, ct);
        }

        return assessment;
    }

    /// <summary>Puts controls that the first version marked as met without a check back to "under review".</summary>
    private async Task ClearUncheckedAsync(SecurityAssessment assessment, CancellationToken ct)
    {
        var controls = await ControlsOf(assessment).ToListAsync(ct);
        var unchecked_ = controls.Where(c => c.EvidenceNotes == UncheckedNote).ToList();
        if (unchecked_.Count == 0) return;

        foreach (var c in unchecked_)
        {
            c.Status = SecurityControlStatus.UnderReview;
            c.IsAutomatedTelemetry = CheckedHere.Contains(c.ControlCode);
            c.TelemetrySignal = null;
            c.EvidenceNotes = null;
            c.LastTestedAt = null;
        }

        assessment.Status = "Active"; // a sign-off given on those scores no longer stands
        Rescore(assessment, controls);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<SecurityControlEvidence> ControlsOf(SecurityAssessment a) =>
        db.SecurityControlEvidences.Where(e => e.AssessmentId == a.Id && e.FirmId == tenant.FirmId);

    private static void Rescore(SecurityAssessment a, List<SecurityControlEvidence> controls)
    {
        a.TotalControlsCount = controls.Count;
        a.CompliantControlsCount = controls.Count(c => c.Status == SecurityControlStatus.Compliant);
        a.PartiallyCompliantCount = controls.Count(c => c.Status == SecurityControlStatus.PartiallyCompliant);
        a.OverallScorePercentage = Score(controls);
        a.AccessControlScore = Score(controls, SecurityControlCategory.AccessControl);
        a.CryptographyScore = Score(controls, SecurityControlCategory.Cryptography);
        a.OperationsScore = Score(controls, SecurityControlCategory.OperationsSecurity);
        a.PhysicalScore = Score(controls, SecurityControlCategory.PhysicalAndCloud);
        a.PrivacyScore = Score(controls, SecurityControlCategory.DataPrivacyAndGovernance);
        a.LastEvaluatedAt = controls.Max(c => c.LastTestedAt);
    }

    public async Task<SecurityAssessmentSummaryDto> GetAssessmentSummaryAsync(string? period = null, CancellationToken ct = default)
    {
        var a = await GetOrCreateAssessmentAsync(period, ct);
        var underReview = await ControlsOf(a).CountAsync(c => c.Status == SecurityControlStatus.UnderReview, ct);
        return new SecurityAssessmentSummaryDto(
            a.Id, a.AssessmentPeriod, a.Status, a.OverallScorePercentage,
            a.TotalControlsCount, a.CompliantControlsCount, a.PartiallyCompliantCount, underReview,
            a.AccessControlScore, a.CryptographyScore, a.OperationsScore, a.PhysicalScore, a.PrivacyScore,
            a.CertifiedByPartner, a.PartnerMembershipNo, a.LastEvaluatedAt, a.CertifiedAt
        );
    }

    public async Task<IReadOnlyList<SecurityControlEvidenceDto>> GetControlEvidencesAsync(string? period = null, string? category = null, CancellationToken ct = default)
    {
        var assessment = await GetOrCreateAssessmentAsync(period, ct);

        var query = db.SecurityControlEvidences.AsNoTracking()
            .Where(e => e.AssessmentId == assessment.Id && e.FirmId == tenant.FirmId);

        if (!string.IsNullOrWhiteSpace(category) && category != "All")
        {
            query = query.Where(e => e.Category == category);
        }

        var list = await query.OrderBy(e => e.ControlCode).ToListAsync(ct);

        return list.Select(e => new SecurityControlEvidenceDto(
            e.Id, e.AssessmentId, e.ControlCode, e.Title, e.Category,
            e.FrameworkMapping, e.Description, e.VerificationMethod, e.Status,
            e.IsAutomatedTelemetry, e.TelemetrySignal, e.EvidenceNotes, e.LastTestedAt
        )).ToList();
    }

    public async Task<TelemetryScanResultDto> RunContinuousTelemetryAuditAsync(string? period = null, CancellationToken ct = default)
    {
        var assessment = await GetOrCreateAssessmentAsync(period, ct);
        var controls = await db.SecurityControlEvidences
            .Where(e => e.AssessmentId == assessment.Id && e.FirmId == tenant.FirmId)
            .ToListAsync(ct);

        var evaluatedSignals = new List<string>();

        void Record(string code, string status, string signal)
        {
            var control = controls.FirstOrDefault(c => c.ControlCode == code);
            if (control is null || control.Status == SecurityControlStatus.NotApplicable) return;
            control.Status = status;
            control.TelemetrySignal = signal;
            control.LastTestedAt = NowUtc;
            evaluatedSignals.Add(signal);
        }

        // AC-01: every table that holds firm data has row-level security switched on
        var tables = (await db.Database.SqlQuery<FirmTableCount>($"""
            select count(*)::int as "Total", (count(*) filter (where c.relrowsecurity))::int as "Protected"
              from pg_class c join pg_namespace n on n.oid = c.relnamespace
             where n.nspname = 'public' and c.relkind in ('r', 'p') and not c.relispartition
               and exists (select 1 from pg_attribute a where a.attrelid = c.oid and a.attname = 'firm_id' and not a.attisdropped)
            """).ToListAsync(ct)).Single();
        Record("AC-01",
            tables.Total > 0 && tables.Protected == tables.Total ? SecurityControlStatus.Compliant : SecurityControlStatus.UnderReview,
            $"Row-level security is on for {tables.Protected} of {tables.Total} tables that hold firm data.");

        // AC-03: how many active users have two-step sign-in
        var users = await db.Users.AsNoTracking().Where(u => u.FirmId == tenant.FirmId && u.IsActive).Select(u => u.Id).ToListAsync(ct);
        var withMfa = await db.UserMfa.AsNoTracking()
            .CountAsync(m => m.FirmId == tenant.FirmId && m.EnabledAt != null && users.Contains(m.UserId), ct);
        Record("AC-03",
            withMfa == 0 ? SecurityControlStatus.UnderReview
                : withMfa == users.Count ? SecurityControlStatus.Compliant : SecurityControlStatus.PartiallyCompliant,
            $"{withMfa} of {users.Count} active users have two-step sign-in on.");

        // OP-01: the virus scanner answers
        var scannerUp = scanner.Enabled && (await scanner.PingAsync(ct)).Outcome == ScanResult.Clean;
        Record("OP-01",
            scannerUp ? SecurityControlStatus.Compliant : SecurityControlStatus.UnderReview,
            scannerUp ? "The virus scanner is on and answered."
                : scanner.Enabled ? "The virus scanner is on but did not answer." : "The virus scanner is switched off.");

        Rescore(assessment, controls);
        await db.SaveChangesAsync(ct);

        return new TelemetryScanResultDto(
            OverallScore: assessment.OverallScorePercentage,
            CompliantCount: assessment.CompliantControlsCount,
            EvaluatedSignals: evaluatedSignals,
            ScanTimestamp: NowUtc
        );
    }

    public async Task<SecurityControlEvidenceDto> UpdateControlEvidenceAsync(string controlCode, UpdateControlEvidenceRequest req, CancellationToken ct = default)
    {
        var assessment = await GetOrCreateAssessmentAsync(req.AssessmentPeriod, ct);
        var evidence = await db.SecurityControlEvidences
            .FirstOrDefaultAsync(e => e.AssessmentId == assessment.Id && e.FirmId == tenant.FirmId && e.ControlCode == controlCode, ct);

        if (evidence is null)
            throw new BusinessRuleException($"Security control '{controlCode}' not found.", 404);

        if (!string.IsNullOrWhiteSpace(req.Status))
        {
            evidence.Status = req.Status.Trim();
        }

        if (req.EvidenceNotes != null)
        {
            evidence.EvidenceNotes = req.EvidenceNotes.Trim();
        }

        evidence.LastTestedAt = NowUtc;

        Rescore(assessment, await ControlsOf(assessment).ToListAsync(ct));

        await db.SaveChangesAsync(ct);

        return new SecurityControlEvidenceDto(
            evidence.Id, evidence.AssessmentId, evidence.ControlCode, evidence.Title,
            evidence.Category, evidence.FrameworkMapping, evidence.Description,
            evidence.VerificationMethod, evidence.Status, evidence.IsAutomatedTelemetry,
            evidence.TelemetrySignal, evidence.EvidenceNotes, evidence.LastTestedAt
        );
    }

    public async Task<SecurityAssessmentSummaryDto> CertifyAssessmentAsync(CertifySecurityAssessmentRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.PartnerName))
            throw new RequestValidationException(nameof(req.PartnerName), "Managing partner name is required.");

        if (string.IsNullOrWhiteSpace(req.MembershipNumber) || req.MembershipNumber.Trim().Length < 5)
            throw new RequestValidationException(nameof(req.MembershipNumber), "Valid 5-6 digit ICAI membership number is required.");

        var assessment = await GetOrCreateAssessmentAsync(req.AssessmentPeriod, ct);
        assessment.CertifiedByPartner = req.PartnerName.Trim();
        assessment.PartnerMembershipNo = req.MembershipNumber.Trim();
        assessment.Status = "Certified";
        assessment.CertifiedAt = NowUtc;

        await db.SaveChangesAsync(ct);
        return await GetAssessmentSummaryAsync(req.AssessmentPeriod, ct);
    }

    public async Task<TrustCenterOverviewDto> GetTrustCenterOverviewAsync(CancellationToken ct = default)
    {
        var firm = await db.Firms.AsNoTracking().FirstOrDefaultAsync(f => f.Id == tenant.FirmId, ct);
        var assessment = await GetOrCreateAssessmentAsync(null, ct);

        var met = await ControlsOf(assessment).Where(c => c.Status == SecurityControlStatus.Compliant)
            .OrderBy(c => c.ControlCode).Select(c => c.Title).ToListAsync(ct);

        return new TrustCenterOverviewDto(
            FirmName: firm?.Name ?? "CA Firm",
            CertificationStatus: assessment.Status,
            OverallCompliancePercentage: assessment.OverallScorePercentage,
            FrameworksSupported: new[] { SecurityFrameworks.Iso27001_2022, SecurityFrameworks.Soc2_TypeII, SecurityFrameworks.DpdpAct2023 },
            CoreHighlights: met,
            LastAuditedAt: assessment.LastEvaluatedAt
        );
    }

    public async Task<string> GenerateSecurityWhitepaperHtmlAsync(string? period = null, CancellationToken ct = default)
    {
        var firm = await db.Firms.AsNoTracking().FirstOrDefaultAsync(f => f.Id == tenant.FirmId, ct);
        var firmName = firm?.Name ?? "Chartered Accountants";
        var assessment = await GetOrCreateAssessmentAsync(period, ct);
        var controls = await db.SecurityControlEvidences.AsNoTracking()
            .Where(e => e.AssessmentId == assessment.Id && e.FirmId == tenant.FirmId)
            .OrderBy(e => e.ControlCode)
            .ToListAsync(ct);

        var region = config["DataResidency:DataCenterLocation"]
            ?? config["DataResidency:Region"];

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'/>");
        sb.AppendLine($"<title>Security &amp; Data Protection Controls Dossier - {Html.E(firmName)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("@page { size: A4; margin: 18mm; }");
        sb.AppendLine("body { font-family: 'Segoe UI', Arial, sans-serif; color: #0f172a; line-height: 1.5; margin: 0; padding: 24px; }");
        sb.AppendLine(".cover { border-bottom: 3px solid #0f172a; padding-bottom: 24px; margin-bottom: 30px; display: flex; justify-content: space-between; align-items: flex-end; }");
        sb.AppendLine(".firm-title { font-size: 26px; font-weight: 800; color: #0f172a; letter-spacing: -0.5px; }");
        sb.AppendLine(".doc-subtitle { font-size: 14px; font-weight: 600; color: #475569; margin-top: 4px; }");
        sb.AppendLine(".badge { display: inline-block; padding: 4px 10px; border-radius: 4px; font-size: 12px; font-weight: 700; text-transform: uppercase; }");
        sb.AppendLine(".badge-green { background: #dcfce7; color: #15803d; }");
        sb.AppendLine(".score-grid { display: grid; grid-template-columns: repeat(5, 1fr); gap: 12px; margin-bottom: 30px; }");
        sb.AppendLine(".score-card { background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 6px; padding: 14px; text-align: center; }");
        sb.AppendLine(".score-num { font-size: 22px; font-weight: 800; color: #0f172a; }");
        sb.AppendLine(".score-label { font-size: 11px; font-weight: 600; color: #64748b; margin-top: 4px; }");
        sb.AppendLine(".section-title { font-size: 16px; font-weight: 700; border-bottom: 1px solid #cbd5e1; padding-bottom: 6px; margin: 28px 0 14px 0; color: #0f172a; }");
        sb.AppendLine(".table { width: 100%; border-collapse: collapse; font-size: 11px; margin-bottom: 24px; }");
        sb.AppendLine(".table th, .table td { border: 1px solid #cbd5e1; padding: 8px 10px; text-align: left; }");
        sb.AppendLine(".table th { background: #f1f5f9; font-weight: 700; color: #334155; }");
        sb.AppendLine(".status-pill { padding: 2px 6px; border-radius: 3px; font-weight: 700; font-size: 10px; }");
        sb.AppendLine(".status-compliant { background: #dcfce7; color: #166534; }");
        sb.AppendLine(".status-partial { background: #fef9c3; color: #854d0e; }");
        sb.AppendLine(".status-open { background: #f1f5f9; color: #475569; }");
        sb.AppendLine(".cert-seal { background: #f8fafc; border: 2px dashed #94a3b8; border-radius: 8px; padding: 18px; margin-top: 30px; }");
        sb.AppendLine("</style></head><body>");

        // Header Cover
        sb.AppendLine("<div class='cover'>");
        sb.AppendLine("<div>");
        sb.AppendLine($"<div class='firm-title'>{Html.E(firmName)}</div>");
        sb.AppendLine("<div class='doc-subtitle'>Enterprise Security Controls &amp; Data Protection Dossier</div>");
        sb.AppendLine("<div style='font-size: 12px; color: #64748b; margin-top: 6px;'>Standards: Designed with controls aligned to ISO/IEC 27001:2022 · SOC 2 Criteria · DPDP Act 2023</div>");
        sb.AppendLine("</div>");
        sb.AppendLine("<div style='text-align: right;'>");
        sb.AppendLine("<span class='badge badge-green'>INTERNAL CONTROL REVIEW</span>");
        sb.AppendLine($"<div style='font-size: 12px; color: #64748b; margin-top: 6px;'>Last checked: {(assessment.LastEvaluatedAt is { } at ? at.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : "not yet")}</div>");
        sb.AppendLine($"<div style='font-size: 12px; color: #64748b;'>Period: {Html.E(assessment.AssessmentPeriod)}</div>");
        sb.AppendLine("</div>");
        sb.AppendLine("</div>");

        // Executive Overview
        sb.AppendLine("<div class='section-title'>1. Executive Compliance Scorecard</div>");
        sb.AppendLine("<div class='score-grid'>");
        sb.AppendLine($"<div class='score-card'><div class='score-num'>{assessment.OverallScorePercentage}%</div><div class='score-label'>Overall Security Score</div></div>");
        sb.AppendLine($"<div class='score-card'><div class='score-num'>{assessment.AccessControlScore}%</div><div class='score-label'>Access Control</div></div>");
        sb.AppendLine($"<div class='score-card'><div class='score-num'>{assessment.CryptographyScore}%</div><div class='score-label'>Cryptography</div></div>");
        sb.AppendLine($"<div class='score-card'><div class='score-num'>{assessment.OperationsScore}%</div><div class='score-label'>Operations</div></div>");
        sb.AppendLine($"<div class='score-card'><div class='score-num'>{assessment.PrivacyScore}%</div><div class='score-label'>Privacy &amp; Governance</div></div>");
        sb.AppendLine("</div>");

        var open = controls.Count(c => c.Status == SecurityControlStatus.UnderReview);
        sb.AppendLine($"<p style='font-size: 12px; color: #334155;'>{assessment.CompliantControlsCount} of {controls.Count} controls met, {assessment.PartiallyCompliantCount} partly met, {open} not reviewed. A control that has not been reviewed scores zero.</p>");

        // Architecture Section
        sb.AppendLine("<div class='section-title'>2. Two-Lock Multi-Tenant Architecture &amp; Data Isolation Model</div>");
        sb.AppendLine("<p style='font-size: 12px; color: #334155; line-height: 1.6;'>");
        sb.AppendLine("CA Desk enforces tenant isolation using a <b>Two-Lock Architecture</b>. Firms are kept apart by two independent layers:<br/>");
        sb.AppendLine("<b>Lock 1 (Application Middleware):</b> ASP.NET Core TenantMiddleware validates cryptographically signed JWT tokens, asserting the firm claim on every HTTP request and enforcing role-based separation of duties.<br/>");
        sb.AppendLine("<b>Lock 2 (Database Kernel RLS):</b> PostgreSQL Row-Level Security (RLS) dynamically filters all database queries via <code>current_setting('app.current_firm')</code>. Even in the event of an application query flaw, the database still applies the firm filter.");
        sb.AppendLine("</p>");

        // Statement of Applicability (SoA) Table
        sb.AppendLine("<div class='section-title'>3. Statement of Applicability (SoA) &amp; Evidence</div>");
        sb.AppendLine("<table class='table'>");
        sb.AppendLine("<thead><tr><th style='width:60px;'>Code</th><th style='width:180px;'>Security Control &amp; Title</th><th style='width:130px;'>Framework Mapping</th><th>Evidence</th><th style='width:80px;'>Status</th></tr></thead>");
        sb.AppendLine("<tbody>");

        foreach (var c in controls)
        {
            var (statusClass, statusText) = c.Status switch
            {
                SecurityControlStatus.Compliant => ("status-compliant", "MET"),
                SecurityControlStatus.PartiallyCompliant => ("status-partial", "PARTLY MET"),
                SecurityControlStatus.NotApplicable => ("status-open", "NOT APPLICABLE"),
                _ => ("status-open", "NOT REVIEWED")
            };
            var evidence = string.Join(" ", new[] { c.TelemetrySignal, c.EvidenceNotes }.Where(s => !string.IsNullOrWhiteSpace(s)));
            sb.AppendLine($"<tr>");
            sb.AppendLine($"<td><b>{Html.E(c.ControlCode)}</b></td>");
            sb.AppendLine($"<td><b>{Html.E(c.Title)}</b><div style='color:#64748b; font-size:10px;'>{Html.E(c.Category)}</div></td>");
            sb.AppendLine($"<td>{Html.E(c.FrameworkMapping)}</td>");
            sb.AppendLine($"<td>{Html.E(evidence.Length > 0 ? evidence : "None recorded")}</td>");
            sb.AppendLine($"<td><span class='status-pill {statusClass}'>{statusText}</span></td>");
            sb.AppendLine($"</tr>");
        }

        sb.AppendLine("</tbody></table>");

        // Hosting location, only when this installation states it
        sb.AppendLine("<div class='section-title'>4. Where Data Is Hosted</div>");
        sb.AppendLine($"<p style='font-size: 12px; color: #334155; line-height: 1.6;'>{(string.IsNullOrWhiteSpace(region) ? "The hosting location has not been recorded for this installation." : $"Hosting location set for this installation: {Html.E(region)}.")}</p>");

        // Partner sign-off
        var signedOff = assessment.Status == "Certified" && assessment.CertifiedByPartner is not null;
        sb.AppendLine("<div class='cert-seal'>");
        sb.AppendLine("<div style='font-weight: 800; font-size: 14px; margin-bottom: 6px; color: #0f172a;'>PARTNER SIGN-OFF</div>");
        sb.AppendLine(signedOff
            ? $"<div style='font-size: 12px; color: #334155;'>Signed off by <b>{Html.E(assessment.CertifiedByPartner!)}</b> (ICAI Membership No: <b>{Html.E(assessment.PartnerMembershipNo ?? "")}</b>) on {assessment.CertifiedAt:yyyy-MM-dd}</div>"
            : "<div style='font-size: 12px; color: #334155;'>Not signed off</div>");
        sb.AppendLine($"<div style='font-size: 11px; color: #64748b; margin-top: 4px;'>Prepared: {NowUtc:yyyy-MM-dd HH:mm} UTC</div>");
        sb.AppendLine("</div>");

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    /// <summary>Met counts 1, partly met a half, not reviewed nothing; controls that don't apply are left out.</summary>
    private static int Score(IEnumerable<SecurityControlEvidence> controls, string? category = null)
    {
        var counted = controls.Where(c => (category is null || c.Category == category) && c.Status != SecurityControlStatus.NotApplicable).ToList();
        if (counted.Count == 0) return 0;
        var points = counted.Sum(c => c.Status == SecurityControlStatus.Compliant ? 1.0 : c.Status == SecurityControlStatus.PartiallyCompliant ? 0.5 : 0);
        return (int)Math.Round(points / counted.Count * 100, MidpointRounding.AwayFromZero);
    }

    private sealed record FirmTableCount(int Total, int Protected);
}
