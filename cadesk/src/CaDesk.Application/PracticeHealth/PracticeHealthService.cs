using System.Text.Json;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Configuration;
using CaDesk.Domain.Billing;
using CaDesk.Domain.PracticeHealth;
using Microsoft.EntityFrameworkCore;

namespace CaDesk.Application.PracticeHealth;

public class PracticeHealthService : IPracticeHealthService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public PracticeHealthService(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<FirmTelemetryDto> GetFirmTelemetryAsync(CancellationToken ct = default)
    {
        var oneYearAgo = DateTime.UtcNow.AddYears(-1);

        // Actual Invoices (exclude drafts & cancelled)
        var invoices = await _db.Invoices.AsNoTracking()
            .Where(x => x.FirmId == _tenant.FirmId
                && x.Status != InvoiceStatus.Draft
                && x.Status != InvoiceStatus.Cancelled
                && x.CreatedAt >= oneYearAgo)
            .ToListAsync(ct);

        decimal totalBillings = invoices.Sum(x => x.TotalAmount);
        if (totalBillings == 0)
        {
            // Fallback to all issued invoices if none in the last 1 year
            totalBillings = await _db.Invoices.AsNoTracking()
                .Where(x => x.FirmId == _tenant.FirmId
                    && x.Status != InvoiceStatus.Draft
                    && x.Status != InvoiceStatus.Cancelled)
                .SumAsync(x => x.TotalAmount, ct);
        }

        // Payments / Collections
        var payments = await _db.Payments.AsNoTracking()
            .Where(x => x.FirmId == _tenant.FirmId && x.CreatedAt >= oneYearAgo)
            .ToListAsync(ct);

        decimal totalCollections = payments.Sum(x => x.Amount);
        if (totalCollections == 0)
        {
            totalCollections = await _db.Payments.AsNoTracking()
                .Where(x => x.FirmId == _tenant.FirmId)
                .SumAsync(x => x.Amount, ct);
        }

        // Clients count
        int activeClients = await _db.Clients.AsNoTracking().CountAsync(x => x.FirmId == _tenant.FirmId && x.IsActive, ct);

        // Staff & Partners
        var users = await _db.Users.AsNoTracking().Where(u => u.FirmId == _tenant.FirmId && u.IsActive).ToListAsync(ct);
        int totalStaff = users.Count;
        int partnersCount = await _db.PartnerEquities.AsNoTracking().CountAsync(x => x.FirmId == _tenant.FirmId && x.IsActive, ct);
        if (partnersCount == 0)
        {
            partnersCount = users.Count(u =>
                u.Email.Contains("partner", StringComparison.OrdinalIgnoreCase)
                || u.Name.Contains("Partner", StringComparison.OrdinalIgnoreCase));
        }

        // Outstanding Receivables (exact lowercase DB InvoiceStatus constants: "sent", "partially_paid")
        decimal outstandingReceivables = await _db.Invoices.AsNoTracking()
            .Where(x => x.FirmId == _tenant.FirmId
                && (x.Status == InvoiceStatus.Sent || x.Status == InvoiceStatus.PartiallyPaid)
                && x.TotalAmount > x.PaidAmount)
            .SumAsync(x => x.TotalAmount - x.PaidAmount, ct);

        // DSO Calculation
        decimal dso = totalBillings > 0
            ? Math.Round((outstandingReceivables / totalBillings) * 365m, 1)
            : 0m;

        decimal realizationRate = totalBillings > 0
            ? Math.Min(100m, Math.Round((totalCollections / totalBillings) * 100m, 1))
            : 0m;

        decimal leverage = partnersCount > 0 ? Math.Round((decimal)totalStaff / partnersCount, 1) : 0m;

        return new FirmTelemetryDto(
            AnnualGrossBillings: totalBillings,
            AnnualCollections: totalCollections,
            ActiveClientsCount: activeClients,
            ActivePartnersCount: partnersCount,
            ActiveStaffCount: totalStaff,
            TotalOutstandingReceivables: outstandingReceivables,
            EstimatedDsoDays: dso,
            EstimatedRealizationRate: realizationRate,
            StaffLeverageRatio: leverage
        );
    }

    public PracticeValuationEngine.ValuationResult CalculateValuation(CalculateValuationRequest req)
    {
        ValidateValuationInputs(req.AnnualGrossRevenue, req.RecurringComplianceRevenue, req.AdvisoryAndOneOffRevenue,
            req.PartnerNormalizedCompensation, req.NetTangibleAssets, req.DiscountRateWacc, req.TerminalGrowthRate, req.ForecastYears);

        return PracticeValuationEngine.ComputeValuation(
            grossRevenue: req.AnnualGrossRevenue,
            recurringRevenue: req.RecurringComplianceRevenue,
            advisoryRevenue: req.AdvisoryAndOneOffRevenue,
            ebitda: req.Ebitda,
            partnerNormalizedComp: req.PartnerNormalizedCompensation,
            netTangibleAssets: req.NetTangibleAssets,
            revenueGrowthRate: req.ProjectedRevenueGrowthRate,
            discountRateWacc: req.DiscountRateWacc,
            terminalGrowthRate: req.TerminalGrowthRate,
            forecastYears: req.ForecastYears,
            revenueMultipleBase: req.RevenueMultipleBase,
            ebitdaMultipleBase: req.EbitdaMultipleBase,
            auditFranchiseStickinessPremiumPct: req.AuditFranchiseStickinessPremiumPct,
            partnerConcentrationDiscountPct: req.PartnerConcentrationDiscountPct,
            recurringRevenuePremiumPct: req.RecurringRevenuePremiumPct,
            method: req.Method
        );
    }

    public async Task<PracticeValuationDto> SaveValuationAsync(SaveValuationRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.ValuationName))
            throw new RequestValidationException("valuationName", "Enter a name for this valuation scenario.");
        ValidateValuationInputs(req.AnnualGrossRevenue, req.RecurringComplianceRevenue, req.AdvisoryAndOneOffRevenue,
            req.PartnerNormalizedCompensation, req.NetTangibleAssets, req.DiscountRateWacc, req.TerminalGrowthRate, req.ForecastYears);

        var result = PracticeValuationEngine.ComputeValuation(
            grossRevenue: req.AnnualGrossRevenue,
            recurringRevenue: req.RecurringComplianceRevenue,
            advisoryRevenue: req.AdvisoryAndOneOffRevenue,
            ebitda: req.Ebitda,
            partnerNormalizedComp: req.PartnerNormalizedCompensation,
            netTangibleAssets: req.NetTangibleAssets,
            revenueGrowthRate: req.ProjectedRevenueGrowthRate,
            discountRateWacc: req.DiscountRateWacc,
            terminalGrowthRate: req.TerminalGrowthRate,
            forecastYears: req.ForecastYears,
            revenueMultipleBase: req.RevenueMultipleBase,
            ebitdaMultipleBase: req.EbitdaMultipleBase,
            auditFranchiseStickinessPremiumPct: req.AuditFranchiseStickinessPremiumPct,
            partnerConcentrationDiscountPct: req.PartnerConcentrationDiscountPct,
            recurringRevenuePremiumPct: req.RecurringRevenuePremiumPct,
            method: req.Method
        );

        var val = new PracticeValuation
        {
            Id = Guid.NewGuid(),
            FirmId = _tenant.FirmId,
            ValuationName = req.ValuationName,
            ValuationDate = req.ValuationDate,
            Method = req.Method,
            Status = ValuationStatus.Draft,
            AnnualGrossRevenue = req.AnnualGrossRevenue,
            RecurringComplianceRevenue = req.RecurringComplianceRevenue,
            AdvisoryAndOneOffRevenue = req.AdvisoryAndOneOffRevenue,
            Ebitda = req.Ebitda,
            PartnerNormalizedCompensation = req.PartnerNormalizedCompensation,
            NetWorkingCapital = req.NetWorkingCapital,
            NetTangibleAssets = req.NetTangibleAssets,
            ProjectedRevenueGrowthRate = req.ProjectedRevenueGrowthRate,
            DiscountRateWacc = req.DiscountRateWacc,
            TerminalGrowthRate = req.TerminalGrowthRate,
            ForecastYears = req.ForecastYears,
            RevenueMultipleBase = req.RevenueMultipleBase,
            EbitdaMultipleBase = req.EbitdaMultipleBase,
            AuditFranchiseStickinessPremiumPct = req.AuditFranchiseStickinessPremiumPct,
            PartnerConcentrationDiscountPct = req.PartnerConcentrationDiscountPct,
            RecurringRevenuePremiumPct = req.RecurringRevenuePremiumPct,
            DcfEnterpriseValue = result.DcfEnterpriseValue,
            MultipleEnterpriseValue = result.MultipleEnterpriseValue,
            BlendedFirmFairMarketValue = result.BlendedFirmFairMarketValue,
            FirmGoodwillValue = result.FirmGoodwillValue,
            ValuePerEquityPoint = result.ValuePerEquityPoint,
            ValuationSummaryJson = JsonSerializer.Serialize(result),
            PreparedByUserId = _tenant.UserId,
            PreparedByName = await CurrentUserNameAsync(ct),
            Notes = req.Notes
        };

        _db.PracticeValuations.Add(val);
        await _db.SaveChangesAsync(ct);

        return ToValuationDto(val, result.ProjectedCashFlows);
    }

    public async Task<List<PracticeValuationDto>> GetValuationsAsync(CancellationToken ct = default)
    {
        var list = await _db.PracticeValuations
            .OrderByDescending(x => x.ValuationDate)
            .ToListAsync(ct);

        return list.Select(v =>
        {
            var cashFlows = new List<PracticeValuationEngine.ProjectedCashFlowItem>();
            if (!string.IsNullOrEmpty(v.ValuationSummaryJson))
            {
                try
                {
                    var res = JsonSerializer.Deserialize<PracticeValuationEngine.ValuationResult>(v.ValuationSummaryJson);
                    if (res != null) cashFlows = res.ProjectedCashFlows;
                }
                catch { }
            }
            return ToValuationDto(v, cashFlows);
        }).ToList();
    }

    public async Task<PracticeValuationDto?> GetValuationByIdAsync(Guid id, CancellationToken ct = default)
    {
        var v = await _db.PracticeValuations.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v == null) return null;

        var cashFlows = new List<PracticeValuationEngine.ProjectedCashFlowItem>();
        if (!string.IsNullOrEmpty(v.ValuationSummaryJson))
        {
            try
            {
                var res = JsonSerializer.Deserialize<PracticeValuationEngine.ValuationResult>(v.ValuationSummaryJson);
                if (res != null) cashFlows = res.ProjectedCashFlows;
            }
            catch { }
        }
        return ToValuationDto(v, cashFlows);
    }

    public async Task<PracticeValuationDto> ApproveValuationAsync(Guid id, CancellationToken ct = default)
    {
        var v = await _db.PracticeValuations.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new KeyNotFoundException("Valuation not found");

        v.Status = ValuationStatus.ApprovedByPartners;
        v.ApprovedByUserId = _tenant.UserId;
        v.ApprovedByName = await CurrentUserNameAsync(ct);
        v.ApprovedAt = DateTimeOffset.UtcNow;
        v.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        var cashFlows = new List<PracticeValuationEngine.ProjectedCashFlowItem>();
        if (!string.IsNullOrEmpty(v.ValuationSummaryJson))
        {
            try
            {
                var res = JsonSerializer.Deserialize<PracticeValuationEngine.ValuationResult>(v.ValuationSummaryJson);
                if (res != null) cashFlows = res.ProjectedCashFlows;
            }
            catch { }
        }
        return ToValuationDto(v, cashFlows);
    }

    public async Task<List<PartnerEquityDto>> GetPartnerEquitiesAsync(CancellationToken ct = default)
    {
        var list = await _db.PartnerEquities
            .OrderByDescending(x => x.EquityPercentage)
            .ToListAsync(ct);

        return list.Select(e => new PartnerEquityDto(
            Id: e.Id,
            UserId: e.UserId,
            PartnerName: e.PartnerName,
            PartnerEmail: e.PartnerEmail,
            PartnerMembershipNo: e.PartnerMembershipNo,
            EquityPercentage: e.EquityPercentage,
            CapitalAccountBalance: e.CapitalAccountBalance,
            JoiningDate: e.JoiningDate,
            TargetRetirementDate: e.TargetRetirementDate,
            VestingStatus: e.VestingStatus,
            VestedPercentage: e.VestedPercentage,
            AnnualDrawShare: e.AnnualDrawShare,
            Role: e.Role,
            IsActive: e.IsActive,
            CreatedAt: e.CreatedAt
        )).ToList();
    }

    public async Task<PartnerEquityDto> SavePartnerEquityAsync(SavePartnerEquityRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.PartnerName))
            throw new RequestValidationException("partnerName", "Enter the partner's name.");
        if (req.EquityPercentage <= 0m || req.EquityPercentage > 100m)
            throw new RequestValidationException("equityPercentage", "Equity percentage must be greater than 0 and up to 100%.");
        if (req.VestedPercentage < 0m || req.VestedPercentage > 100m)
            throw new RequestValidationException("vestedPercentage", "Vested percentage must be between 0% and 100%.");
        if (req.CapitalAccountBalance < 0m || req.AnnualDrawShare < 0m)
            throw new RequestValidationException("capitalAccountBalance", "Capital account and annual draw cannot be negative.");
        if (req.UserId.HasValue && req.UserId.Value != Guid.Empty)
        {
            var userExists = await _db.Users.AsNoTracking().AnyAsync(u => u.FirmId == _tenant.FirmId && u.Id == req.UserId.Value, ct);
            if (!userExists) throw new KeyNotFoundException("Selected user was not found in this firm.");
        }

        PartnerEquity entity;
        if (req.Id.HasValue && req.Id.Value != Guid.Empty)
        {
            entity = await _db.PartnerEquities.FirstOrDefaultAsync(x => x.Id == req.Id.Value, ct)
                ?? throw new KeyNotFoundException("Partner equity entry not found");
        }
        else
        {
            entity = new PartnerEquity
            {
                Id = Guid.NewGuid(),
                FirmId = _tenant.FirmId
            };
            _db.PartnerEquities.Add(entity);
        }

        entity.UserId = req.UserId;
        entity.PartnerName = req.PartnerName;
        entity.PartnerEmail = req.PartnerEmail;
        entity.PartnerMembershipNo = req.PartnerMembershipNo;
        entity.EquityPercentage = req.EquityPercentage;
        entity.CapitalAccountBalance = req.CapitalAccountBalance;
        entity.JoiningDate = req.JoiningDate;
        entity.TargetRetirementDate = req.TargetRetirementDate;
        entity.VestingStatus = req.VestingStatus;
        entity.VestedPercentage = req.VestedPercentage;
        entity.AnnualDrawShare = req.AnnualDrawShare;
        entity.Role = req.Role;
        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        return new PartnerEquityDto(
            Id: entity.Id,
            UserId: entity.UserId,
            PartnerName: entity.PartnerName,
            PartnerEmail: entity.PartnerEmail,
            PartnerMembershipNo: entity.PartnerMembershipNo,
            EquityPercentage: entity.EquityPercentage,
            CapitalAccountBalance: entity.CapitalAccountBalance,
            JoiningDate: entity.JoiningDate,
            TargetRetirementDate: entity.TargetRetirementDate,
            VestingStatus: entity.VestingStatus,
            VestedPercentage: entity.VestedPercentage,
            AnnualDrawShare: entity.AnnualDrawShare,
            Role: entity.Role,
            IsActive: entity.IsActive,
            CreatedAt: entity.CreatedAt
        );
    }

    public async Task<bool> DeletePartnerEquityAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _db.PartnerEquities.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e == null) return false;

        _db.PartnerEquities.Remove(e);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<List<PartnerRetirementPlanDto>> GetRetirementPlansAsync(CancellationToken ct = default)
    {
        var list = await _db.PartnerRetirementPlans
            .OrderByDescending(x => x.RetirementDate)
            .ToListAsync(ct);

        return list.Select(p =>
        {
            var sched = new List<PracticeValuationEngine.AmortizationInstallment>();
            if (!string.IsNullOrEmpty(p.AmortizationScheduleJson))
            {
                try
                {
                    sched = JsonSerializer.Deserialize<List<PracticeValuationEngine.AmortizationInstallment>>(p.AmortizationScheduleJson) ?? new();
                }
                catch { }
            }
            return new PartnerRetirementPlanDto(
                Id: p.Id,
                PartnerEquityId: p.PartnerEquityId,
                PartnerName: p.PartnerName,
                RetirementDate: p.RetirementDate,
                AgreedFirmValuationAtRetirement: p.AgreedFirmValuationAtRetirement,
                PartnerEquityPct: p.PartnerEquityPct,
                GrossEquityValue: p.GrossEquityValue,
                CapitalAccountRefundAmount: p.CapitalAccountRefundAmount,
                GoodwillBuyoutAmount: p.GoodwillBuyoutAmount,
                PayoutPeriodYears: p.PayoutPeriodYears,
                AnnualInterestRatePct: p.AnnualInterestRatePct,
                AnnualInstallmentAmount: p.AnnualInstallmentAmount,
                Status: p.Status,
                AmortizationSchedule: sched,
                PartnershipNotes: p.PartnershipNotes,
                CreatedAt: p.CreatedAt
            );
        }).ToList();
    }

    public async Task<PartnerRetirementPlanDto> CreateRetirementPlanAsync(CreateRetirementPlanRequest req, CancellationToken ct = default)
    {
        if (req.PayoutPeriodYears <= 0 || req.PayoutPeriodYears > 30)
            throw new RequestValidationException("payoutPeriodYears", "Payout period must be between 1 and 30 years.");
        if (req.AgreedFirmValuationAtRetirement < 0m || req.CapitalAccountRefundAmount < 0m)
            throw new RequestValidationException("agreedFirmValuationAtRetirement", "Valuation and capital refund amounts cannot be negative.");
        if (req.AnnualInterestRatePct < 0m || req.AnnualInterestRatePct > 50m)
            throw new RequestValidationException("annualInterestRatePct", "Interest rate must be between 0% and 50%.");

        var equity = await _db.PartnerEquities.FirstOrDefaultAsync(x => x.FirmId == _tenant.FirmId && x.Id == req.PartnerEquityId, ct)
            ?? throw new KeyNotFoundException("Partner equity not found");

        decimal grossEquityValue = Math.Round(req.AgreedFirmValuationAtRetirement * (equity.EquityPercentage / 100m), 2);
        decimal goodwillBuyout = Math.Max(0, grossEquityValue - req.CapitalAccountRefundAmount);
        decimal totalPayout = req.CapitalAccountRefundAmount + goodwillBuyout;

        var amortization = PracticeValuationEngine.ComputeRetirementAmortization(
            totalPayoutAmount: totalPayout,
            payoutYears: req.PayoutPeriodYears,
            annualInterestRatePct: req.AnnualInterestRatePct
        );

        decimal installment = amortization.FirstOrDefault()?.TotalInstallment ?? 0;

        var plan = new PartnerRetirementPlan
        {
            Id = Guid.NewGuid(),
            FirmId = _tenant.FirmId,
            PartnerEquityId = req.PartnerEquityId,
            PartnerName = equity.PartnerName,
            RetirementDate = req.RetirementDate,
            AgreedFirmValuationAtRetirement = req.AgreedFirmValuationAtRetirement,
            PartnerEquityPct = equity.EquityPercentage,
            GrossEquityValue = grossEquityValue,
            CapitalAccountRefundAmount = req.CapitalAccountRefundAmount,
            GoodwillBuyoutAmount = goodwillBuyout,
            PayoutPeriodYears = req.PayoutPeriodYears,
            AnnualInterestRatePct = req.AnnualInterestRatePct,
            AnnualInstallmentAmount = installment,
            Status = RetirementPlanStatus.Draft,
            AmortizationScheduleJson = JsonSerializer.Serialize(amortization),
            PartnershipNotes = req.PartnershipNotes
        };

        _db.PartnerRetirementPlans.Add(plan);
        await _db.SaveChangesAsync(ct);

        return new PartnerRetirementPlanDto(
            Id: plan.Id,
            PartnerEquityId: plan.PartnerEquityId,
            PartnerName: plan.PartnerName,
            RetirementDate: plan.RetirementDate,
            AgreedFirmValuationAtRetirement: plan.AgreedFirmValuationAtRetirement,
            PartnerEquityPct: plan.PartnerEquityPct,
            GrossEquityValue: plan.GrossEquityValue,
            CapitalAccountRefundAmount: plan.CapitalAccountRefundAmount,
            GoodwillBuyoutAmount: plan.GoodwillBuyoutAmount,
            PayoutPeriodYears: plan.PayoutPeriodYears,
            AnnualInterestRatePct: plan.AnnualInterestRatePct,
            AnnualInstallmentAmount: plan.AnnualInstallmentAmount,
            Status: plan.Status,
            AmortizationSchedule: amortization,
            PartnershipNotes: plan.PartnershipNotes,
            CreatedAt: plan.CreatedAt
        );
    }

    public async Task<PartnerRetirementPlanDto> UpdateRetirementPlanStatusAsync(Guid id, RetirementPlanStatus status, CancellationToken ct = default)
    {
        var plan = await _db.PartnerRetirementPlans.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new KeyNotFoundException("Retirement plan not found");

        plan.Status = status;
        plan.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var sched = new List<PracticeValuationEngine.AmortizationInstallment>();
        if (!string.IsNullOrEmpty(plan.AmortizationScheduleJson))
        {
            try
            {
                sched = JsonSerializer.Deserialize<List<PracticeValuationEngine.AmortizationInstallment>>(plan.AmortizationScheduleJson) ?? new();
            }
            catch { }
        }

        return new PartnerRetirementPlanDto(
            Id: plan.Id,
            PartnerEquityId: plan.PartnerEquityId,
            PartnerName: plan.PartnerName,
            RetirementDate: plan.RetirementDate,
            AgreedFirmValuationAtRetirement: plan.AgreedFirmValuationAtRetirement,
            PartnerEquityPct: plan.PartnerEquityPct,
            GrossEquityValue: plan.GrossEquityValue,
            CapitalAccountRefundAmount: plan.CapitalAccountRefundAmount,
            GoodwillBuyoutAmount: plan.GoodwillBuyoutAmount,
            PayoutPeriodYears: plan.PayoutPeriodYears,
            AnnualInterestRatePct: plan.AnnualInterestRatePct,
            AnnualInstallmentAmount: plan.AnnualInstallmentAmount,
            Status: plan.Status,
            AmortizationSchedule: sched,
            PartnershipNotes: plan.PartnershipNotes,
            CreatedAt: plan.CreatedAt
        );
    }

    public async Task<List<ClientSuccessionTransitionDto>> GetClientTransitionsAsync(CancellationToken ct = default)
    {
        var list = await _db.ClientSuccessionTransitions
            .OrderByDescending(x => x.AnnualClientFees)
            .ToListAsync(ct);

        return list.Select(c => new ClientSuccessionTransitionDto(
            Id: c.Id,
            RetiringPartnerId: c.RetiringPartnerId,
            RetiringPartnerName: c.RetiringPartnerName,
            SuccessorPartnerId: c.SuccessorPartnerId,
            SuccessorPartnerName: c.SuccessorPartnerName,
            ClientId: c.ClientId,
            ClientName: c.ClientName,
            AnnualClientFees: c.AnnualClientFees,
            Stage: c.Stage,
            Risk: c.Risk,
            TargetHandoverDate: c.TargetHandoverDate,
            HandoverNotes: c.HandoverNotes,
            CreatedAt: c.CreatedAt
        )).ToList();
    }

    public async Task<ClientSuccessionTransitionDto> SaveClientTransitionAsync(SaveClientTransitionRequest req, CancellationToken ct = default)
    {
        if (req.AnnualClientFees < 0m)
            throw new RequestValidationException("annualClientFees", "Annual client fee cannot be negative.");
        if (req.RetiringPartnerId == req.SuccessorPartnerId)
            throw new RequestValidationException("successorPartnerId", "Choose a different successor partner from the retiring partner.");

        var client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(x => x.FirmId == _tenant.FirmId && x.Id == req.ClientId, ct)
            ?? throw new KeyNotFoundException("Client not found");

        var retiringUser = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.FirmId == _tenant.FirmId && x.Id == req.RetiringPartnerId, ct)
            ?? throw new KeyNotFoundException("Retiring partner not found in this firm.");
        var successorUser = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.FirmId == _tenant.FirmId && x.Id == req.SuccessorPartnerId, ct)
            ?? throw new KeyNotFoundException("Successor partner not found in this firm.");

        ClientSuccessionTransition entity;
        if (req.Id.HasValue && req.Id.Value != Guid.Empty)
        {
            entity = await _db.ClientSuccessionTransitions.FirstOrDefaultAsync(x => x.FirmId == _tenant.FirmId && x.Id == req.Id.Value, ct)
                ?? throw new KeyNotFoundException("Transition record not found");
        }
        else
        {
            entity = new ClientSuccessionTransition
            {
                Id = Guid.NewGuid(),
                FirmId = _tenant.FirmId
            };
            _db.ClientSuccessionTransitions.Add(entity);
        }

        entity.RetiringPartnerId = req.RetiringPartnerId;
        entity.RetiringPartnerName = retiringUser.Name;
        entity.SuccessorPartnerId = req.SuccessorPartnerId;
        entity.SuccessorPartnerName = successorUser.Name;
        entity.ClientId = req.ClientId;
        entity.ClientName = client.Name;
        entity.AnnualClientFees = req.AnnualClientFees;
        entity.Stage = req.Stage;
        entity.Risk = req.Risk;
        entity.TargetHandoverDate = req.TargetHandoverDate;
        entity.HandoverNotes = req.HandoverNotes;
        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        return new ClientSuccessionTransitionDto(
            Id: entity.Id,
            RetiringPartnerId: entity.RetiringPartnerId,
            RetiringPartnerName: entity.RetiringPartnerName,
            SuccessorPartnerId: entity.SuccessorPartnerId,
            SuccessorPartnerName: entity.SuccessorPartnerName,
            ClientId: entity.ClientId,
            ClientName: entity.ClientName,
            AnnualClientFees: entity.AnnualClientFees,
            Stage: entity.Stage,
            Risk: entity.Risk,
            TargetHandoverDate: entity.TargetHandoverDate,
            HandoverNotes: entity.HandoverNotes,
            CreatedAt: entity.CreatedAt
        );
    }

    public async Task<bool> DeleteClientTransitionAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _db.ClientSuccessionTransitions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return false;

        _db.ClientSuccessionTransitions.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<PracticeBenchmarkDto> GenerateBenchmarkAsync(GenerateBenchmarkRequest req, CancellationToken ct = default)
    {
        if (req.BenchmarkYear < 2000 || req.BenchmarkYear > 2100)
            throw new RequestValidationException("benchmarkYear", "Enter a valid four-digit benchmark year.");

        var tele = await GetFirmTelemetryAsync(ct);

        decimal actualRevPerPartner = req.OverrideActualRevenuePerPartner ??
            (tele.ActivePartnersCount > 0 ? Math.Round(tele.AnnualGrossBillings / tele.ActivePartnersCount, 2) : 0m);
        decimal actualRevPerEmployee = tele.ActiveStaffCount > 0 ? Math.Round(tele.AnnualGrossBillings / tele.ActiveStaffCount, 2) : 0m;
        decimal actualRealization = req.OverrideActualRealizationRate ?? tele.EstimatedRealizationRate;
        decimal actualDso = req.OverrideActualDsoDays ?? tele.EstimatedDsoDays;
        decimal actualLeverage = req.OverrideActualStaffLeverage ?? tele.StaffLeverageRatio;
        decimal actualMargin = req.OverrideActualEbitdaMargin ?? 0m;
        decimal unbilledWip = await _db.TimeEntries.AsNoTracking()
            .Where(t => t.FirmId == _tenant.FirmId && t.Billable && !t.IsBilled)
            .SumAsync(t => (decimal?)(t.Hours * t.HourlyRate), ct) ?? 0m;
        decimal wipDays = tele.AnnualGrossBillings > 0 && unbilledWip > 0
            ? Math.Round((unbilledWip / tele.AnnualGrossBillings) * 365m, 1)
            : 0m;
        decimal actualWipLockup = actualDso + wipDays;

        // ICAI Norms by Tier
        (decimal bRevPartner, decimal bRevEmp, decimal bReal, decimal bDso, decimal bLev, decimal bLockup, decimal bMargin) = req.FirmTier switch
        {
            FirmTierBenchmark.Tier1MetroBig10 => (25000000m, 1800000m, 88.0m, 45.0m, 8.0m, 65.0m, 32.0m),
            FirmTierBenchmark.Tier3BoutiqueSmall => (5500000m, 800000m, 80.0m, 75.0m, 3.0m, 95.0m, 24.0m),
            _ => (12000000m, 1200000m, 84.0m, 60.0m, 5.0m, 80.0m, 28.0m) // Tier 2 Mid-Sized
        };

        var (score, grade) = PracticeValuationEngine.ComputePracticeHealthScore(
            actualRevPerPartner: actualRevPerPartner,
            benchmarkRevPerPartner: bRevPartner,
            actualRealizationRate: actualRealization,
            benchmarkRealizationRate: bReal,
            actualDsoDays: actualDso,
            benchmarkDsoDays: bDso,
            actualLeverage: actualLeverage,
            benchmarkLeverage: bLev,
            actualMargin: actualMargin,
            benchmarkMargin: bMargin
        );

        var insights = new List<string>();
        if (actualDso > bDso)
        {
            insights.Add($"Debtor collection period ({actualDso:F0} days) exceeds peer benchmark of {bDso:F0} days. Automate WhatsApp payment notifications.");
        }
        else
        {
            insights.Add($"Debtor collection velocity ({actualDso:F0} days) outperforms peer benchmark of {bDso:F0} days.");
        }

        if (actualRevPerPartner >= bRevPartner)
        {
            insights.Add($"Partner revenue productivity (₹{actualRevPerPartner / 100000m:F1}L/partner) is in the top quartile for {req.FirmTier}.");
        }
        else
        {
            insights.Add($"Partner revenue productivity (₹{actualRevPerPartner / 100000m:F1}L) is below peer benchmark (₹{bRevPartner / 100000m:F1}L). Focus on high-value advisory retainer expansion.");
        }

        if (actualLeverage < bLev)
        {
            insights.Add($"Staff leverage ({actualLeverage:F1}x) is below peer standard ({bLev:F1}x). Delegating routine audit checklists will free partner hours.");
        }

        var bm = new PracticeBenchmark
        {
            Id = Guid.NewGuid(),
            FirmId = _tenant.FirmId,
            BenchmarkYear = req.BenchmarkYear,
            FirmTier = req.FirmTier,
            ActualRevenuePerPartner = actualRevPerPartner,
            ActualRevenuePerEmployee = actualRevPerEmployee,
            ActualRealizationRate = actualRealization,
            ActualDsoDays = actualDso,
            ActualStaffLeverageRatio = actualLeverage,
            ActualWipLockupDays = actualWipLockup,
            ActualEbitdaMarginPct = actualMargin,
            BenchmarkRevenuePerPartner = bRevPartner,
            BenchmarkRevenuePerEmployee = bRevEmp,
            BenchmarkRealizationRate = bReal,
            BenchmarkDsoDays = bDso,
            BenchmarkStaffLeverageRatio = bLev,
            BenchmarkWipLockupDays = bLockup,
            BenchmarkEbitdaMarginPct = bMargin,
            OverallHealthScore = score,
            HealthGrade = grade,
            HealthInsightsJson = JsonSerializer.Serialize(insights)
        };

        _db.PracticeBenchmarks.Add(bm);
        await _db.SaveChangesAsync(ct);

        return new PracticeBenchmarkDto(
            Id: bm.Id,
            BenchmarkYear: bm.BenchmarkYear,
            FirmTier: bm.FirmTier,
            ActualRevenuePerPartner: bm.ActualRevenuePerPartner,
            ActualRevenuePerEmployee: bm.ActualRevenuePerEmployee,
            ActualRealizationRate: bm.ActualRealizationRate,
            ActualDsoDays: bm.ActualDsoDays,
            ActualStaffLeverageRatio: bm.ActualStaffLeverageRatio,
            ActualWipLockupDays: bm.ActualWipLockupDays,
            ActualEbitdaMarginPct: bm.ActualEbitdaMarginPct,
            BenchmarkRevenuePerPartner: bm.BenchmarkRevenuePerPartner,
            BenchmarkRevenuePerEmployee: bm.BenchmarkRevenuePerEmployee,
            BenchmarkRealizationRate: bm.BenchmarkRealizationRate,
            BenchmarkDsoDays: bm.BenchmarkDsoDays,
            BenchmarkStaffLeverageRatio: bm.BenchmarkStaffLeverageRatio,
            BenchmarkWipLockupDays: bm.BenchmarkWipLockupDays,
            BenchmarkEbitdaMarginPct: bm.BenchmarkEbitdaMarginPct,
            OverallHealthScore: bm.OverallHealthScore,
            HealthGrade: bm.HealthGrade,
            InsightsChecklist: insights,
            CreatedAt: bm.CreatedAt
        );
    }

    public async Task<List<PracticeBenchmarkDto>> GetBenchmarksAsync(CancellationToken ct = default)
    {
        var list = await _db.PracticeBenchmarks
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

        return list.Select(bm =>
        {
            var insights = new List<string>();
            if (!string.IsNullOrEmpty(bm.HealthInsightsJson))
            {
                try
                {
                    insights = JsonSerializer.Deserialize<List<string>>(bm.HealthInsightsJson) ?? new();
                }
                catch { }
            }
            return new PracticeBenchmarkDto(
                Id: bm.Id,
                BenchmarkYear: bm.BenchmarkYear,
                FirmTier: bm.FirmTier,
                ActualRevenuePerPartner: bm.ActualRevenuePerPartner,
                ActualRevenuePerEmployee: bm.ActualRevenuePerEmployee,
                ActualRealizationRate: bm.ActualRealizationRate,
                ActualDsoDays: bm.ActualDsoDays,
                ActualStaffLeverageRatio: bm.ActualStaffLeverageRatio,
                ActualWipLockupDays: bm.ActualWipLockupDays,
                ActualEbitdaMarginPct: bm.ActualEbitdaMarginPct,
                BenchmarkRevenuePerPartner: bm.BenchmarkRevenuePerPartner,
                BenchmarkRevenuePerEmployee: bm.BenchmarkRevenuePerEmployee,
                BenchmarkRealizationRate: bm.BenchmarkRealizationRate,
                BenchmarkDsoDays: bm.BenchmarkDsoDays,
                BenchmarkStaffLeverageRatio: bm.BenchmarkStaffLeverageRatio,
                BenchmarkWipLockupDays: bm.BenchmarkWipLockupDays,
                BenchmarkEbitdaMarginPct: bm.BenchmarkEbitdaMarginPct,
                OverallHealthScore: bm.OverallHealthScore,
                HealthGrade: bm.HealthGrade,
                InsightsChecklist: insights,
                CreatedAt: bm.CreatedAt
            );
        }).ToList();
    }

    private static void ValidateValuationInputs(
        decimal grossRevenue,
        decimal recurringRevenue,
        decimal advisoryRevenue,
        decimal partnerComp,
        decimal netTangibleAssets,
        decimal wacc,
        decimal terminalGrowth,
        int forecastYears)
    {
        if (grossRevenue < 0m || recurringRevenue < 0m || advisoryRevenue < 0m || partnerComp < 0m || netTangibleAssets < 0m)
            throw new RequestValidationException("annualGrossRevenue", "Revenue, compensation, and asset figures cannot be negative.");
        if (forecastYears is < 1 or > 30)
            throw new RequestValidationException("forecastYears", "Forecast period must be between 1 and 30 years.");
        if (wacc <= 0m)
            throw new RequestValidationException("discountRateWacc", "Discount rate (WACC) must be positive.");
        if (terminalGrowth < 0m)
            throw new RequestValidationException("terminalGrowthRate", "Terminal growth rate cannot be negative.");
    }

    private Task<string?> CurrentUserNameAsync(CancellationToken ct) =>
        _db.Users.AsNoTracking()
            .Where(u => u.Id == _tenant.UserId)
            .Select(u => (string?)u.Name)
            .FirstOrDefaultAsync(ct);

    private static PracticeValuationDto ToValuationDto(PracticeValuation v, List<PracticeValuationEngine.ProjectedCashFlowItem> cashFlows)
    {
        return new PracticeValuationDto(
            Id: v.Id,
            ValuationName: v.ValuationName,
            ValuationDate: v.ValuationDate,
            Method: v.Method,
            Status: v.Status,
            AnnualGrossRevenue: v.AnnualGrossRevenue,
            RecurringComplianceRevenue: v.RecurringComplianceRevenue,
            AdvisoryAndOneOffRevenue: v.AdvisoryAndOneOffRevenue,
            Ebitda: v.Ebitda,
            PartnerNormalizedCompensation: v.PartnerNormalizedCompensation,
            NetWorkingCapital: v.NetWorkingCapital,
            NetTangibleAssets: v.NetTangibleAssets,
            ProjectedRevenueGrowthRate: v.ProjectedRevenueGrowthRate,
            DiscountRateWacc: v.DiscountRateWacc,
            TerminalGrowthRate: v.TerminalGrowthRate,
            ForecastYears: v.ForecastYears,
            RevenueMultipleBase: v.RevenueMultipleBase,
            EbitdaMultipleBase: v.EbitdaMultipleBase,
            AuditFranchiseStickinessPremiumPct: v.AuditFranchiseStickinessPremiumPct,
            PartnerConcentrationDiscountPct: v.PartnerConcentrationDiscountPct,
            RecurringRevenuePremiumPct: v.RecurringRevenuePremiumPct,
            DcfEnterpriseValue: v.DcfEnterpriseValue,
            MultipleEnterpriseValue: v.MultipleEnterpriseValue,
            BlendedFirmFairMarketValue: v.BlendedFirmFairMarketValue,
            FirmGoodwillValue: v.FirmGoodwillValue,
            ValuePerEquityPoint: v.ValuePerEquityPoint,
            ProjectedCashFlows: cashFlows,
            PreparedByName: v.PreparedByName,
            ApprovedByName: v.ApprovedByName,
            ApprovedAt: v.ApprovedAt,
            Notes: v.Notes,
            CreatedAt: v.CreatedAt
        );
    }
}
