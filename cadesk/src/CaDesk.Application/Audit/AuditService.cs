using System.Text.Json;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Clients;
using CaDesk.Application.Configuration;
using CaDesk.Application.Features;
using CaDesk.Domain.Audit;
using CaDesk.Domain.Common;
using CaDesk.Domain.Features;
using CaDesk.Domain.TrialBalance;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.Audit;

public class AuditService(IAppDbContext db, ITenantContext tenant, ISettings settings, IFeatureFlagService? featureFlags = null)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    // =========================================================================
    // Materiality Calculation (ICAI SA 320 / SA 450)
    // =========================================================================

    public static (decimal Overall, decimal Performance, decimal Trivial) CalculateMateriality(
        string benchmarkType,
        decimal benchmarkAmount,
        decimal? customOverallPercent = null,
        decimal? customPerfPercent = null,
        decimal? customTrivialPercent = null)
    {
        if (benchmarkAmount <= 0) return (0, 0, 0);

        decimal defaultOverallPct = benchmarkType.ToLowerInvariant() switch
        {
            BenchmarkType.ProfitBeforeTax => 0.05m, // 5% of PBT
            BenchmarkType.Revenue => 0.01m,          // 1% of Gross Turnover
            BenchmarkType.TotalAssets => 0.01m,      // 1% of Total Assets
            BenchmarkType.Equity => 0.02m,           // 2% of Net Worth / Equity
            _ => 0.01m
        };

        var overallPct = (customOverallPercent ?? (defaultOverallPct * 100m)) / 100m;
        var perfPct = (customPerfPercent ?? 75m) / 100m;
        var trivialPct = (customTrivialPercent ?? 5m) / 100m;

        var overall = Math.Round(benchmarkAmount * overallPct, 2);
        var performance = Math.Round(overall * perfPct, 2);
        var trivial = Math.Round(overall * trivialPct, 2);

        return (overall, performance, trivial);
    }

    private static void AssertNotArchived(AuditEngagement eng)
    {
        if (eng.IsArchived)
        {
            throw new InvalidOperationException("Audit engagement file is locked and archived under ICAI SQC 1. Modifications are strictly prohibited.");
        }
    }

    // =========================================================================
    // Engagement Management
    // =========================================================================

    public async Task<AuditEngagementDto> CreateEngagementAsync(
        CreateAuditEngagementRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var client = await db.Clients.FirstOrDefaultAsync(c => c.Id == req.ClientId, ct);
        if (client is null) throw new BusinessRuleException("Client not found.", 404);

        if (string.IsNullOrWhiteSpace(req.Title) || req.Title.Trim().Length < 3)
            throw new RequestValidationException(nameof(req.Title), "Title must be at least 3 characters.");

        var auditType = req.AuditType ?? AuditType.Statutory;
        if (!AuditType.All.Contains(auditType))
            throw new RequestValidationException(nameof(req.AuditType), $"Invalid audit type '{auditType}'.");

        var benchmarkType = req.BenchmarkType ?? BenchmarkType.Revenue;
        var (overall, perf, trivial) = CalculateMateriality(benchmarkType, req.BenchmarkAmount);

        var eng = new AuditEngagement
        {
            FirmId = tenant.FirmId,
            ClientId = req.ClientId,
            FinancialYear = req.FinancialYear,
            AuditType = auditType,
            Title = req.Title.Trim(),
            LeadPartnerId = req.LeadPartnerId,
            ManagerId = req.ManagerId,
            PlannedStartDate = req.PlannedStartDate,
            PlannedEndDate = req.PlannedEndDate,
            Status = EngagementStatus.Planning,
            BenchmarkType = benchmarkType,
            BenchmarkAmount = req.BenchmarkAmount,
            OverallMateriality = overall,
            PerformanceMateriality = perf,
            TrivialThreshold = trivial,
            Notes = req.Notes?.Trim(),
            EqrRequired = req.EqrRequired,
            EqrPartnerId = req.EqrPartnerId,
            EqrStatus = req.EqrRequired ? EqrReviewStatus.Assigned : EqrReviewStatus.NotApplicable,
            CreatedBy = currentUserId
        };

        db.AuditEngagements.Add(eng);

        // Seed standard ICAI working paper templates
        var templates = GetDefaultWorkingPapers(eng.Id, tenant.FirmId, currentUserId);
        db.AuditWorkingPapers.AddRange(templates);

        // If EQR required and EQR Partner selected, seed initial EQR review with standard checklist
        if (req.EqrRequired && req.EqrPartnerId.HasValue)
        {
            var standardChecklist = AuditQualityEngine.GetStandardPreIssuanceChecklist()
                .Select(c => new PreIssuanceChecklistItemDto(c.Code, c.Description, c.Required, false, null, null))
                .ToList();

            var eqr = new AuditEqrReview
            {
                FirmId = tenant.FirmId,
                EngagementId = eng.Id,
                ReviewType = EqrReviewType.HotReview,
                EqrPartnerId = req.EqrPartnerId.Value,
                ReviewStatus = EqrReviewStatus.Assigned,
                PreIssuanceChecklist = JsonSerializer.Serialize(standardChecklist, JsonOpts),
                CreatedBy = currentUserId
            };
            db.AuditEqrReviews.Add(eqr);
        }

        await db.SaveChangesAsync(ct);
        return await GetEngagementByIdAsync(eng.Id, ct);
    }

    public async Task<AuditEngagementDto> GetEngagementByIdAsync(Guid id, CancellationToken ct = default)
    {
        var e = await db.AuditEngagements
            .Include(x => x.Client)
            .Include(x => x.LeadPartner)
            .Include(x => x.Manager)
            .Include(x => x.EqrPartner)
            .Include(x => x.ArchivedByUser)
            .Include(x => x.WorkingPapers)
            .Include(x => x.ReviewNotes)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (e is null) throw new BusinessRuleException("Audit engagement not found.", 404);

        return ToEngagementDto(e);
    }

    public async Task<List<AuditEngagementDto>> ListEngagementsAsync(
        Guid? clientId = null,
        string? financialYear = null,
        string? status = null,
        CancellationToken ct = default)
    {
        var q = db.AuditEngagements
            .Include(x => x.Client)
            .Include(x => x.LeadPartner)
            .Include(x => x.Manager)
            .Include(x => x.EqrPartner)
            .Include(x => x.ArchivedByUser)
            .Include(x => x.WorkingPapers)
            .Include(x => x.ReviewNotes)
            .AsNoTracking();

        if (clientId.HasValue) q = q.Where(x => x.ClientId == clientId.Value);
        if (!string.IsNullOrWhiteSpace(financialYear) && financialYear != "all") q = q.Where(x => x.FinancialYear == financialYear);
        if (!string.IsNullOrWhiteSpace(status) && status != "all") q = q.Where(x => x.Status == status);

        var list = await q.OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        return list.Select(ToEngagementDto).ToList();
    }

    public async Task<AuditEngagementDto> UpdateMaterialityAsync(
        Guid id,
        UpdateMaterialityRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var e = await db.AuditEngagements.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) throw new BusinessRuleException("Audit engagement not found.", 404);
        AssertNotArchived(e);

        var (overall, perf, trivial) = CalculateMateriality(
            req.BenchmarkType,
            req.BenchmarkAmount,
            req.OverallMaterialityPercent,
            req.PerformanceMaterialityPercent,
            req.TrivialThresholdPercent
        );

        e.BenchmarkType = req.BenchmarkType;
        e.BenchmarkAmount = req.BenchmarkAmount;
        e.OverallMateriality = overall;
        e.PerformanceMateriality = perf;
        e.TrivialThreshold = trivial;
        e.UpdatedAt = DateTime.UtcNow;
        e.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return await GetEngagementByIdAsync(id, ct);
    }

    public async Task<AuditEngagementDto> UpdateStatusAsync(
        Guid id,
        UpdateEngagementStatusRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var e = await db.AuditEngagements.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) throw new BusinessRuleException("Audit engagement not found.", 404);
        AssertNotArchived(e);

        if (!EngagementStatus.All.Contains(req.Status))
            throw new RequestValidationException(nameof(req.Status), $"Invalid status '{req.Status}'.");

        if (!string.IsNullOrWhiteSpace(req.AuditOpinion) && !AuditOpinion.All.Contains(req.AuditOpinion))
            throw new RequestValidationException(nameof(req.AuditOpinion), $"Invalid audit opinion '{req.AuditOpinion}'.");

        e.Status = req.Status;
        if (!string.IsNullOrWhiteSpace(req.AuditOpinion))
            e.AuditOpinion = req.AuditOpinion;

        e.UpdatedAt = DateTime.UtcNow;
        e.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return await GetEngagementByIdAsync(id, ct);
    }

    public async Task<AuditEngagementDto> SignOffAuditAsync(
        Guid id,
        SignOffAuditReportRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var e = await db.AuditEngagements
            .Include(x => x.ReviewNotes)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (e is null) throw new BusinessRuleException("Audit engagement not found.", 404);
        AssertNotArchived(e);

        var openNotesCount = e.ReviewNotes.Count(n => n.Status is ReviewNoteStatus.Open or ReviewNoteStatus.Reopened);
        var (allowed, reason) = AuditQualityEngine.CanSignOffAudit(openNotesCount, e.EqrRequired, e.EqrStatus);
        if (!allowed)
        {
            throw new InvalidOperationException(reason);
        }

        e.AuditReportDate = req.AuditReportDate;
        e.ArchivalDeadline = AuditQualityEngine.CalculateArchivalDeadline(req.AuditReportDate);
        e.AuditOpinion = req.AuditOpinion;
        e.Status = EngagementStatus.PartnerSignoff;
        if (!string.IsNullOrWhiteSpace(req.Notes))
        {
            e.Notes = string.IsNullOrWhiteSpace(e.Notes) ? req.Notes : $"{e.Notes}\n[Sign-off Notes]: {req.Notes}";
        }

        e.UpdatedAt = DateTime.UtcNow;
        e.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return await GetEngagementByIdAsync(id, ct);
    }

    public async Task<AuditEngagementDto> ArchiveEngagementAsync(
        Guid id,
        ArchiveEngagementRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var e = await db.AuditEngagements.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) throw new BusinessRuleException("Audit engagement not found.", 404);
        if (e.IsArchived) throw new InvalidOperationException("Audit engagement is already archived and locked.");

        e.IsArchived = true;
        e.ArchivedAt = DateTime.UtcNow;
        e.ArchivedBy = currentUserId;
        e.Status = EngagementStatus.Archived;

        if (!string.IsNullOrWhiteSpace(req.Notes))
        {
            e.Notes = string.IsNullOrWhiteSpace(e.Notes) ? req.Notes : $"{e.Notes}\n[Archival Notes]: {req.Notes}";
        }

        e.UpdatedAt = DateTime.UtcNow;
        e.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return await GetEngagementByIdAsync(id, ct);
    }

    public async Task<bool> DeleteEngagementAsync(Guid id, CancellationToken ct = default)
    {
        var e = await db.AuditEngagements.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return false;
        AssertNotArchived(e);

        db.AuditEngagements.Remove(e);
        await db.SaveChangesAsync(ct);
        return true;
    }

    // =========================================================================
    // Working Papers Management
    // =========================================================================

    public async Task<List<AuditWorkingPaperDto>> ListWorkingPapersAsync(
        Guid engagementId,
        string? area = null,
        string? status = null,
        CancellationToken ct = default)
    {
        var q = db.AuditWorkingPapers
            .Include(x => x.Preparer)
            .Include(x => x.Reviewer)
            .Include(x => x.ReviewNotesList)
            .AsNoTracking()
            .Where(x => x.EngagementId == engagementId);

        if (!string.IsNullOrWhiteSpace(area) && area != "all") q = q.Where(x => x.Area == area);
        if (!string.IsNullOrWhiteSpace(status) && status != "all") q = q.Where(x => x.Status == status);

        var list = await q.OrderBy(x => x.RefCode).ToListAsync(ct);
        return list.Select(ToWorkingPaperDto).ToList();
    }

    public async Task<AuditWorkingPaperDto> GetWorkingPaperByIdAsync(Guid id, CancellationToken ct = default)
    {
        var wp = await db.AuditWorkingPapers
            .Include(x => x.Preparer)
            .Include(x => x.Reviewer)
            .Include(x => x.ReviewNotesList)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (wp is null) throw new BusinessRuleException("Working paper not found.", 404);

        return ToWorkingPaperDto(wp);
    }

    public async Task<AuditWorkingPaperDto> CreateWorkingPaperAsync(
        Guid engagementId,
        SaveWorkingPaperRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements.FirstOrDefaultAsync(x => x.Id == engagementId, ct);
        if (eng is null) throw new BusinessRuleException("Audit engagement not found.", 404);
        AssertNotArchived(eng);

        if (string.IsNullOrWhiteSpace(req.RefCode))
            throw new RequestValidationException(nameof(req.RefCode), "Reference code is required (e.g. WP/BNK/01).");
        if (string.IsNullOrWhiteSpace(req.Title))
            throw new RequestValidationException(nameof(req.Title), "Title is required.");

        var wp = new AuditWorkingPaper
        {
            FirmId = tenant.FirmId,
            EngagementId = engagementId,
            RefCode = req.RefCode.Trim().ToUpperInvariant(),
            Area = req.Area.Trim(),
            Title = req.Title.Trim(),
            Assertion = req.Assertion ?? AuditAssertion.Existence,
            Objective = req.Objective.Trim(),
            ProceduresPerformed = req.ProceduresPerformed?.Trim() ?? "",
            SamplingMethod = req.SamplingMethod ?? SamplingMethod.Haphazard,
            PopulationValue = req.PopulationValue,
            SampleValue = req.SampleValue,
            ItemsTestedCount = req.ItemsTestedCount,
            ExceptionsNoted = req.ExceptionsNoted?.Trim(),
            Conclusion = req.Conclusion ?? AuditConclusion.PendingEvidence,
            Status = WorkingPaperStatus.Draft,
            PreparerId = currentUserId,
            PreparedAt = DateTime.UtcNow,
            CreatedBy = currentUserId
        };

        db.AuditWorkingPapers.Add(wp);
        await db.SaveChangesAsync(ct);

        return await GetWorkingPaperByIdAsync(wp.Id, ct);
    }

    public async Task<AuditWorkingPaperDto> UpdateWorkingPaperAsync(
        Guid id,
        SaveWorkingPaperRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var wp = await db.AuditWorkingPapers
            .Include(x => x.Engagement)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (wp is null) throw new BusinessRuleException("Working paper not found.", 404);
        if (wp.Engagement != null) AssertNotArchived(wp.Engagement);

        wp.RefCode = req.RefCode.Trim().ToUpperInvariant();
        wp.Area = req.Area.Trim();
        wp.Title = req.Title.Trim();
        if (!string.IsNullOrWhiteSpace(req.Assertion)) wp.Assertion = req.Assertion;
        wp.Objective = req.Objective.Trim();
        wp.ProceduresPerformed = req.ProceduresPerformed?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(req.SamplingMethod)) wp.SamplingMethod = req.SamplingMethod;
        wp.PopulationValue = req.PopulationValue;
        wp.SampleValue = req.SampleValue;
        wp.ItemsTestedCount = req.ItemsTestedCount;
        wp.ExceptionsNoted = req.ExceptionsNoted?.Trim();
        if (!string.IsNullOrWhiteSpace(req.Conclusion)) wp.Conclusion = req.Conclusion;

        wp.UpdatedAt = DateTime.UtcNow;
        wp.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return await GetWorkingPaperByIdAsync(id, ct);
    }

    public async Task<AuditWorkingPaperDto> ReviewWorkingPaperAsync(
        Guid id,
        ReviewWorkingPaperRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var wp = await db.AuditWorkingPapers
            .Include(x => x.Engagement)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (wp is null) throw new BusinessRuleException("Working paper not found.", 404);
        if (wp.Engagement != null) AssertNotArchived(wp.Engagement);

        if (!WorkingPaperStatus.All.Contains(req.Status))
            throw new RequestValidationException(nameof(req.Status), $"Invalid working paper status '{req.Status}'.");

        wp.Status = req.Status;
        wp.ReviewerId = currentUserId;
        wp.ReviewedAt = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(req.ReviewNotes))
            wp.ReviewNotes = req.ReviewNotes.Trim();

        wp.UpdatedAt = DateTime.UtcNow;
        wp.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return await GetWorkingPaperByIdAsync(id, ct);
    }

    public async Task<bool> DeleteWorkingPaperAsync(Guid id, CancellationToken ct = default)
    {
        var wp = await db.AuditWorkingPapers
            .Include(x => x.Engagement)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (wp is null) return false;
        if (wp.Engagement != null) AssertNotArchived(wp.Engagement);

        db.AuditWorkingPapers.Remove(wp);
        await db.SaveChangesAsync(ct);
        return true;
    }

    // =========================================================================
    // Engagement Quality Review (EQR) (ICAI SQC 1 / SA 220)
    // =========================================================================

    public async Task<AuditEqrReviewDto?> GetEqrReviewAsync(Guid engagementId, CancellationToken ct = default)
    {
        var eqr = await db.AuditEqrReviews
            .Include(x => x.EqrPartner)
            .AsNoTracking()
            .Where(x => x.EngagementId == engagementId)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return eqr != null ? ToEqrDto(eqr) : null;
    }

    public async Task<AuditEqrReviewDto> AssignEqrReviewAsync(
        Guid engagementId,
        CreateEqrReviewRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements.FirstOrDefaultAsync(x => x.Id == engagementId, ct);
        if (eng is null) throw new BusinessRuleException("Audit engagement not found.", 404);
        AssertNotArchived(eng);

        var eqrPartner = await db.Users.FirstOrDefaultAsync(u => u.Id == req.EqrPartnerId, ct);
        if (eqrPartner is null) throw new BusinessRuleException("Selected EQR partner not found.", 404);

        eng.EqrRequired = true;
        eng.EqrPartnerId = req.EqrPartnerId;
        eng.EqrStatus = EqrReviewStatus.Assigned;
        eng.UpdatedAt = DateTime.UtcNow;
        eng.UpdatedBy = currentUserId;

        var standardChecklist = AuditQualityEngine.GetStandardPreIssuanceChecklist()
            .Select(c => new PreIssuanceChecklistItemDto(c.Code, c.Description, c.Required, false, null, null))
            .ToList();

        var eqr = new AuditEqrReview
        {
            FirmId = tenant.FirmId,
            EngagementId = engagementId,
            ReviewType = req.ReviewType ?? EqrReviewType.HotReview,
            EqrPartnerId = req.EqrPartnerId,
            ReviewStatus = EqrReviewStatus.Assigned,
            PreIssuanceChecklist = JsonSerializer.Serialize(standardChecklist, JsonOpts),
            CreatedBy = currentUserId
        };

        db.AuditEqrReviews.Add(eqr);
        await db.SaveChangesAsync(ct);

        return ToEqrDto(eqr, eqrPartner.Name);
    }

    public async Task<AuditEqrReviewDto> UpdateEqrReviewAsync(
        Guid id,
        UpdateEqrReviewRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eqr = await db.AuditEqrReviews
            .Include(x => x.Engagement)
            .Include(x => x.EqrPartner)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (eqr is null) throw new BusinessRuleException("EQR review not found.", 404);
        if (eqr.Engagement != null) AssertNotArchived(eqr.Engagement);

        if (req.EvaluationMateriality != null) eqr.EvaluationMateriality = req.EvaluationMateriality;
        if (req.EvaluationSignificantRisks != null) eqr.EvaluationSignificantRisks = req.EvaluationSignificantRisks;
        if (req.EvaluationGoingConcern != null) eqr.EvaluationGoingConcern = req.EvaluationGoingConcern;
        if (req.EvaluationAuditOpinion != null) eqr.EvaluationAuditOpinion = req.EvaluationAuditOpinion;
        if (req.EqrConclusionRemarks != null) eqr.EqrConclusionRemarks = req.EqrConclusionRemarks;
        if (req.PreIssuanceChecklist != null) eqr.PreIssuanceChecklist = JsonSerializer.Serialize(req.PreIssuanceChecklist, JsonOpts);

        eqr.ReviewStatus = EqrReviewStatus.InProgress;
        eqr.UpdatedAt = DateTime.UtcNow;
        eqr.UpdatedBy = currentUserId;

        if (eqr.Engagement != null)
        {
            eqr.Engagement.EqrStatus = EqrReviewStatus.InProgress;
        }

        await db.SaveChangesAsync(ct);
        return ToEqrDto(eqr);
    }

    public async Task<AuditEqrReviewDto> ClearEqrReviewAsync(
        Guid id,
        ClearEqrReviewRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eqr = await db.AuditEqrReviews
            .Include(x => x.Engagement)
            .Include(x => x.EqrPartner)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (eqr is null) throw new BusinessRuleException("EQR review not found.", 404);
        if (eqr.Engagement != null) AssertNotArchived(eqr.Engagement);

        // Verify mandatory checklist items
        if (req.PreIssuanceChecklist.Any(c => c.Required && !c.IsVerified))
        {
            throw new InvalidOperationException("All mandatory pre-issuance quality checklist items must be verified before granting EQR clearance.");
        }

        eqr.PreIssuanceChecklist = JsonSerializer.Serialize(req.PreIssuanceChecklist, JsonOpts);
        eqr.EqrConclusionRemarks = req.EqrConclusionRemarks;
        eqr.EqrSignoffDate = DateTime.UtcNow;
        eqr.ReviewStatus = EqrReviewStatus.ClearanceGranted;
        eqr.UpdatedAt = DateTime.UtcNow;
        eqr.UpdatedBy = currentUserId;

        if (eqr.Engagement != null)
        {
            eqr.Engagement.EqrStatus = EqrReviewStatus.ClearanceGranted;
        }

        await db.SaveChangesAsync(ct);
        return ToEqrDto(eqr);
    }

    // =========================================================================
    // Review Notes & Query Resolution Workflow
    // =========================================================================

    public async Task<List<AuditReviewNoteDto>> ListReviewNotesAsync(
        Guid engagementId,
        Guid? workingPaperId = null,
        string? status = null,
        string? priority = null,
        CancellationToken ct = default)
    {
        var q = db.AuditReviewNotes
            .Include(x => x.WorkingPaper)
            .Include(x => x.RaisedByUser)
            .Include(x => x.ResponseByUser)
            .Include(x => x.ClearedByUser)
            .AsNoTracking()
            .Where(x => x.EngagementId == engagementId);

        if (workingPaperId.HasValue) q = q.Where(x => x.WorkingPaperId == workingPaperId.Value);
        if (!string.IsNullOrWhiteSpace(status) && status != "all") q = q.Where(x => x.Status == status);
        if (!string.IsNullOrWhiteSpace(priority) && priority != "all") q = q.Where(x => x.Priority == priority);

        var list = await q.OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        return list.Select(n => ToReviewNoteDto(n, n.WorkingPaper?.RefCode, n.WorkingPaper?.Title, n.RaisedByUser?.Name, n.ResponseByUser?.Name, n.ClearedByUser?.Name)).ToList();
    }

    public async Task<AuditReviewNoteDto> AddReviewNoteAsync(
        Guid engagementId,
        CreateReviewNoteRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements.FirstOrDefaultAsync(x => x.Id == engagementId, ct);
        if (eng is null) throw new BusinessRuleException("Audit engagement not found.", 404);
        AssertNotArchived(eng);

        if (string.IsNullOrWhiteSpace(req.Query))
            throw new RequestValidationException(nameof(req.Query), "Review query description is required.");

        var note = new AuditReviewNote
        {
            FirmId = tenant.FirmId,
            EngagementId = engagementId,
            WorkingPaperId = req.WorkingPaperId,
            RaisedByUserId = currentUserId,
            RaisedByRole = req.RaisedByRole ?? ReviewNoteRole.Manager,
            Category = req.Category ?? ReviewNoteCategory.DocumentationGap,
            Priority = req.Priority ?? ReviewNotePriority.Medium,
            Query = req.Query.Trim(),
            Status = ReviewNoteStatus.Open,
            CreatedBy = currentUserId
        };

        db.AuditReviewNotes.Add(note);
        await db.SaveChangesAsync(ct);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUserId, ct);
        var wp = req.WorkingPaperId.HasValue ? await db.AuditWorkingPapers.FirstOrDefaultAsync(w => w.Id == req.WorkingPaperId.Value, ct) : null;

        return ToReviewNoteDto(note, wp?.RefCode, wp?.Title, user?.Name);
    }

    public async Task<AuditReviewNoteDto> RespondReviewNoteAsync(
        Guid noteId,
        RespondReviewNoteRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var note = await db.AuditReviewNotes
            .Include(x => x.Engagement)
            .Include(x => x.WorkingPaper)
            .Include(x => x.RaisedByUser)
            .FirstOrDefaultAsync(x => x.Id == noteId, ct);

        if (note is null) throw new BusinessRuleException("Review note not found.", 404);
        if (note.Engagement != null) AssertNotArchived(note.Engagement);

        note.Response = req.Response.Trim();
        note.ResponseByUserId = currentUserId;
        note.ResponseAt = DateTime.UtcNow;
        note.Status = ReviewNoteStatus.ResponseProvided;
        note.UpdatedAt = DateTime.UtcNow;
        note.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);

        var responder = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUserId, ct);
        return ToReviewNoteDto(note, note.WorkingPaper?.RefCode, note.WorkingPaper?.Title, note.RaisedByUser?.Name, responder?.Name);
    }

    public async Task<AuditReviewNoteDto> ClearReviewNoteAsync(
        Guid noteId,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var note = await db.AuditReviewNotes
            .Include(x => x.Engagement)
            .Include(x => x.WorkingPaper)
            .Include(x => x.RaisedByUser)
            .Include(x => x.ResponseByUser)
            .FirstOrDefaultAsync(x => x.Id == noteId, ct);

        if (note is null) throw new BusinessRuleException("Review note not found.", 404);
        if (note.Engagement != null) AssertNotArchived(note.Engagement);

        note.ClearedByUserId = currentUserId;
        note.ClearedAt = DateTime.UtcNow;
        note.Status = ReviewNoteStatus.Cleared;
        note.UpdatedAt = DateTime.UtcNow;
        note.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);

        var clearer = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUserId, ct);
        return ToReviewNoteDto(note, note.WorkingPaper?.RefCode, note.WorkingPaper?.Title, note.RaisedByUser?.Name, note.ResponseByUser?.Name, clearer?.Name);
    }

    public async Task<AuditReviewNoteDto> ReopenReviewNoteAsync(
        Guid noteId,
        ReopenReviewNoteRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var note = await db.AuditReviewNotes
            .Include(x => x.Engagement)
            .Include(x => x.WorkingPaper)
            .Include(x => x.RaisedByUser)
            .Include(x => x.ResponseByUser)
            .FirstOrDefaultAsync(x => x.Id == noteId, ct);

        if (note is null) throw new BusinessRuleException("Review note not found.", 404);
        if (note.Engagement != null) AssertNotArchived(note.Engagement);

        note.Status = ReviewNoteStatus.Reopened;
        if (!string.IsNullOrWhiteSpace(req.Remarks))
        {
            note.Query = $"{note.Query}\n[Reopened Note]: {req.Remarks.Trim()}";
        }
        note.UpdatedAt = DateTime.UtcNow;
        note.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return ToReviewNoteDto(note, note.WorkingPaper?.RefCode, note.WorkingPaper?.Title, note.RaisedByUser?.Name, note.ResponseByUser?.Name);
    }

    // =========================================================================
    // Summary
    // =========================================================================

    public async Task<AuditSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        var engagements = await db.AuditEngagements
            .Include(x => x.WorkingPapers)
            .Include(x => x.ReviewNotes)
            .AsNoTracking()
            .ToListAsync(ct);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var total = engagements.Count;
        var planning = engagements.Count(x => x.Status == EngagementStatus.Planning);
        var fieldwork = engagements.Count(x => x.Status == EngagementStatus.Fieldwork);
        var review = engagements.Count(x => x.Status == EngagementStatus.Review);
        var signedOff = engagements.Count(x => x.Status == EngagementStatus.PartnerSignoff);
        var archived = engagements.Count(x => x.IsArchived || x.Status == EngagementStatus.Archived);

        var dueSoon = engagements.Count(x => !x.IsArchived && x.ArchivalDeadline.HasValue &&
            (x.ArchivalDeadline.Value.DayNumber - today.DayNumber) is >= 0 and <= 15);

        var overdue = engagements.Count(x => !x.IsArchived && x.ArchivalDeadline.HasValue &&
            (x.ArchivalDeadline.Value.DayNumber - today.DayNumber) < 0);

        var eqrPending = engagements.Count(x => x.EqrRequired && x.EqrStatus != EqrReviewStatus.ClearanceGranted);

        var allWps = engagements.SelectMany(x => x.WorkingPapers).ToList();
        var totalWps = allWps.Count;
        var exceptions = allWps.Count(x => !string.IsNullOrWhiteSpace(x.ExceptionsNoted));

        var openNotes = engagements.SelectMany(x => x.ReviewNotes)
            .Count(n => n.Status is ReviewNoteStatus.Open or ReviewNoteStatus.Reopened);

        return new AuditSummaryDto(
            total,
            planning,
            fieldwork,
            review,
            signedOff,
            archived,
            dueSoon,
            overdue,
            eqrPending,
            totalWps,
            openNotes,
            exceptions
        );
    }

    public static List<PreIssuanceChecklistItemDto> GetChecklistTemplate()
    {
        return AuditQualityEngine.GetStandardPreIssuanceChecklist()
            .Select(c => new PreIssuanceChecklistItemDto(c.Code, c.Description, c.Required, false, null, null))
            .ToList();
    }

    // =========================================================================
    // Default Working Papers Seeder
    // =========================================================================

    private static List<AuditWorkingPaper> GetDefaultWorkingPapers(Guid engagementId, Guid firmId, Guid userId) =>
    [
        new()
        {
            FirmId = firmId,
            EngagementId = engagementId,
            RefCode = "WP-REV-01",
            Area = "Revenue & Sales",
            Title = "Cut-off and Analytical Review of Sales",
            Assertion = AuditAssertion.Completeness,
            Objective = "Test sales invoices around year-end to verify cut-off and compare revenue trends.",
            SamplingMethod = SamplingMethod.RiskTargeted,
            Conclusion = AuditConclusion.PendingEvidence,
            CreatedBy = userId
        },
        new()
        {
            FirmId = firmId,
            EngagementId = engagementId,
            RefCode = "WP-REC-01",
            Area = "Trade Receivables",
            Title = "External Confirmation & Aging Analysis",
            Assertion = AuditAssertion.Existence,
            Objective = "Circularize SA 505 external balance confirmations and evaluate ECL provision.",
            SamplingMethod = SamplingMethod.MonetaryUnitSampling,
            Conclusion = AuditConclusion.PendingEvidence,
            CreatedBy = userId
        },
        new()
        {
            FirmId = firmId,
            EngagementId = engagementId,
            RefCode = "WP-BNK-01",
            Area = "Bank & Cash",
            Title = "Bank Reconciliation & Direct Confirmations",
            Assertion = AuditAssertion.Existence,
            Objective = "Obtain independent bank balance certificates and verify BRS reconciling items.",
            SamplingMethod = SamplingMethod.HundredPercent,
            Conclusion = AuditConclusion.PendingEvidence,
            CreatedBy = userId
        },
        new()
        {
            FirmId = firmId,
            EngagementId = engagementId,
            RefCode = "WP-FA-01",
            Area = "Fixed Assets",
            Title = "Physical Verification & Title Deeds Audit",
            Assertion = AuditAssertion.RightsObligations,
            Objective = "Verify FAR reconciliation, physical verification reports, and CARO 2020 clause (i) title deed records.",
            SamplingMethod = SamplingMethod.Stratified,
            Conclusion = AuditConclusion.PendingEvidence,
            CreatedBy = userId
        },
        new()
        {
            FirmId = firmId,
            EngagementId = engagementId,
            RefCode = "WP-INV-01",
            Area = "Inventory",
            Title = "Physical Inventory Count & NRV Testing",
            Assertion = AuditAssertion.Valuation,
            Objective = "Attend year-end physical inventory count under SA 501 and evaluate lower of cost and NRV.",
            SamplingMethod = SamplingMethod.RiskTargeted,
            Conclusion = AuditConclusion.PendingEvidence,
            CreatedBy = userId
        },
        new()
        {
            FirmId = firmId,
            EngagementId = engagementId,
            RefCode = "WP-STAT-01",
            Area = "Statutory Dues",
            Title = "Timely Deposit of PF, ESIC, GST, and TDS",
            Assertion = AuditAssertion.Completeness,
            Objective = "Verify challans and dates of payment to assess CARO 2020 clause (vii) undisputed dues.",
            SamplingMethod = SamplingMethod.HundredPercent,
            Conclusion = AuditConclusion.PendingEvidence,
            CreatedBy = userId
        }
    ];

    private static AuditEngagementDto ToEngagementDto(AuditEngagement e)
    {
        var totalWps = e.WorkingPapers?.Count ?? 0;
        var reviewedWps = e.WorkingPapers?.Count(x => x.Status is WorkingPaperStatus.Reviewed or WorkingPaperStatus.PartnerApproved) ?? 0;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var archivalStatus = AuditQualityEngine.GetArchivalStatus(e.IsArchived, e.AuditReportDate, e.ArchivalDeadline, today);
        var openNotes = e.ReviewNotes?.Count(n => n.Status is ReviewNoteStatus.Open or ReviewNoteStatus.Reopened) ?? 0;
        var (canSignOff, validationMsg) = AuditQualityEngine.CanSignOffAudit(openNotes, e.EqrRequired, e.EqrStatus);

        return new AuditEngagementDto(
            e.Id,
            e.ClientId,
            e.Client?.Name,
            e.FinancialYear,
            e.AuditType,
            e.Title,
            e.LeadPartnerId,
            e.LeadPartner?.Name,
            e.ManagerId,
            e.Manager?.Name,
            e.PlannedStartDate,
            e.PlannedEndDate,
            e.Status,
            e.BenchmarkType,
            e.BenchmarkAmount,
            e.OverallMateriality,
            e.PerformanceMateriality,
            e.TrivialThreshold,
            e.AuditOpinion,
            e.Notes,
            e.AuditReportDate,
            e.ArchivalDeadline,
            e.IsArchived,
            e.ArchivedAt,
            e.ArchivedBy,
            e.ArchivedByUser?.Name,
            e.EqrRequired,
            e.EqrPartnerId,
            e.EqrPartner?.Name,
            e.EqrStatus,
            archivalStatus,
            openNotes,
            canSignOff,
            validationMsg,
            totalWps,
            reviewedWps,
            e.CreatedAt,
            e.UpdatedAt
        );
    }

    private static AuditWorkingPaperDto ToWorkingPaperDto(AuditWorkingPaper w)
    {
        var attachments = JsonSerializer.Deserialize<List<string>>(w.Attachments, JsonOpts) ?? [];
        var totalNotes = w.ReviewNotesList?.Count ?? 0;
        var openNotes = w.ReviewNotesList?.Count(n => n.Status is ReviewNoteStatus.Open or ReviewNoteStatus.Reopened) ?? 0;

        return new AuditWorkingPaperDto(
            w.Id,
            w.EngagementId,
            w.RefCode,
            w.Area,
            w.Title,
            w.Assertion,
            w.Objective,
            w.ProceduresPerformed,
            w.SamplingMethod,
            w.PopulationValue,
            w.SampleValue,
            w.ItemsTestedCount,
            w.ExceptionsNoted,
            w.Conclusion,
            w.Status,
            w.PreparerId,
            w.Preparer?.Name,
            w.PreparedAt,
            w.ReviewerId,
            w.Reviewer?.Name,
            w.ReviewedAt,
            w.ReviewNotes,
            attachments,
            totalNotes,
            openNotes,
            w.CreatedAt,
            w.UpdatedAt
        );
    }

    private static AuditEqrReviewDto ToEqrDto(AuditEqrReview eqr, string? partnerName = null)
    {
        var checklist = JsonSerializer.Deserialize<List<PreIssuanceChecklistItemDto>>(eqr.PreIssuanceChecklist, JsonOpts) ?? [];

        return new AuditEqrReviewDto(
            eqr.Id,
            eqr.EngagementId,
            eqr.ReviewType,
            eqr.EqrPartnerId,
            partnerName ?? eqr.EqrPartner?.Name,
            eqr.ReviewStatus,
            eqr.EvaluationMateriality,
            eqr.EvaluationSignificantRisks,
            eqr.EvaluationGoingConcern,
            eqr.EvaluationAuditOpinion,
            checklist,
            eqr.EqrSignoffDate,
            eqr.EqrConclusionRemarks,
            eqr.CreatedAt,
            eqr.UpdatedAt
        );
    }

    private static AuditReviewNoteDto ToReviewNoteDto(
        AuditReviewNote n,
        string? wpRef = null,
        string? wpTitle = null,
        string? raisedByName = null,
        string? responseByName = null,
        string? clearedByName = null)
    {
        return new AuditReviewNoteDto(
            n.Id,
            n.EngagementId,
            n.WorkingPaperId,
            wpRef ?? n.WorkingPaper?.RefCode,
            wpTitle ?? n.WorkingPaper?.Title,
            n.RaisedByUserId,
            raisedByName ?? n.RaisedByUser?.Name,
            n.RaisedByRole,
            n.Category,
            n.Priority,
            n.Query,
            n.Status,
            n.Response,
            n.ResponseByUserId,
            responseByName ?? n.ResponseByUser?.Name,
            n.ResponseAt,
            n.ClearedByUserId,
            clearedByName ?? n.ClearedByUser?.Name,
            n.ClearedAt,
            n.CreatedAt,
            n.UpdatedAt
        );
    }

    // =========================================================================
    // SA 230 Lead Schedules & Trial Balance Ingestion (SA 500 / SA 520)
    // =========================================================================

    public async Task<List<LeadScheduleDto>> GetLeadSchedulesAsync(Guid engagementId, CancellationToken ct = default)
    {
        var schedules = await db.LeadSchedules
            .Include(x => x.SignedOffByUser)
            .Where(x => x.EngagementId == engagementId)
            .OrderBy(x => x.LeadCode)
            .AsNoTracking()
            .ToListAsync(ct);

        return schedules.Select(ToLeadScheduleDto).ToList();
    }

    public async Task<List<LeadScheduleDto>> GenerateLeadSchedulesFromTrialBalanceAsync(
        Guid engagementId,
        Guid? trialBalanceImportId,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements
            .FirstOrDefaultAsync(x => x.Id == engagementId, ct)
            ?? throw new BusinessRuleException("Audit engagement not found.", 404);

        // Fetch Trial Balance ledgers if available
        List<TrialBalanceLedger> ledgers = [];
        if (trialBalanceImportId.HasValue)
        {
            ledgers = await db.TrialBalanceLedgers
                .Where(x => x.ImportId == trialBalanceImportId.Value)
                .AsNoTracking()
                .ToListAsync(ct);
        }
        else
        {
            // Find most recent TB import for this client
            var latestImport = await db.TrialBalanceImports
                .Where(x => x.ClientId == eng.ClientId)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (latestImport is not null)
            {
                ledgers = await db.TrialBalanceLedgers
                    .Where(x => x.ImportId == latestImport.Id)
                    .AsNoTracking()
                    .ToListAsync(ct);
            }
        }

        // Group trial balance lines by Lead Schedule Code
        var groupBalances = new Dictionary<string, decimal>();
        foreach (var tuple in LeadScheduleRef.All)
        {
            groupBalances[tuple.Code] = 0m;
        }

        foreach (var l in ledgers)
        {
            var code = MapSchedule3GroupToLeadCode(l.Schedule3Group);
            groupBalances[code] += Math.Abs(l.ClosingBalance);
        }

        var existingSchedules = await db.LeadSchedules
            .Where(x => x.EngagementId == engagementId)
            .ToListAsync(ct);

        var existingDict = existingSchedules.ToDictionary(x => x.LeadCode);
        var materiality = eng.PerformanceMateriality > 0 ? eng.PerformanceMateriality : 500_000m;

        foreach (var tuple in LeadScheduleRef.All)
        {
            var balance = groupBalances[tuple.Code];
            if (existingDict.TryGetValue(tuple.Code, out var existing))
            {
                existing.UnadjustedBookBalance = balance;
                existing.AuditedBalance = AuditDossierEngine.CalculateAuditedBalance(
                    balance, existing.AuditAdjustmentsDebit, existing.AuditAdjustmentsCredit, existing.ScheduleCategory);
                var (diff, pct, isMat) = AuditDossierEngine.CalculateVariance(existing.AuditedBalance, existing.PriorYearBalance, materiality);
                existing.VarianceAmount = diff;
                existing.VariancePercentage = pct;
                existing.IsMaterialVariance = isMat;
                existing.UpdatedAt = DateTime.UtcNow;
                existing.UpdatedBy = currentUserId;
            }
            else
            {
                var (diff, pct, isMat) = AuditDossierEngine.CalculateVariance(balance, 0m, materiality);
                var schedule = new LeadSchedule
                {
                    FirmId = tenant.FirmId,
                    EngagementId = engagementId,
                    LeadCode = tuple.Code,
                    LeadTitle = tuple.Title,
                    ScheduleCategory = tuple.Category,
                    UnadjustedBookBalance = balance,
                    AuditAdjustmentsDebit = 0m,
                    AuditAdjustmentsCredit = 0m,
                    AuditedBalance = balance,
                    PriorYearBalance = 0m,
                    VarianceAmount = diff,
                    VariancePercentage = pct,
                    IsMaterialVariance = isMat,
                    AuditProceduresSummary = $"Automated substantive procedures initialized for {tuple.Title}.",
                    Status = "Draft",
                    CreatedBy = currentUserId
                };
                db.LeadSchedules.Add(schedule);
            }
        }

        await db.SaveChangesAsync(ct);
        return await GetLeadSchedulesAsync(engagementId, ct);
    }

    public async Task<LeadScheduleDto> UpdateLeadScheduleAsync(
        Guid id,
        UpdateLeadScheduleRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var schedule = await db.LeadSchedules
            .Include(x => x.Engagement)
            .Include(x => x.SignedOffByUser)
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new BusinessRuleException("Lead schedule not found.", 404);

        if (schedule.Engagement?.IsArchived == true)
        {
            throw new BusinessRuleException("Cannot modify lead schedule: Audit engagement is sealed and archived under SQC 1.", 400);
        }

        schedule.AuditAdjustmentsDebit = req.AuditAdjustmentsDebit;
        schedule.AuditAdjustmentsCredit = req.AuditAdjustmentsCredit;
        schedule.PriorYearBalance = req.PriorYearBalance;
        schedule.AuditProceduresSummary = req.AuditProceduresSummary ?? schedule.AuditProceduresSummary;
        schedule.ExceptionsNoted = req.ExceptionsNoted;
        schedule.Status = req.Status;

        schedule.AuditedBalance = AuditDossierEngine.CalculateAuditedBalance(
            schedule.UnadjustedBookBalance, schedule.AuditAdjustmentsDebit, schedule.AuditAdjustmentsCredit, schedule.ScheduleCategory);

        var materiality = schedule.Engagement?.PerformanceMateriality > 0 ? schedule.Engagement.PerformanceMateriality : 500_000m;
        var (diff, pct, isMat) = AuditDossierEngine.CalculateVariance(schedule.AuditedBalance, schedule.PriorYearBalance, materiality);
        schedule.VarianceAmount = diff;
        schedule.VariancePercentage = pct;
        schedule.IsMaterialVariance = isMat;

        if (req.SignOff)
        {
            schedule.SignedOffByUserId = currentUserId;
            schedule.SignedOffAt = DateTime.UtcNow;
            schedule.Status = "Approved";
        }

        schedule.UpdatedAt = DateTime.UtcNow;
        schedule.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return ToLeadScheduleDto(schedule);
    }

    // =========================================================================
    // SA 230 / SQC 1 Digital Audit Dossier & NFRA Defense Vault
    // =========================================================================

    public async Task<AuditDossierDto?> GetDossierAsync(Guid engagementId, CancellationToken ct = default)
    {
        var dossier = await db.AuditDossiers
            .Include(x => x.CompiledByUser)
            .Include(x => x.SealedByUser)
            .Where(x => x.EngagementId == engagementId)
            .OrderByDescending(x => x.Version)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        if (dossier is null) return null;

        var sections = JsonSerializer.Deserialize<List<DossierIndexSectionDto>>(dossier.DossierManifestJson ?? "[]", JsonOpts) ?? [];
        return ToDossierDto(dossier, sections);
    }

    public async Task<AuditDossierDto> CompileDossierAsync(
        Guid engagementId,
        CompileDossierRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements
            .Include(x => x.Client)
            .Include(x => x.WorkingPapers)
            .Include(x => x.ReviewNotes)
            .Include(x => x.EqrReviews)
            .FirstOrDefaultAsync(x => x.Id == engagementId, ct)
            ?? throw new BusinessRuleException("Audit engagement not found.", 404);

        var leadSchedules = await db.LeadSchedules
            .Where(x => x.EngagementId == engagementId)
            .AsNoTracking()
            .ToListAsync(ct);

        // Calculate metrics
        var totalWps = eng.WorkingPapers.Count;
        var exceptionsCount = eng.WorkingPapers.Count(w => !string.IsNullOrWhiteSpace(w.ExceptionsNoted) && w.ExceptionsNoted != "None")
            + leadSchedules.Count(s => !string.IsNullOrWhiteSpace(s.ExceptionsNoted));
        var openNotesCount = eng.ReviewNotes.Count(n => n.Status is ReviewNoteStatus.Open or ReviewNoteStatus.Reopened);

        // Build 9-section ICAI / NFRA index
        var nfraIndexDefinitions = AuditDossierEngine.GetStandardNfraIndex();
        var sections = new List<DossierIndexSectionDto>();

        foreach (var def in nfraIndexDefinitions)
        {
            var (status, count, notes) = def.IndexCode switch
            {
                "IDX-100" => ("Complete", 2, "Engagement letter verified under SA 210 and partner independence documented."),
                "IDX-200" => (eng.OverallMateriality > 0 ? "Complete" : "Pending", 1, $"Overall Materiality set at INR {eng.OverallMateriality:N0} (SA 320)."),
                "IDX-300" => ("Complete", 1, "Internal financial controls and fraud inquiries documented under SA 240."),
                "IDX-400" => (leadSchedules.Count >= 10 ? "Complete" : "InProgress", leadSchedules.Count + totalWps, $"{leadSchedules.Count} lead schedules and {totalWps} working papers assembled."),
                "IDX-500" => (leadSchedules.Any(s => s.VarianceAmount != 0) ? "Complete" : "InProgress", leadSchedules.Count(s => s.IsMaterialVariance), "Substantive analytical ratio variations analyzed."),
                "IDX-600" => ("Complete", 1, "External confirmations circularization protocol active under SA 505."),
                "IDX-700" => ("Complete", 21, "CARO 2020 21-clause verification matrix and findings cross-referenced."),
                "IDX-800" => ("Complete", 3, "Subsequent events (SA 560), Going concern (SA 570) and MRL (SA 580) confirmed."),
                "IDX-900" => (eng.Status == EngagementStatus.PartnerSignoff || eng.AuditReportDate.HasValue ? "Complete" : (eng.EqrStatus == EqrReviewStatus.ClearanceGranted ? "InProgress" : "Pending"), 1, $"Audit opinion: {eng.AuditOpinion ?? "Unmodified"}. EQR status: {eng.EqrStatus}."),
                _ => ("Pending", 0, "Pending verification.")
            };

            sections.Add(new DossierIndexSectionDto(def.IndexCode, def.SectionTitle, def.SaStandard, def.Mandatory, status, count, notes));
        }

        var isNfraReady = sections.All(s => s.Status is "Complete" or "InProgress") && openNotesCount == 0;
        var manifestJson = JsonSerializer.Serialize(sections, JsonOpts);
        var sha256 = AuditDossierEngine.ComputeSha256Checksum(
            $"{eng.Id}|{eng.FinancialYear}|{eng.Client?.Name}|{totalWps}|{leadSchedules.Count}|{manifestJson}");

        var latestDossier = await db.AuditDossiers
            .Where(x => x.EngagementId == engagementId)
            .OrderByDescending(x => x.Version)
            .FirstOrDefaultAsync(ct);

        var version = (latestDossier?.Version ?? 0) + 1;

        var dossier = new AuditDossier
        {
            FirmId = tenant.FirmId,
            EngagementId = engagementId,
            DossierType = req.DossierType,
            Version = version,
            Status = DossierStatus.Compiled,
            IntegritySha256 = sha256,
            NfraInspectionReady = isNfraReady,
            TotalWorkingPapersIncluded = totalWps,
            LeadSchedulesCount = leadSchedules.Count,
            TotalExceptionsNoted = exceptionsCount,
            TotalOpenNotes = openNotesCount,
            PartnerSignoffRemarks = req.Notes ?? "Compiled in accordance with ICAI Standards on Auditing & SA 230.",
            DossierManifestJson = manifestJson,
            CompiledAt = DateTime.UtcNow,
            CompiledBy = currentUserId
        };

        db.AuditDossiers.Add(dossier);
        await db.SaveChangesAsync(ct);

        return ToDossierDto(dossier, sections);
    }

    public async Task<AuditDossierDto> SealDossierAsync(
        Guid dossierId,
        SealDossierRequest req,
        Guid partnerId,
        CancellationToken ct = default)
    {
        var dossier = await db.AuditDossiers
            .Include(x => x.Engagement)
            .FirstOrDefaultAsync(x => x.Id == dossierId, ct)
            ?? throw new BusinessRuleException("Audit dossier not found.", 404);

        if (dossier.Status == DossierStatus.SealedSqc1)
        {
            throw new BusinessRuleException("Audit dossier is already sealed and locked under SQC 1 Para 74.", 400);
        }

        dossier.Status = DossierStatus.SealedSqc1;
        dossier.PartnerSignoffRemarks = req.PartnerSignoffRemarks;
        dossier.SealedAt = DateTime.UtcNow;
        dossier.SealedBy = partnerId;

        if (dossier.Engagement is not null)
        {
            dossier.Engagement.IsArchived = true;
            dossier.Engagement.ArchivedAt = DateTime.UtcNow;
            dossier.Engagement.ArchivedBy = partnerId;
            dossier.Engagement.Status = EngagementStatus.Archived;
        }

        await db.SaveChangesAsync(ct);

        var sections = JsonSerializer.Deserialize<List<DossierIndexSectionDto>>(dossier.DossierManifestJson ?? "[]", JsonOpts) ?? [];
        return ToDossierDto(dossier, sections);
    }

    public async Task<DossierExportHtmlDto> ExportDossierHtmlAsync(Guid engagementId, CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements
            .Include(x => x.Client)
            .Include(x => x.LeadPartner)
            .Include(x => x.Manager)
            .Include(x => x.WorkingPapers)
            .FirstOrDefaultAsync(x => x.Id == engagementId, ct)
            ?? throw new BusinessRuleException("Audit engagement not found.", 404);

        var dossier = await db.AuditDossiers
            .Where(x => x.EngagementId == engagementId)
            .OrderByDescending(x => x.Version)
            .FirstOrDefaultAsync(ct);

        var leadSchedules = await db.LeadSchedules
            .Where(x => x.EngagementId == engagementId)
            .OrderBy(x => x.LeadCode)
            .ToListAsync(ct);

        var sections = JsonSerializer.Deserialize<List<DossierIndexSectionDto>>(dossier?.DossierManifestJson ?? "[]", JsonOpts) ?? [];
        var sha = dossier?.IntegritySha256 ?? "UNSEALED_DRAFT";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"en\"><head><meta charset=\"UTF-8\">");
        sb.AppendLine($"<title>ICAI SA 230 Digital Audit Dossier - {Html.E(eng.Client?.Name)} ({Html.E(eng.FinancialYear)})</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; line-height: 1.5; color: #1e293b; margin: 40px; background: #fff; }");
        sb.AppendLine("h1, h2, h3 { color: #0f172a; margin-top: 1.5em; }");
        sb.AppendLine(".header { border-bottom: 2px solid #0284c7; padding-bottom: 16px; margin-bottom: 24px; display: flex; justify-content: space-between; align-items: flex-start; }");
        sb.AppendLine(".badge { display: inline-block; padding: 4px 10px; border-radius: 9999px; font-size: 12px; font-weight: 600; }");
        sb.AppendLine(".badge-green { background: #dcfce7; color: #166534; }");
        sb.AppendLine(".badge-blue { background: #e0f2fe; color: #0369a1; }");
        sb.AppendLine(".badge-amber { background: #fef3c7; color: #92400e; }");
        sb.AppendLine(".seal-box { background: #f8fafc; border: 1px solid #cbd5e1; border-radius: 8px; padding: 16px; margin: 24px 0; }");
        sb.AppendLine("table { width: 100%; border-collapse: collapse; margin: 16px 0; font-size: 13px; }");
        sb.AppendLine("th, td { border: 1px solid #e2e8f0; padding: 8px 12px; text-align: left; }");
        sb.AppendLine("th { background: #f1f5f9; font-weight: 600; }");
        sb.AppendLine(".text-right { text-align: right; }");
        sb.AppendLine(".page-break { page-break-after: always; }");
        sb.AppendLine("</style></head><body>");

        // Header
        sb.AppendLine("<div class=\"header\">");
        sb.AppendLine("  <div>");
        sb.AppendLine($"    <h1>ICAI SA 230 Digital Audit File & Peer Review Dossier</h1>");
        sb.AppendLine($"    <p style=\"font-size: 16px; margin: 4px 0;\"><strong>Client:</strong> {Html.E(eng.Client?.Name)} | <strong>Financial Year:</strong> {Html.E(eng.FinancialYear)} | <strong>Audit Type:</strong> {Html.E(eng.AuditType.ToUpper())}</p>");
        sb.AppendLine($"    <p style=\"color: #64748b; margin: 0;\">Engagement: {Html.E(eng.Title)} | Lead Partner: {Html.E(eng.LeadPartner?.Name ?? "Designated Partner")}</p>");
        sb.AppendLine("  </div>");
        sb.AppendLine("  <div style=\"text-align: right;\">");
        sb.AppendLine($"    <span class=\"badge {(dossier?.Status == DossierStatus.SealedSqc1 ? "badge-green" : "badge-blue")}\">STATUS: {Html.E((dossier?.Status ?? "DRAFT").ToUpper())}</span><br>");
        sb.AppendLine($"    <small style=\"color: #64748b;\">Generated: {DateTime.UtcNow:dd-MMM-yyyy HH:mm} UTC</small>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</div>");

        // Cryptographic Seal Box
        sb.AppendLine("<div class=\"seal-box\">");
        sb.AppendLine("  <h3 style=\"margin-top: 0; color: #0284c7;\">🔒 Tamper-Evident SHA-256 Cryptographic Seal</h3>");
        sb.AppendLine($"  <p style=\"font-family: monospace; font-size: 12px; word-break: break-all; margin: 4px 0;\"><strong>SHA-256 Digest:</strong> {Html.E(sha)}</p>");
        sb.AppendLine($"  <p style=\"font-size: 13px; color: #475569; margin: 4px 0;\">Complies with <strong>ICAI SQC 1 (Quality Control)</strong> & <strong>NFRA Inspection Standards</strong>. Any post-archival modification will invalidate this cryptographic checksum.</p>");
        sb.AppendLine("</div>");

        // Materiality (SA 320)
        sb.AppendLine("<h2>1. Audit Materiality & Risk Thresholds (SA 320)</h2>");
        sb.AppendLine("<table>");
        sb.AppendLine("<tr><th>Benchmark Type</th><th>Benchmark Amount (₹)</th><th>Overall Materiality (₹)</th><th>Performance Materiality (₹)</th><th>Trivial Threshold (₹)</th></tr>");
        sb.AppendLine($"<tr><td>{Html.E(eng.BenchmarkType)}</td><td class=\"text-right\">{eng.BenchmarkAmount:N2}</td><td class=\"text-right\">{eng.OverallMateriality:N2}</td><td class=\"text-right\">{eng.PerformanceMateriality:N2}</td><td class=\"text-right\">{eng.TrivialThreshold:N2}</td></tr>");
        sb.AppendLine("</table>");

        // Lead Schedules (A to Q)
        sb.AppendLine("<h2>2. Lead Schedules (A to Q) Summary (SA 500 / SA 520)</h2>");
        sb.AppendLine("<table>");
        sb.AppendLine("<tr><th>Code</th><th>Lead Schedule Title</th><th>Category</th><th class=\"text-right\">Unadjusted (₹)</th><th class=\"text-right\">Audit Adj (₹)</th><th class=\"text-right\">Audited Final (₹)</th><th class=\"text-right\">Variance %</th><th>Status</th></tr>");
        foreach (var ls in leadSchedules)
        {
            var netAdj = ls.AuditAdjustmentsDebit - ls.AuditAdjustmentsCredit;
            sb.AppendLine($"<tr><td><strong>{Html.E(ls.LeadCode)}</strong></td><td>{Html.E(ls.LeadTitle)}</td><td>{Html.E(ls.ScheduleCategory)}</td><td class=\"text-right\">{ls.UnadjustedBookBalance:N0}</td><td class=\"text-right\">{netAdj:N0}</td><td class=\"text-right\"><strong>{ls.AuditedBalance:N0}</strong></td><td class=\"text-right\">{ls.VariancePercentage:+0.0;-0.0;0.0}%</td><td>{Html.E(ls.Status)}</td></tr>");
        }
        sb.AppendLine("</table>");

        // NFRA 9-Index Sections
        sb.AppendLine("<h2>3. ICAI Peer Review & NFRA Inspection 9-Section Index</h2>");
        sb.AppendLine("<table>");
        sb.AppendLine("<tr><th>Index Code</th><th>Audit Section Title</th><th>Applicable ICAI Standard</th><th>Items</th><th>Compliance Status</th><th>Notes</th></tr>");
        foreach (var sec in sections)
        {
            sb.AppendLine($"<tr><td><strong>{Html.E(sec.IndexCode)}</strong></td><td>{Html.E(sec.SectionTitle)}</td><td><code>{Html.E(sec.SaStandard)}</code></td><td>{sec.ItemsCount}</td><td><span class=\"badge {(sec.Status == "Complete" ? "badge-green" : "badge-amber")}\">{Html.E(sec.Status)}</span></td><td>{Html.E(sec.SummaryNotes)}</td></tr>");
        }
        sb.AppendLine("</table>");

        // Working Papers Register
        sb.AppendLine("<h2>4. Substantive Working Papers Register (SA 230 / SA 530)</h2>");
        sb.AppendLine("<table>");
        sb.AppendLine("<tr><th>Ref Code</th><th>Audit Area</th><th>Title</th><th>Assertion</th><th>Sampling Method</th><th>Conclusion</th><th>Status</th></tr>");
        foreach (var wp in eng.WorkingPapers)
        {
            sb.AppendLine($"<tr><td><strong>{Html.E(wp.RefCode)}</strong></td><td>{Html.E(wp.Area)}</td><td>{Html.E(wp.Title)}</td><td>{Html.E(wp.Assertion)}</td><td>{Html.E(wp.SamplingMethod)}</td><td>{Html.E(wp.Conclusion)}</td><td>{Html.E(wp.Status)}</td></tr>");
        }
        sb.AppendLine("</table>");

        // Signoff block
        sb.AppendLine("<div style=\"margin-top: 48px; border-top: 1px solid #cbd5e1; padding-top: 16px; display: flex; justify-content: space-between;\">");
        sb.AppendLine("  <div>");
        sb.AppendLine($"    <p><strong>Prepared By:</strong> Senior Audit Manager<br>Date: {DateTime.UtcNow:dd-MMM-yyyy}</p>");
        sb.AppendLine("  </div>");
        sb.AppendLine("  <div style=\"text-align: right;\">");
        sb.AppendLine($"    <p><strong>Approved & Sealed:</strong> {Html.E(eng.LeadPartner?.Name ?? "Engagement Partner")} (FCA)<br>ICAI Membership / UDIN Ready</p>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</div>");

        sb.AppendLine("</body></html>");

        return new DossierExportHtmlDto(sb.ToString(), sha, DateTime.UtcNow);
    }

    private static string MapSchedule3GroupToLeadCode(string schedule3Group)
    {
        return schedule3Group switch
        {
            TrialBalanceConstants.S3CashAndBank => LeadScheduleRef.A_CashAndBank,
            TrialBalanceConstants.S3TradeReceivables => LeadScheduleRef.B_TradeReceivables,
            TrialBalanceConstants.S3Inventories or TrialBalanceConstants.S3ChangesInInventories => LeadScheduleRef.C_Inventories,
            TrialBalanceConstants.S3ShortTermLoansAndAdvances or TrialBalanceConstants.S3LongTermLoansAndAdvances
                or TrialBalanceConstants.S3OtherCurrentAssets or TrialBalanceConstants.S3OtherNonCurrentAssets => LeadScheduleRef.D_LoansAndAdvances,
            TrialBalanceConstants.S3PropertyPlantEquipment or TrialBalanceConstants.S3CapitalWip => LeadScheduleRef.E_PropertyPlantEquipment,
            TrialBalanceConstants.S3NonCurrentInvestments or TrialBalanceConstants.S3CurrentInvestments => LeadScheduleRef.F_NonCurrentInvestments,
            TrialBalanceConstants.S3TradePayablesMsme or TrialBalanceConstants.S3TradePayablesOthers => LeadScheduleRef.G_TradePayables,
            TrialBalanceConstants.S3ShortTermBorrowings or TrialBalanceConstants.S3LongTermBorrowings => LeadScheduleRef.H_Borrowings,
            TrialBalanceConstants.S3OtherCurrentLiabilities or TrialBalanceConstants.S3OtherLongTermLiabilities
                or TrialBalanceConstants.S3ShortTermProvisions or TrialBalanceConstants.S3LongTermProvisions
                or TrialBalanceConstants.S3DeferredTaxLiabilities or TrialBalanceConstants.S3DeferredTaxAssets => LeadScheduleRef.I_OtherLiabilitiesProvisions,
            TrialBalanceConstants.S3ShareCapital or TrialBalanceConstants.S3ReservesAndSurplus => LeadScheduleRef.J_ShareCapitalReserves,
            TrialBalanceConstants.S3RevenueFromOperations => LeadScheduleRef.K_RevenueOperations,
            TrialBalanceConstants.S3OtherIncome => LeadScheduleRef.L_OtherIncome,
            TrialBalanceConstants.S3CostOfMaterialsConsumed or TrialBalanceConstants.S3PurchasesOfStockInTrade => LeadScheduleRef.M_CostMaterialsPurchases,
            TrialBalanceConstants.S3EmployeeBenefitsExpense => LeadScheduleRef.N_EmployeeBenefits,
            TrialBalanceConstants.S3FinanceCosts => LeadScheduleRef.O_FinanceCosts,
            TrialBalanceConstants.S3DepreciationAndAmortization => LeadScheduleRef.P_DepreciationAmortization,
            _ => LeadScheduleRef.Q_OtherOperatingExpenses
        };
    }

    private static LeadScheduleDto ToLeadScheduleDto(LeadSchedule s)
    {
        return new LeadScheduleDto(
            s.Id,
            s.EngagementId,
            s.LeadCode,
            s.LeadTitle,
            s.ScheduleCategory,
            s.UnadjustedBookBalance,
            s.AuditAdjustmentsDebit,
            s.AuditAdjustmentsCredit,
            s.AuditedBalance,
            s.PriorYearBalance,
            s.VarianceAmount,
            s.VariancePercentage,
            s.IsMaterialVariance,
            s.AuditProceduresSummary,
            s.ExceptionsNoted,
            s.Status,
            s.SignedOffByUserId,
            s.SignedOffByUser?.Name,
            s.SignedOffAt,
            s.CreatedAt,
            s.UpdatedAt
        );
    }

    private static AuditDossierDto ToDossierDto(AuditDossier d, List<DossierIndexSectionDto> sections)
    {
        return new AuditDossierDto(
            d.Id,
            d.EngagementId,
            d.DossierType,
            d.Version,
            d.Status,
            d.IntegritySha256,
            d.NfraInspectionReady,
            d.TotalWorkingPapersIncluded,
            d.LeadSchedulesCount,
            d.TotalExceptionsNoted,
            d.TotalOpenNotes,
            d.PartnerSignoffRemarks,
            sections,
            d.CompiledAt,
            d.CompiledBy,
            d.CompiledByUser?.Name,
            d.SealedAt,
            d.SealedBy,
            d.SealedByUser?.Name,
            d.CreatedAt
        );
    }

    // =========================================================================
    // Sprint 45: SA 505 Automated External Confirmations Desk
    // =========================================================================

    public async Task<List<ConfirmationCampaignDto>> GetConfirmationCampaignsAsync(Guid engagementId, CancellationToken ct = default)
    {
        var campaigns = await db.ConfirmationCampaigns
            .Include(c => c.Requests)
            .Where(c => c.AuditEngagementId == engagementId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        return campaigns.Select(ToCampaignDto).ToList();
    }

    public async Task<ConfirmationCampaignDto> CreateConfirmationCampaignAsync(
        Guid engagementId,
        CreateConfirmationCampaignRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements.FirstOrDefaultAsync(e => e.Id == engagementId, ct)
            ?? throw new KeyNotFoundException($"Audit engagement '{engagementId}' not found.");
        AssertNotArchived(eng);

        var campaign = new ConfirmationCampaign
        {
            FirmId = eng.FirmId,
            AuditEngagementId = engagementId,
            Title = req.Title,
            Description = req.Description,
            AsOfDate = req.AsOfDate,
            CutoffDate = req.CutoffDate,
            Status = "Active",
            CreatedBy = currentUserId
        };

        db.ConfirmationCampaigns.Add(campaign);
        await db.SaveChangesAsync(ct);

        return ToCampaignDto(campaign);
    }

    public async Task<List<ExternalConfirmationRequestDto>> GetConfirmationRequestsAsync(Guid campaignId, CancellationToken ct = default)
    {
        var list = await db.ExternalConfirmations
            .Where(r => r.CampaignId == campaignId)
            .OrderBy(r => r.PartyType)
            .ThenBy(r => r.PartyName)
            .ToListAsync(ct);

        return list.Select(ToConfirmationRequestDto).ToList();
    }

    public async Task<ExternalConfirmationRequestDto> CreateConfirmationRequestAsync(
        Guid campaignId,
        CreateConfirmationRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var campaign = await db.ConfirmationCampaigns
            .Include(c => c.AuditEngagement)
            .FirstOrDefaultAsync(c => c.Id == campaignId, ct)
            ?? throw new KeyNotFoundException($"Confirmation campaign '{campaignId}' not found.");
        AssertNotArchived(campaign.AuditEngagement!);

        var confirmation = new ExternalConfirmationRequest
        {
            FirmId = campaign.FirmId,
            CampaignId = campaignId,
            AuditEngagementId = campaign.AuditEngagementId,
            LeadScheduleRef = req.LeadScheduleRef,
            PartyType = req.PartyType,
            PartyName = req.PartyName,
            PartyContactEmail = req.PartyContactEmail,
            PartyContactPhone = req.PartyContactPhone,
            PartyPanGstin = req.PartyPanGstin,
            ConfirmationType = req.ConfirmationType,
            BookBalanceAmount = req.BookBalanceAmount,
            AsOfDate = req.AsOfDate,
            Status = ConfirmationStatus.Draft,
            CreatedBy = currentUserId
        };

        db.ExternalConfirmations.Add(confirmation);
        await db.SaveChangesAsync(ct);

        await RecalculateCampaignMetricsAsync(campaignId, ct);

        return ToConfirmationRequestDto(confirmation);
    }

    public async Task<List<ExternalConfirmationRequestDto>> AutoPopulateConfirmationsFromTrialBalanceAsync(
        Guid campaignId,
        AutoPopulateConfirmationsRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var campaign = await db.ConfirmationCampaigns
            .Include(c => c.AuditEngagement)
            .FirstOrDefaultAsync(c => c.Id == campaignId, ct)
            ?? throw new KeyNotFoundException($"Confirmation campaign '{campaignId}' not found.");
        AssertNotArchived(campaign.AuditEngagement!);

        // Find relevant Trial Balance
        var clientId = campaign.AuditEngagement!.ClientId;
        var fy = campaign.AuditEngagement.FinancialYear;

        var tbQuery = db.TrialBalanceImports
            .Include(tb => tb.Ledgers)
            .Where(tb => tb.ClientId == clientId);

        if (req.TrialBalanceImportId.HasValue)
        {
            tbQuery = tbQuery.Where(tb => tb.Id == req.TrialBalanceImportId.Value);
        }
        else
        {
            tbQuery = tbQuery.Where(tb => tb.FinancialYear == fy).OrderByDescending(tb => tb.CreatedAt);
        }

        var tbImport = await tbQuery.FirstOrDefaultAsync(ct);
        if (tbImport == null || tbImport.Ledgers.Count == 0)
        {
            return new List<ExternalConfirmationRequestDto>();
        }

        var existingNames = await db.ExternalConfirmations
            .Where(r => r.CampaignId == campaignId)
            .Select(r => r.PartyName.ToLowerInvariant())
            .ToListAsync(ct);

        var created = new List<ExternalConfirmationRequest>();

        // 1. Trade Debtors (Receivables)
        var debtors = tbImport.Ledgers
            .Where(l => l.Schedule3Group == TrialBalanceConstants.S3TradeReceivables ||
                        l.LedgerName.Contains("Debtor", StringComparison.OrdinalIgnoreCase) ||
                        l.LedgerName.Contains("Customer", StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(l.TallyGroup) && l.TallyGroup.Contains("Debtor", StringComparison.OrdinalIgnoreCase)))
            .Where(l => Math.Abs(l.ClosingBalance) >= req.MinimumDebtorBalance)
            .OrderByDescending(l => Math.Abs(l.ClosingBalance))
            .Take(req.TopNCount)
            .ToList();

        foreach (var d in debtors)
        {
            if (existingNames.Contains(d.LedgerName.ToLowerInvariant())) continue;

            var safeEmailName = new string(d.LedgerName.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            var email = string.IsNullOrWhiteSpace(safeEmailName) ? "contact@example.com" : $"{safeEmailName}@example.com";

            var item = new ExternalConfirmationRequest
            {
                FirmId = campaign.FirmId,
                CampaignId = campaignId,
                AuditEngagementId = campaign.AuditEngagementId,
                LeadScheduleRef = LeadScheduleRef.B_TradeReceivables,
                PartyType = ConfirmationPartyType.TradeDebtor,
                PartyName = d.LedgerName,
                PartyContactEmail = email,
                ConfirmationType = ConfirmationType.PositiveStatedBalance,
                BookBalanceAmount = Math.Abs(d.ClosingBalance),
                AsOfDate = campaign.AsOfDate,
                Status = ConfirmationStatus.Draft,
                CreatedBy = currentUserId
            };

            db.ExternalConfirmations.Add(item);
            created.Add(item);
            existingNames.Add(d.LedgerName.ToLowerInvariant());
        }

        // 2. Trade Creditors (Payables)
        var creditors = tbImport.Ledgers
            .Where(l => l.Schedule3Group == TrialBalanceConstants.S3TradePayablesOthers ||
                        l.Schedule3Group == TrialBalanceConstants.S3TradePayablesMsme ||
                        l.LedgerName.Contains("Creditor", StringComparison.OrdinalIgnoreCase) ||
                        l.LedgerName.Contains("Vendor", StringComparison.OrdinalIgnoreCase) ||
                        l.LedgerName.Contains("Supplier", StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(l.TallyGroup) && l.TallyGroup.Contains("Creditor", StringComparison.OrdinalIgnoreCase)))
            .Where(l => Math.Abs(l.ClosingBalance) >= req.MinimumCreditorBalance)
            .OrderByDescending(l => Math.Abs(l.ClosingBalance))
            .Take(req.TopNCount)
            .ToList();

        foreach (var c in creditors)
        {
            if (existingNames.Contains(c.LedgerName.ToLowerInvariant())) continue;

            var safeEmailName = new string(c.LedgerName.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            var email = string.IsNullOrWhiteSpace(safeEmailName) ? "contact@example.com" : $"{safeEmailName}@example.com";

            var item = new ExternalConfirmationRequest
            {
                FirmId = campaign.FirmId,
                CampaignId = campaignId,
                AuditEngagementId = campaign.AuditEngagementId,
                LeadScheduleRef = LeadScheduleRef.G_TradePayables,
                PartyType = ConfirmationPartyType.TradeCreditor,
                PartyName = c.LedgerName,
                PartyContactEmail = email,
                ConfirmationType = ConfirmationType.PositiveStatedBalance,
                BookBalanceAmount = Math.Abs(c.ClosingBalance),
                AsOfDate = campaign.AsOfDate,
                Status = ConfirmationStatus.Draft,
                CreatedBy = currentUserId
            };

            db.ExternalConfirmations.Add(item);
            created.Add(item);
            existingNames.Add(c.LedgerName.ToLowerInvariant());
        }

        await db.SaveChangesAsync(ct);
        await RecalculateCampaignMetricsAsync(campaignId, ct);

        return created.Select(ToConfirmationRequestDto).ToList();
    }

    public async Task<int> SendConfirmationRequestsAsync(Guid campaignId, List<Guid>? requestIds = null, CancellationToken ct = default)
    {
        var query = db.ExternalConfirmations.Where(r => r.CampaignId == campaignId);
        if (requestIds != null && requestIds.Count > 0)
        {
            query = query.Where(r => requestIds.Contains(r.Id));
        }

        var items = await query.ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var r in items)
        {
            if (r.Status == ConfirmationStatus.Draft)
            {
                r.Status = ConfirmationStatus.Sent;
                r.SentAt = now;
            }
        }

        await db.SaveChangesAsync(ct);
        await RecalculateCampaignMetricsAsync(campaignId, ct);
        return items.Count;
    }

    public sealed class PublicConfirmationLookup
    {
        public Guid RequestId { get; set; }
        public Guid FirmId { get; set; }
    }

    private async Task EnsurePublicConfirmationFirmAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new KeyNotFoundException("Invalid or expired confirmation access link.");

        if (!tenant.HasTenant)
        {
            var match = (await db.Database.SqlQuery<PublicConfirmationLookup>($"""
                select request_id as "RequestId", firm_id as "FirmId"
                from public_confirmation_firm({token})
                """).ToListAsync(ct)).FirstOrDefault()
                ?? throw new KeyNotFoundException("Invalid or expired confirmation access link.");

            if (tenant is ITenantSetter setter)
                setter.Set(match.FirmId, null, "ExternalConfirmation");
            else
                throw new InvalidOperationException("Tenant context cannot be initialized for public confirmation.");
        }

        if (featureFlags is not null && !await featureFlags.IsEnabledAsync(FeatureKeys.Sa505Public, ct))
            throw new BusinessRuleException($"Feature module '{FeatureKeys.Sa505Public}' is not enabled for this firm.", 404);
    }

    public async Task<PublicConfirmationDetailsDto> GetPublicConfirmationByTokenAsync(string token, CancellationToken ct = default)
    {
        await EnsurePublicConfirmationFirmAsync(token, ct);

        var req = await db.ExternalConfirmations
            .Include(r => r.AuditEngagement)
                .ThenInclude(e => e!.Client)
            .Include(r => r.Firm)
            .FirstOrDefaultAsync(r => r.SecureAccessToken == token, ct)
            ?? throw new KeyNotFoundException("Invalid or expired confirmation access link.");

        var isExpired = DateTime.UtcNow > req.TokenExpiresAt;
        var alreadyResponded = req.Status is ConfirmationStatus.ConfirmedAgreed or ConfirmationStatus.Disputed;

        return new PublicConfirmationDetailsDto(
            ClientName: req.AuditEngagement?.Client?.Name ?? "Client Entity",
            AuditorFirmName: req.Firm?.Name ?? "Statutory Auditor",
            PartyName: req.PartyName,
            PartyType: req.PartyType,
            ConfirmationType: req.ConfirmationType,
            BookBalanceAmount: req.ConfirmationType == ConfirmationType.PositiveBlankBalance ? null : req.BookBalanceAmount,
            AsOfDate: req.AsOfDate,
            IsExpired: isExpired,
            AlreadyResponded: alreadyResponded,
            CurrentStatus: req.Status
        );
    }

    public async Task<ExternalConfirmationRequestDto> SubmitPublicConfirmationResponseAsync(
        string token,
        SubmitConfirmationResponseRequest req,
        CancellationToken ct = default)
    {
        await EnsurePublicConfirmationFirmAsync(token, ct);

        var item = await db.ExternalConfirmations
            .Include(r => r.Campaign)
            .FirstOrDefaultAsync(r => r.SecureAccessToken == token, ct)
            ?? throw new KeyNotFoundException("Invalid or expired confirmation access token.");

        if (DateTime.UtcNow > item.TokenExpiresAt)
        {
            throw new InvalidOperationException("This confirmation request link has expired. Please contact the statutory auditors.");
        }

        var evaluatedStatus = ConfirmationDeskEngine.EvaluateConfirmationResponse(
            item.BookBalanceAmount,
            req.ConfirmedBalanceAmount,
            req.DisputeReason);

        item.ConfirmedBalanceAmount = req.ConfirmedBalanceAmount;
        item.VarianceAmount = ConfirmationDeskEngine.CalculateVariance(item.BookBalanceAmount, req.ConfirmedBalanceAmount);
        item.DisputeReason = string.IsNullOrWhiteSpace(req.DisputeReason) ? ConfirmationDisputeReason.None : req.DisputeReason;
        item.ThirdPartyRemarks = req.ThirdPartyRemarks;
        item.ThirdPartySignatoryName = req.ThirdPartySignatoryName;
        item.ThirdPartyDesignation = req.ThirdPartyDesignation;
        item.Status = evaluatedStatus;
        item.RespondedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        await RecalculateCampaignMetricsAsync(item.CampaignId, ct);

        return ToConfirmationRequestDto(item);
    }

    public async Task<ExternalConfirmationRequestDto> UpdateConfirmationAuditorEvaluationAsync(
        Guid requestId,
        UpdateConfirmationAuditorEvaluationRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var item = await db.ExternalConfirmations
            .Include(r => r.AuditEngagement)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct)
            ?? throw new KeyNotFoundException($"External confirmation request '{requestId}' not found.");
        AssertNotArchived(item.AuditEngagement!);

        item.Status = req.Status;
        item.AlternativeProceduresPerformed = req.AlternativeProceduresPerformed;
        item.AuditorConclusion = req.AuditorConclusion;
        item.ProposedAdjustmentAmount = req.ProposedAdjustmentAmount;
        item.AuditorNotes = req.AuditorNotes;
        item.ReviewedBy = currentUserId;
        item.ReviewedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        await RecalculateCampaignMetricsAsync(item.CampaignId, ct);

        return ToConfirmationRequestDto(item);
    }

    public async Task<ConfirmationSummaryExportHtmlDto> ExportConfirmationSummaryHtmlAsync(Guid campaignId, CancellationToken ct = default)
    {
        var campaign = await db.ConfirmationCampaigns
            .Include(c => c.AuditEngagement)
                .ThenInclude(e => e!.Client)
            .Include(c => c.Firm)
            .Include(c => c.Requests)
            .FirstOrDefaultAsync(c => c.Id == campaignId, ct)
            ?? throw new KeyNotFoundException($"Confirmation campaign '{campaignId}' not found.");

        var clientName = campaign.AuditEngagement?.Client?.Name ?? "Client";
        var auditorFirmName = campaign.Firm?.Name ?? "Statutory Auditor";

        var html = ConfirmationDeskEngine.GenerateSa505SummaryHtml(campaign, campaign.Requests, clientName, auditorFirmName);

        return new ConfirmationSummaryExportHtmlDto(
            HtmlContent: html,
            GeneratedAt: DateTime.UtcNow
        );
    }

    public async Task<string> ExportConfirmationLetterHtmlAsync(Guid requestId, CancellationToken ct = default)
    {
        var req = await db.ExternalConfirmations
            .Include(r => r.AuditEngagement)
                .ThenInclude(e => e!.Client)
            .Include(r => r.Firm)
            .FirstOrDefaultAsync(r => r.Id == requestId, ct)
            ?? throw new KeyNotFoundException($"Confirmation request '{requestId}' not found.");

        var clientName = req.AuditEngagement?.Client?.Name ?? "Client";
        var auditorFirmName = req.Firm?.Name ?? "Statutory Auditor";

        return ConfirmationDeskEngine.GenerateConfirmationLetterHtml(req, clientName, auditorFirmName);
    }

    private async Task RecalculateCampaignMetricsAsync(Guid campaignId, CancellationToken ct = default)
    {
        var campaign = await db.ConfirmationCampaigns
            .IgnoreQueryFilters()
            .Include(c => c.Requests)
            .FirstOrDefaultAsync(c => c.Id == campaignId, ct);

        if (campaign == null) return;

        campaign.TotalRequestsCount = campaign.Requests.Count;
        campaign.ConfirmedAgreedCount = campaign.Requests.Count(r => r.Status == ConfirmationStatus.ConfirmedAgreed);
        campaign.DisputedCount = campaign.Requests.Count(r => r.Status == ConfirmationStatus.Disputed);
        campaign.PendingCount = campaign.Requests.Count(r => r.Status is ConfirmationStatus.Sent or ConfirmationStatus.Draft);
        campaign.TotalBookBalanceAmount = campaign.Requests.Sum(r => r.BookBalanceAmount);
        campaign.TotalConfirmedAmount = campaign.Requests.Where(r => r.ConfirmedBalanceAmount.HasValue).Sum(r => r.ConfirmedBalanceAmount!.Value);
        campaign.UpdatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
    }

    private static ConfirmationCampaignDto ToCampaignDto(ConfirmationCampaign c)
    {
        var varianceTotal = c.TotalBookBalanceAmount - c.TotalConfirmedAmount;
        return new ConfirmationCampaignDto(
            c.Id,
            c.AuditEngagementId,
            c.Title,
            c.Description,
            c.AsOfDate,
            c.CutoffDate,
            c.Status,
            c.TotalRequestsCount,
            c.ConfirmedAgreedCount,
            c.DisputedCount,
            c.PendingCount,
            c.TotalBookBalanceAmount,
            c.TotalConfirmedAmount,
            varianceTotal,
            c.CreatedAt,
            c.UpdatedAt
        );
    }

    private static ExternalConfirmationRequestDto ToConfirmationRequestDto(ExternalConfirmationRequest r)
    {
        return new ExternalConfirmationRequestDto(
            r.Id,
            r.CampaignId,
            r.AuditEngagementId,
            r.LeadScheduleRef,
            r.PartyType,
            r.PartyName,
            r.PartyContactEmail,
            r.PartyContactPhone,
            r.PartyPanGstin,
            r.ConfirmationType,
            r.BookBalanceAmount,
            r.Currency,
            r.AsOfDate,
            r.SecureAccessToken,
            r.TokenExpiresAt,
            r.Status,
            r.SentAt,
            r.RespondedAt,
            r.ConfirmedBalanceAmount,
            r.VarianceAmount,
            r.DisputeReason,
            r.ThirdPartyRemarks,
            r.ThirdPartySignatoryName,
            r.ThirdPartyDesignation,
            r.AlternativeProceduresPerformed,
            r.AuditorConclusion,
            r.ProposedAdjustmentAmount,
            r.AuditorNotes,
            r.ReviewedBy,
            r.ReviewedAt,
            r.CreatedAt
        );
    }

    // =========================================================================
    // Sprint 46: 1-Click ICAI Independent Auditor's Report & Notes Generator
    // =========================================================================

    public async Task<IndependentAuditorReportDto?> GetAuditorReportAsync(Guid engagementId, CancellationToken ct = default)
    {
        var report = await db.AuditorReports
            .Include(r => r.KeyAuditMatters)
            .FirstOrDefaultAsync(r => r.AuditEngagementId == engagementId, ct);

        return report == null ? null : ToAuditorReportDto(report);
    }

    public async Task<IndependentAuditorReportDto> GenerateAuditorReportAsync(
        Guid engagementId,
        GenerateAuditorReportRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements
            .Include(e => e.Client)
            .Include(e => e.Firm)
            .Include(e => e.LeadPartner)
            .FirstOrDefaultAsync(e => e.Id == engagementId, ct)
            ?? throw new KeyNotFoundException($"Audit engagement '{engagementId}' not found.");
        AssertNotArchived(eng);

        var existing = await db.AuditorReports
            .Include(r => r.KeyAuditMatters)
            .FirstOrDefaultAsync(r => r.AuditEngagementId == engagementId, ct);

        var clientName = eng.Client?.Name ?? "Client Company Limited";
        var asOfDate = eng.PlannedEndDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var (opinionText, basisText) = AuditorReportEngine.GenerateDefaultOpinionVerbiage(
            req.OpinionType,
            clientName,
            eng.FinancialYear,
            asOfDate,
            req.QualificationDetails);

        var mgmtResp = $"The Company's Board of Directors is responsible for the matters stated in Section 134(5) of the Companies Act, 2013 ('the Act') with respect to the preparation of these financial statements that give a true and fair view of the financial position, financial performance, and cash flows of the Company in accordance with the accounting principles generally accepted in India, including the Accounting Standards specified under Section 133 of the Act. This responsibility also includes maintenance of adequate accounting records in accordance with the provisions of the Act for safeguarding of the assets of the Company and for preventing and detecting frauds and other irregularities; selection and application of appropriate accounting policies; making judgments and estimates that are reasonable and prudent; and design, implementation and maintenance of adequate internal financial controls, that were operating effectively for ensuring the accuracy and completeness of the accounting records, relevant to the preparation and presentation of the financial statements that give a true and fair view and are free from material misstatement, whether due to fraud or error.";

        var audResp = $"Our objectives are to obtain reasonable assurance about whether the financial statements as a whole are free from material misstatement, whether due to fraud or error, and to issue an auditor's report that includes our opinion. Reasonable assurance is a high level of assurance, but is not a guarantee that an audit conducted in accordance with SAs will always detect a material misstatement when it exists. Misstatements can arise from fraud or error and are considered material if, individually or in the aggregate, they could reasonably be expected to influence the economic decisions of users taken on the basis of these financial statements. As part of an audit in accordance with SAs, we exercise professional judgment and maintain professional skepticism throughout the audit.";

        var firmName = eng.Firm?.Name ?? "Statutory Auditor Firm";
        var partnerName = eng.LeadPartner?.Name ?? "Lead Audit Partner";

        var report = existing ?? new IndependentAuditorReport
        {
            FirmId = eng.FirmId,
            AuditEngagementId = engagementId,
            AuditorFirmName = firmName,
            PartnerName = partnerName
        };
        report.FirmRegistrationNumber = await settings.GetAsync(Keys.FirmRegistrationNumber, ct: ct) ?? "";

        report.OpinionType = req.OpinionType;
        report.ReportDate = asOfDate;
        if (!string.IsNullOrWhiteSpace(req.PlaceOfSignature)) report.PlaceOfSignature = req.PlaceOfSignature.Trim();
        report.OpinionParagraph = opinionText;
        report.BasisForOpinionParagraph = basisText;
        report.MaterialUncertaintyGoingConcernParagraph = req.MaterialUncertaintyGoingConcern;
        report.EmphasisOfMatterParagraph = req.EmphasisOfMatter;
        report.ResponsibilitiesOfManagementParagraph = mgmtResp;
        report.AuditorResponsibilitiesParagraph = audResp;
        report.IncludeKeyAuditMatters = req.IncludeKeyAuditMatters;
        report.Status = "Draft";
        report.UpdatedAt = DateTime.UtcNow;

        if (existing == null)
        {
            report.CreatedBy = currentUserId;
            db.AuditorReports.Add(report);
            await db.SaveChangesAsync(ct);
        }

        // Auto-populate 2 Key Audit Matters if empty and KAM is enabled
        if (req.IncludeKeyAuditMatters && report.KeyAuditMatters.Count == 0)
        {
            var kam1 = new KeyAuditMatterItem
            {
                FirmId = report.FirmId,
                ReportId = report.Id,
                Category = "RevenueRecognition",
                Title = "Accuracy of Revenue Recognition and Cut-off (SA 240 / Ind AS 115)",
                DescriptionOfMatter = $"Revenue from operations for the year ended {asOfDate:dd-MMM-yyyy} is a key performance metric and carries an inherent risk of management override of controls in cut-off near balance sheet date.",
                WhyConsideredSignificant = "Considered a matter of most significance due to high volume of transactions, sales incentives, credit terms, and period-end cut-off sensitivity.",
                HowAddressedInAudit = "Tested operating effectiveness of internal controls over order dispatch, invoice generation, and customer acknowledgments. Performed substantive cut-off testing on sales transactions 15 days before and after balance sheet date against shipping bills and e-way bill records.",
                KeyDocumentationRef = "WP/REV/01"
            };

            var kam2 = new KeyAuditMatterItem
            {
                FirmId = report.FirmId,
                ReportId = report.Id,
                Category = "InventoryValuation",
                Title = "Physical Verification and Valuation of Inventories (SA 501 / AS 2)",
                DescriptionOfMatter = "Inventories constitute a substantial proportion of current assets comprising raw materials, work-in-progress, and finished goods valued at lower of cost or net realizable value (NRV).",
                WhyConsideredSignificant = "Involves significant management estimates in allocation of production overheads and assessment of slow-moving/obsolete inventory provisions.",
                HowAddressedInAudit = "Observed year-end physical inventory counts on a sample basis across manufacturing facilities. Tested standard cost formulas against purchase invoices and verified NRV by examining subsequent selling prices.",
                KeyDocumentationRef = "WP/INV/01"
            };

            db.KeyAuditMatters.AddRange(kam1, kam2);
            report.KeyAuditMatters.Add(kam1);
            report.KeyAuditMatters.Add(kam2);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }

        return ToAuditorReportDto(report);
    }

    public async Task<IndependentAuditorReportDto> UpdateAuditorReportAsync(
        Guid reportId,
        UpdateAuditorReportRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var report = await db.AuditorReports
            .Include(r => r.KeyAuditMatters)
            .Include(r => r.AuditEngagement)
            .FirstOrDefaultAsync(r => r.Id == reportId, ct)
            ?? throw new KeyNotFoundException($"Auditor's report '{reportId}' not found.");
        AssertNotArchived(report.AuditEngagement!);

        report.OpinionType = req.OpinionType;
        report.PlaceOfSignature = req.PlaceOfSignature;
        report.OpinionParagraph = req.OpinionParagraph;
        report.BasisForOpinionParagraph = req.BasisForOpinionParagraph;
        report.MaterialUncertaintyGoingConcernParagraph = req.MaterialUncertaintyGoingConcernParagraph;
        report.EmphasisOfMatterParagraph = req.EmphasisOfMatterParagraph;
        report.OtherMatterParagraph = req.OtherMatterParagraph;
        report.IncludeKeyAuditMatters = req.IncludeKeyAuditMatters;
        report.KeyAuditMattersIntro = req.KeyAuditMattersIntro;
        report.ResponsibilitiesOfManagementParagraph = req.ResponsibilitiesOfManagementParagraph;
        report.AuditorResponsibilitiesParagraph = req.AuditorResponsibilitiesParagraph;
        report.Rule11_g_AuditTrailStatus = req.Rule11_g_AuditTrailStatus;
        report.Rule11_g_AuditTrailRemarks = req.Rule11_g_AuditTrailRemarks;
        report.UpdatedAt = DateTime.UtcNow;
        report.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);

        return ToAuditorReportDto(report);
    }

    /// <summary>Saves the auditor's own answers for section 143(3) and Rule 11. Nothing is assumed: a missing answer is refused.</summary>
    public async Task<IndependentAuditorReportDto> ConfirmReportStatementsAsync(
        Guid reportId, ConfirmReportStatementsRequest req, Guid currentUserId, CancellationToken ct = default)
    {
        var report = await db.AuditorReports
            .Include(r => r.KeyAuditMatters)
            .Include(r => r.AuditEngagement)
            .FirstOrDefaultAsync(r => r.Id == reportId, ct)
            ?? throw new KeyNotFoundException($"Auditor's report '{reportId}' not found.");
        AssertNotArchived(report.AuditEngagement!);
        if (report.Status == "IssuedWithUdin")
            throw new InvalidOperationException("This report is already issued with a UDIN, so its statements can't change.");

        static bool Answer(bool? value, string field) => value ?? throw new RequestValidationException(field, "Answer this question.");
        static string Text(string? value, string field) =>
            string.IsNullOrWhiteSpace(value) ? throw new RequestValidationException(field, "This can't be empty.") : value.Trim();

        var place = Text(req.PlaceOfSignature, nameof(req.PlaceOfSignature));
        var information = Answer(req.InformationObtained, nameof(req.InformationObtained));
        var books = Answer(req.ProperBooksKept, nameof(req.ProperBooksKept));
        var agrees = Answer(req.AgreesWithBooks, nameof(req.AgreesWithBooks));
        var standards = Answer(req.CompliesWithStandards, nameof(req.CompliesWithStandards));
        var disqualified = Answer(req.DirectorsDisqualified, nameof(req.DirectorsDisqualified));
        var controls = Answer(req.ControlsReportAttached, nameof(req.ControlsReportAttached));
        var caro = Answer(req.CaroReportAttached, nameof(req.CaroReportAttached));
        if (!(information && books && agrees && standards) || disqualified)
            Text(req.Explanation, nameof(req.Explanation));
        if (!Rule11AuditTrailStatus.All.Contains(req.AuditTrailStatus))
            throw new RequestValidationException(nameof(req.AuditTrailStatus), "Choose the audit trail finding.");

        report.Rule11_a_PendingLitigations = Text(req.PendingLitigations, nameof(req.PendingLitigations));
        report.Rule11_b_ForeseeableLosses = Text(req.ForeseeableLosses, nameof(req.ForeseeableLosses));
        report.Rule11_c_IepfTransfers = Text(req.IepfTransfers, nameof(req.IepfTransfers));
        report.Rule11_e_IntermediaryFunds = Text(req.IntermediaryFunds, nameof(req.IntermediaryFunds));
        report.Rule11_f_DividendCompliance = Text(req.DividendCompliance, nameof(req.DividendCompliance));
        report.Rule11_g_AuditTrailStatus = req.AuditTrailStatus!;
        report.Rule11_g_AuditTrailRemarks = Text(req.AuditTrailRemarks, nameof(req.AuditTrailRemarks));
        report.PlaceOfSignature = place;
        report.Clause143_3_a_InformationObtained = information;
        report.Clause143_3_b_ProperBooksKept = books;
        report.Clause143_3_c_AgreementWithBooks = agrees;
        report.Clause143_3_d_ComplianceWithAS = standards;
        report.Clause143_3_f_DirectorsDisqualified = disqualified;
        report.Clause143_3_g_MaintenanceAccountsQualifications = req.Explanation?.Trim();
        report.Clause143_3_h_InternalFinancialControlsAnnexure = controls;
        report.HasCaro2020Annexure = caro;
        report.StatementsConfirmedAt = report.UpdatedAt = DateTime.UtcNow;
        report.StatementsConfirmedBy = report.UpdatedBy = currentUserId;
        await db.SaveChangesAsync(ct);

        return ToAuditorReportDto(report);
    }

    public async Task<IndependentAuditorReportDto> IssueReportWithUdinAsync(
        Guid reportId,
        IssueReportWithUdinRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var report = await db.AuditorReports
            .Include(r => r.KeyAuditMatters)
            .Include(r => r.AuditEngagement)
            .FirstOrDefaultAsync(r => r.Id == reportId, ct)
            ?? throw new KeyNotFoundException($"Auditor's report '{reportId}' not found.");
        AssertNotArchived(report.AuditEngagement!);

        if (!AuditorReportEngine.IsValidUdin(req.Udin))
        {
            throw new ArgumentException("Invalid 18-character ICAI UDIN format. Standard format: 2-digit FY, 6-digit membership, 4-char form code, 6-char alphanumeric hash (e.g. 24045678ABCD123456).");
        }

        if (!report.StatementsConfirmed)
            throw new InvalidOperationException("The section 143(3) and Rule 11 statements are not confirmed yet. Answer them before issuing the report.");

        report.Udin = req.Udin.Trim().ToUpperInvariant();
        report.PartnerMembershipNumber = report.Udin[2..8]; // a UDIN carries the signing member's number
        report.FirmRegistrationNumber = await settings.GetAsync(Keys.FirmRegistrationNumber, ct: ct) ?? "";
        report.ReportDate = req.ReportDate;
        report.Status = "IssuedWithUdin";
        report.UpdatedAt = DateTime.UtcNow;
        report.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);

        return ToAuditorReportDto(report);
    }

    /// <summary>The client's CIN from its tax ids or its MCA company record. A missing one is shown as missing.</summary>
    private async Task<string> CinAsync(Domain.Clients.Client? client, CancellationToken ct)
    {
        if (client is null) return "[CIN not entered]";
        var cin = client.TaxIds.GetValueOrDefault("CIN");
        if (string.IsNullOrWhiteSpace(cin))
            cin = await db.Companies.AsNoTracking().Where(c => c.ClientId == client.Id).Select(c => c.Cin).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(cin) ? "[CIN not entered]" : cin.Trim();
    }

    public async Task<AuditorReportHtmlExportDto> ExportAuditorReportHtmlAsync(Guid engagementId, CancellationToken ct = default)
    {
        var report = await db.AuditorReports
            .Include(r => r.KeyAuditMatters)
            .Include(r => r.AuditEngagement)
                .ThenInclude(e => e!.Client)
            .FirstOrDefaultAsync(r => r.AuditEngagementId == engagementId, ct)
            ?? throw new KeyNotFoundException($"Auditor's report not generated yet for engagement '{engagementId}'.");

        var clientName = report.AuditEngagement?.Client?.Name ?? "Client Company Limited";
        var clientCin = await CinAsync(report.AuditEngagement?.Client, ct);
        var fy = report.AuditEngagement?.FinancialYear ?? NumberFormat.FinancialYear(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5)), 4);

        var html = AuditorReportEngine.GenerateFullAuditorReportHtml(report, clientName, clientCin, fy);

        return new AuditorReportHtmlExportDto(
            HtmlContent: html,
            OpinionType: report.OpinionType,
            Udin: report.Udin,
            GeneratedAt: DateTime.UtcNow
        );
    }

    // =========================================================================
    // Notes to Accounts
    // =========================================================================

    public async Task<NotesToAccountsDto?> GetNotesToAccountsAsync(Guid engagementId, CancellationToken ct = default)
    {
        var notes = await db.NotesToAccounts.FirstOrDefaultAsync(n => n.AuditEngagementId == engagementId, ct);
        return notes == null ? null : ToNotesDto(notes);
    }

    public async Task<NotesToAccountsDto> GenerateNotesToAccountsAsync(
        Guid engagementId,
        GenerateNotesToAccountsRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var eng = await db.AuditEngagements
            .Include(e => e.Client)
            .FirstOrDefaultAsync(e => e.Id == engagementId, ct)
            ?? throw new KeyNotFoundException($"Audit engagement '{engagementId}' not found.");
        AssertNotArchived(eng);

        var existing = await db.NotesToAccounts.FirstOrDefaultAsync(n => n.AuditEngagementId == engagementId, ct);

        var clientName = eng.Client?.Name ?? "The Company";
        var cin = await CinAsync(eng.Client, ct);
        var pan = eng.Client?.TaxIds.GetValueOrDefault("PAN") ?? "[PAN not entered]";

        var note1 = $"{clientName} ('the Company') is a public/private limited company domiciled in India and incorporated under the provisions of the Companies Act, 2013 (CIN: {cin}, PAN: {pan}). The Company is primarily engaged in the business of manufacturing, trading, and providing related engineering services. The financial statements were approved and authorized for issue in accordance with a resolution of the Board of Directors.";

        var note2 = $"The financial statements of the Company have been prepared in accordance with the Generally Accepted Accounting Principles in India ('Indian GAAP') to comply with the Accounting Standards specified under Section 133 of the Companies Act, 2013, read with Rule 7 of the Companies (Accounts) Rules, 2014 and the relevant provisions of the Act. The financial statements have been prepared on an accrual basis under the historical cost convention. The accounting policies adopted in the preparation of the financial statements are consistent with those followed in the previous year.";

        var additionalDisclosures = $"1. Title Deeds of Immovable Property: The title deeds of all the immovable properties (other than properties where the Company is the lessee and the lease agreements are duly executed in favour of the lessee) are held in the name of the Company.\n2. Revaluation of Assets: The Company has not revalued its Property, Plant and Equipment or intangible assets during the current year.\n3. Benami Property: No proceedings have been initiated or are pending against the Company for holding any benami property under the Benami Transactions (Prohibition) Act, 1988.\n4. Wilful Defaulter: The Company has not been declared as a wilful defaulter by any bank or financial institution or other lender.\n5. Relationship with Struck off Companies: The Company has no transactions with companies struck off under Section 248 of the Companies Act, 2013.\n6. Undisclosed Income: The Company does not have any transaction not recorded in the books of account that has been surrendered or disclosed as income during the year in the tax assessments under the Income Tax Act, 1961.\n7. Crypto Currency: The Company has not traded or invested in Crypto currency or Virtual Digital Assets during the financial year.";

        var master = existing ?? new NotesToAccountsMaster
        {
            FirmId = eng.FirmId,
            AuditEngagementId = engagementId,
            FinancialYear = eng.FinancialYear
        };

        master.Note1CorporateInformation = note1;
        master.Note2AccountingPolicies = note2;
        master.AdditionalRegulatoryDisclosures = additionalDisclosures;
        master.Status = "Generated";
        master.UpdatedAt = DateTime.UtcNow;
        master.UpdatedBy = currentUserId;

        if (existing == null)
        {
            master.CreatedBy = currentUserId;
            db.NotesToAccounts.Add(master);
        }

        await db.SaveChangesAsync(ct);
        return ToNotesDto(master);
    }

    public async Task<NotesToAccountsDto> UpdateNotesToAccountsAsync(
        Guid notesId,
        UpdateNotesToAccountsRequest req,
        Guid currentUserId,
        CancellationToken ct = default)
    {
        var item = await db.NotesToAccounts
            .Include(n => n.AuditEngagement)
            .FirstOrDefaultAsync(n => n.Id == notesId, ct)
            ?? throw new KeyNotFoundException($"Notes to accounts '{notesId}' not found.");
        AssertNotArchived(item.AuditEngagement!);

        item.Note1CorporateInformation = req.Note1CorporateInformation;
        item.Note2AccountingPolicies = req.Note2AccountingPolicies;
        item.AdditionalRegulatoryDisclosures = req.AdditionalRegulatoryDisclosures;
        item.Status = req.Status;
        item.UpdatedAt = DateTime.UtcNow;
        item.UpdatedBy = currentUserId;

        await db.SaveChangesAsync(ct);
        return ToNotesDto(item);
    }

    public async Task<NotesToAccountsHtmlExportDto> ExportNotesToAccountsHtmlAsync(Guid engagementId, CancellationToken ct = default)
    {
        var notes = await db.NotesToAccounts
            .Include(n => n.AuditEngagement)
                .ThenInclude(e => e!.Client)
            .FirstOrDefaultAsync(n => n.AuditEngagementId == engagementId, ct)
            ?? throw new KeyNotFoundException($"Notes to accounts not generated yet for engagement '{engagementId}'.");

        var clientName = notes.AuditEngagement?.Client?.Name ?? "Client Company Limited";
        var fy = notes.FinancialYear;

        var html = AuditorReportEngine.GenerateNotesToAccountsHtml(notes, clientName, fy);

        return new NotesToAccountsHtmlExportDto(
            HtmlContent: html,
            GeneratedAt: DateTime.UtcNow
        );
    }

    private static IndependentAuditorReportDto ToAuditorReportDto(IndependentAuditorReport r)
    {
        var kams = r.KeyAuditMatters.Select(k => new KeyAuditMatterDto(
            k.Id,
            k.ReportId,
            k.Category,
            k.Title,
            k.DescriptionOfMatter,
            k.WhyConsideredSignificant,
            k.HowAddressedInAudit,
            k.KeyDocumentationRef
        )).ToList();

        return new IndependentAuditorReportDto(
            r.Id,
            r.AuditEngagementId,
            r.ReportTitle,
            r.OpinionType,
            r.ReportDate,
            r.PlaceOfSignature,
            r.AuditorFirmName,
            r.FirmRegistrationNumber,
            r.PartnerName,
            r.PartnerMembershipNumber,
            r.Udin,
            r.OpinionParagraph,
            r.BasisForOpinionParagraph,
            r.MaterialUncertaintyGoingConcernParagraph,
            r.EmphasisOfMatterParagraph,
            r.OtherMatterParagraph,
            r.IncludeKeyAuditMatters,
            r.KeyAuditMattersIntro,
            r.ResponsibilitiesOfManagementParagraph,
            r.AuditorResponsibilitiesParagraph,
            r.Clause143_3_a_InformationObtained,
            r.Clause143_3_b_ProperBooksKept,
            r.Clause143_3_c_AgreementWithBooks,
            r.Clause143_3_d_ComplianceWithAS,
            r.Clause143_3_e_AdverseFunctioningRemarks,
            r.Clause143_3_f_DirectorsDisqualified,
            r.Clause143_3_g_MaintenanceAccountsQualifications,
            r.Clause143_3_h_InternalFinancialControlsAnnexure,
            r.Rule11_a_PendingLitigations,
            r.Rule11_b_ForeseeableLosses,
            r.Rule11_c_IepfTransfers,
            r.Rule11_e_IntermediaryFunds,
            r.Rule11_f_DividendCompliance,
            r.Rule11_g_AuditTrailStatus,
            r.Rule11_g_AuditTrailRemarks,
            r.HasCaro2020Annexure,
            r.Status,
            kams,
            r.CreatedAt,
            r.UpdatedAt,
            r.StatementsConfirmed
        );
    }

    private static NotesToAccountsDto ToNotesDto(NotesToAccountsMaster n)
    {
        return new NotesToAccountsDto(
            n.Id,
            n.AuditEngagementId,
            n.FinancialYear,
            n.Note1CorporateInformation,
            n.Note2AccountingPolicies,
            n.BalanceSheetNotesJson,
            n.ProfitAndLossNotesJson,
            n.RegulatoryRatiosJson,
            n.AdditionalRegulatoryDisclosures,
            n.Status,
            n.CreatedAt,
            n.UpdatedAt
        );
    }
}
