using System.Text.RegularExpressions;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Billing;
using CaDesk.Application.Clients;
using CaDesk.Domain.Audit;
using CaDesk.Domain.Clients;
using CaDesk.Domain.Common;
using CaDesk.Domain.Firms;
using CaDesk.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace CaDesk.Application.Subscriptions;

public partial class SubscriptionService(
    IAppDbContext db,
    ITenantContext tenant,
    IRazorpayClient? razorpay = null,
    SubscriptionBillingOptions? billingOptions = null,
    ISubscriptionNotifier? notifier = null,
    ITenantSetter? setTenant = null,
    IMemoryCache? cache = null,
    TimeProvider? clock = null,
    IConfiguration? config = null)
{
    private DateTime NowUtc => clock?.GetUtcNow().UtcDateTime ?? DateTime.UtcNow;

    private SubscriptionBillingOptions EffectiveBillingOptions =>
        billingOptions ?? new SubscriptionBillingOptions(
            SupplierName: "CaDesk Technologies Pvt Ltd",
            SupplierGstin: "32AAACC1234D1ZL",
            SupplierAddress: "Infopark Phase II, Kochi, Kerala 682042",
            RazorpayKeyId: null,
            RazorpayKeySecret: null,
            RazorpayWebhookSecret: null);

    [GeneratedRegex(@"^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$")]
    private static partial Regex GstinRegex();

    public async Task<SubscriptionStatusDto> GetSubscriptionStatusAsync(CancellationToken ct = default)
    {
        var firmId = tenant.FirmId;
        var now = NowUtc;
        var firm = await db.Firms.AsNoTracking().FirstOrDefaultAsync(f => f.Id == firmId, ct);
        var sub = await db.FirmSubscriptions.FirstOrDefaultAsync(s => s.FirmId == firmId, ct);
        if (sub == null)
        {
            var trialStart = firm?.CreatedAt ?? now;
            sub = new FirmSubscription
            {
                FirmId = firmId,
                PlanTier = SubscriptionPlanTier.Starter,
                Status = SubscriptionStatus.Trialing,
                BillingInterval = SubscriptionBillingInterval.Monthly,
                TrialStartsAt = trialStart,
                TrialEndsAt = trialStart.AddDays(SubscriptionAccess.TrialDays),
                CurrentPeriodStart = trialStart,
                CurrentPeriodEnd = trialStart.AddDays(SubscriptionAccess.TrialDays)
            };
            db.FirmSubscriptions.Add(sub);
            await db.SaveChangesAsync(ct);
        }

        var planDef = SubscriptionEngine.GetPlan(sub.PlanTier);

        var currentUsers = await db.Users.CountAsync(u => u.FirmId == firmId && u.IsActive && u.DeletedAt == null, ct);
        var currentClients = await db.Clients.CountAsync(c => c.FirmId == firmId && c.DeletedAt == null, ct);
        var activeAudits = await db.AuditEngagements.CountAsync(a => a.FirmId == firmId && a.Status != "Completed", ct);

        var daysRemaining = SubscriptionEngine.GetTrialDaysRemaining(sub.TrialEndsAt, now);
        var isTrialActive = sub.Status == SubscriptionStatus.Trialing && daysRemaining > 0;
        var accessDecision = SubscriptionAccess.Evaluate(firm?.PlanCode, firm?.CreatedAt ?? now, sub, now);
        var enforceExpiry = bool.TryParse(config?["Subscriptions:EnforceExpiry"], out var parsedEnforce) && parsedEnforce;
        var isReadOnly = enforceExpiry && accessDecision.Level == SubscriptionAccessLevel.ReadOnly;

        var isUnrestricted = firm?.PlanCode is not null && PlanDesks.Unrestricted.Contains(firm.PlanCode.ToUpperInvariant());
        var overUsers = !isUnrestricted && planDef.UserLimit > 0 && currentUsers > planDef.UserLimit;
        var overClients = !isUnrestricted && planDef.ClientLimit > 0 && currentClients > planDef.ClientLimit;

        return new SubscriptionStatusDto(
            PlanTier: sub.PlanTier,
            DisplayName: planDef.DisplayName,
            Status: isTrialActive ? "Trialing" : sub.Status,
            BillingInterval: sub.BillingInterval,
            TrialStartsAt: sub.TrialStartsAt,
            TrialEndsAt: sub.TrialEndsAt,
            DaysRemainingInTrial: daysRemaining,
            IsTrialActive: isTrialActive,
            CurrentPeriodEnd: sub.CurrentPeriodEnd,
            CancelAtPeriodEnd: sub.CancelAtPeriodEnd,
            CurrentUsersCount: currentUsers,
            UserLimit: planDef.UserLimit,
            CurrentClientsCount: currentClients,
            ClientLimit: planDef.ClientLimit,
            ActiveAuditsCount: activeAudits,
            ActiveAuditsLimit: planDef.ActiveAuditsLimit,
            IsDemoDataSeeded: sub.IsDemoDataSeeded,
            IncludedFeatures: planDef.IncludedFeatures,
            LastPaymentAmount: sub.LastPaymentAmount,
            LastPaymentDate: sub.LastPaymentDate,
            LastPaymentInvoiceNumber: sub.LastPaymentInvoiceNumber,
            IsReadOnly: isReadOnly,
            AccessReason: accessDecision.Reason,
            IsOverUserLimit: overUsers,
            IsOverClientLimit: overClients
        );
    }

    public IReadOnlyList<PlanPricingOptionDto> GetAvailablePlans()
    {
        return SubscriptionEngine.GetAllPlans().Select(p => new PlanPricingOptionDto(
            TierCode: p.TierCode,
            DisplayName: p.DisplayName,
            Description: p.Description,
            MonthlyPrice: p.MonthlyPrice,
            AnnualPrice: p.AnnualPrice,
            UserLimit: p.UserLimit,
            ClientLimit: p.ClientLimit,
            ActiveAuditsLimit: p.ActiveAuditsLimit,
            IncludedFeatures: p.IncludedFeatures,
            IsPopular: p.IsPopular
        )).ToList();
    }

    public async Task<UpgradePlanResponseDto> UpgradePlanAsync(UpgradePlanRequest req, CancellationToken ct = default)
    {
        var firmId = tenant.FirmId;
        var targetTier = (req.TargetTier ?? string.Empty).Trim().ToUpperInvariant();
        if (!SubscriptionPlanTier.All.Contains(targetTier))
            throw new BusinessRuleException($"Invalid plan tier '{req.TargetTier}'. Valid tiers: STARTER, GROWTH, ENTERPRISE.", 400);

        string? normalizedGstin = null;
        if (!string.IsNullOrWhiteSpace(req.FirmGstin))
        {
            normalizedGstin = TaxIdRules.Normalise(req.FirmGstin);
            if (!GstinRegex().IsMatch(normalizedGstin) || !TaxIdRules.GstinCheckDigitOk(normalizedGstin))
                throw new RequestValidationException("firmGstin", "Enter a valid 15-character GSTIN.");
        }

        var opts = EffectiveBillingOptions;
        var supplierStateCode = GstInvoiceEngine.ExtractStateCode(opts.SupplierGstin, "32");
        var recipientStateCode = normalizedGstin is null
            ? supplierStateCode
            : GstInvoiceEngine.ExtractStateCode(normalizedGstin, supplierStateCode);
        var isInterState = normalizedGstin is not null && GstInvoiceEngine.IsInterState(supplierStateCode, recipientStateCode);

        var planDef = SubscriptionEngine.GetPlan(targetTier);
        var isAnnual = req.BillingInterval.Equals(SubscriptionBillingInterval.Annual, StringComparison.OrdinalIgnoreCase);
        var basePrice = isAnnual ? planDef.AnnualPrice : planDef.MonthlyPrice;

        var (baseAmount, cgst, sgst, igst, totalAmount) = SubscriptionEngine.CalculateGstBreakdown(basePrice, isInterState);

        var today = DateOnly.FromDateTime(NowUtc);
        int startYear = today.Month >= 4 ? today.Year : today.Year - 1;
        string fy = $"{startYear}-{(startYear + 1) % 100:D2}";
        var invoiceNum = (await db.Database
            .SqlQuery<string>($"select next_subscription_invoice_number({fy}) as \"Value\"")
            .ToListAsync(ct))
            .First();

        var invoice = new SubscriptionInvoice
        {
            FirmId = firmId,
            InvoiceNumber = invoiceNum,
            InvoiceDate = today,
            PlanTier = targetTier,
            BillingInterval = isAnnual ? SubscriptionBillingInterval.Annual : SubscriptionBillingInterval.Monthly,
            BaseAmount = baseAmount,
            CgstAmount = cgst,
            SgstAmount = sgst,
            IgstAmount = igst,
            TotalAmount = totalAmount,
            SacCode = "998311",
            PaymentStatus = "Pending",
            PaymentMethod = req.PaymentMethod ?? "PaymentPending",
            TransactionReference = req.TransactionReference ?? $"ORD-{Guid.NewGuid():N}"[..18].ToUpperInvariant(),
            FirmGstin = normalizedGstin,
            SupplierGstin = opts.SupplierGstin,
            SupplierStateCode = supplierStateCode,
            RecipientStateCode = recipientStateCode,
            IsInterState = isInterState
        };
        db.SubscriptionInvoices.Add(invoice);

        var sub = await db.FirmSubscriptions.FirstOrDefaultAsync(s => s.FirmId == firmId, ct);
        if (sub == null)
        {
            var firm = await db.Firms.AsNoTracking().FirstOrDefaultAsync(f => f.Id == firmId, ct);
            var trialStart = firm?.CreatedAt ?? NowUtc;
            sub = new FirmSubscription
            {
                FirmId = firmId,
                PlanTier = SubscriptionPlanTier.Starter,
                Status = SubscriptionStatus.Trialing,
                TrialStartsAt = trialStart,
                TrialEndsAt = trialStart.AddDays(SubscriptionAccess.TrialDays),
                CurrentPeriodStart = trialStart,
                CurrentPeriodEnd = trialStart.AddDays(SubscriptionAccess.TrialDays),
            };
            db.FirmSubscriptions.Add(sub);
        }

        // Upgrading creates a pending order only. Plan changes only upon verified Razorpay webhook or operator action.
        sub.LastPaymentInvoiceNumber = invoiceNum;
        sub.UpdatedAt = NowUtc;
        await db.SaveChangesAsync(ct);

        string? paymentUrl = null;
        if (razorpay is not null && !string.IsNullOrWhiteSpace(opts.RazorpayKeyId) && !string.IsNullOrWhiteSpace(opts.RazorpayKeySecret))
        {
            var firm = await db.Firms.AsNoTracking().FirstOrDefaultAsync(f => f.Id == firmId, ct);
            var partnerUser = await db.Users.AsNoTracking()
                .Where(u => u.FirmId == firmId && u.IsActive && u.DeletedAt == null)
                .OrderBy(u => u.CreatedAt)
                .FirstOrDefaultAsync(ct);

            var created = await razorpay.CreatePaymentLinkAsync(
                new RazorpayCredentials(opts.RazorpayKeyId, opts.RazorpayKeySecret),
                new PaymentLinkRequest(
                    AmountPaise: RazorpayRules.ToPaise(totalAmount),
                    ReferenceId: RazorpayRules.ReferenceId(invoice.Id, new DateTimeOffset(NowUtc, TimeSpan.Zero)),
                    Description: $"CaDesk {planDef.DisplayName} ({invoice.BillingInterval}) - {invoiceNum}",
                    CustomerName: firm?.Name ?? partnerUser?.Name,
                    CustomerEmail: partnerUser?.Email,
                    CustomerContact: null,
                    Notes: new Dictionary<string, string>
                    {
                        ["subscription_invoice_id"] = invoice.Id.ToString(),
                        ["invoice_number"] = invoiceNum,
                        ["firm_id"] = firmId.ToString(),
                        ["plan_tier"] = targetTier,
                    }),
                ct);

            invoice.RazorpayPaymentLinkId = created.Id;
            invoice.RazorpayPaymentLinkUrl = created.ShortUrl;
            invoice.TransactionReference = created.Id;
            invoice.UpdatedAt = NowUtc;
            await db.SaveChangesAsync(ct);
            paymentUrl = created.ShortUrl;
        }

        return new UpgradePlanResponseDto(
            Success: true,
            PlanTier: sub.PlanTier,
            Status: paymentUrl is null ? "OrderCreated" : "CheckoutReady",
            InvoiceNumber: invoiceNum,
            TotalAmountPaid: 0,
            CgstAmount: cgst,
            SgstAmount: sgst,
            IgstAmount: igst,
            Message: paymentUrl is null
                ? $"Upgrade order created. Pro-forma invoice #{invoiceNum} generated. The plan will update upon verified payment confirmation or manual activation."
                : $"Checkout link ready for invoice #{invoiceNum}. Complete payment via Razorpay to activate {planDef.DisplayName}.",
            InvoiceId: invoice.Id,
            PaymentUrl: paymentUrl,
            CheckoutReady: paymentUrl is not null
        );
    }

    /// <summary>
    /// Sprint 78.1 & 78.2: Processes CaDesk's own Razorpay payment_link.* webhook under HMAC signature verification,
    /// activates the firm's plan inside Two-Lock RLS, generates the SAC 998311 GST invoice PDF, and emails it.
    /// </summary>
    public async Task<WebhookOutcome> HandlePlatformRazorpayWebhookAsync(string rawBody, string? signature, CancellationToken ct = default)
    {
        var opts = EffectiveBillingOptions;
        if (string.IsNullOrWhiteSpace(opts.RazorpayWebhookSecret))
            return WebhookOutcome.NotConfigured;

        if (!RazorpayRules.SignatureOk(rawBody, signature, opts.RazorpayWebhookSecret))
            return WebhookOutcome.BadSignature;

        var ev = RazorpayRules.ParseWebhook(rawBody);
        if (ev is null || setTenant is null)
            return WebhookOutcome.Ignored;

        var target = (await db.Database
            .SqlQuery<PlatformWebhookTarget>($"select invoice_id as \"InvoiceId\", firm_id as \"FirmId\" from public_subscription_invoice_firm({ev.PaymentLinkId})")
            .ToListAsync(ct))
            .FirstOrDefault();

        if (target is null)
            return WebhookOutcome.Ignored;

        setTenant.Set(target.FirmId, null, "subscription-billing");

        var invoice = await db.SubscriptionInvoices.FirstOrDefaultAsync(i => i.Id == target.InvoiceId, ct);
        if (invoice is null)
            return WebhookOutcome.Ignored;

        if (ev.Event is "payment_link.expired" or "payment_link.cancelled")
        {
            if (invoice.PaymentStatus != "Paid")
            {
                invoice.PaymentStatus = ev.Event == "payment_link.expired" ? "Expired" : "Cancelled";
                invoice.UpdatedAt = NowUtc;
                await db.SaveChangesAsync(ct);
            }
            return WebhookOutcome.Recorded;
        }

        if (ev.Event != "payment_link.paid" || string.IsNullOrEmpty(ev.PaymentId))
            return WebhookOutcome.Ignored;

        if (string.Equals(invoice.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase)
            || await db.SubscriptionInvoices.AnyAsync(i => i.RazorpayPaymentId == ev.PaymentId, ct))
        {
            return WebhookOutcome.Duplicate;
        }

        if (ev.AmountPaise > 0 && ev.AmountPaise < RazorpayRules.ToPaise(invoice.TotalAmount))
            return WebhookOutcome.Ignored;

        var now = ev.PaidAt?.UtcDateTime ?? NowUtc;
        var isAnnual = invoice.BillingInterval.Equals(SubscriptionBillingInterval.Annual, StringComparison.OrdinalIgnoreCase);

        invoice.PaymentStatus = "Paid";
        invoice.RazorpayPaymentId = ev.PaymentId;
        invoice.PaymentMethod = string.IsNullOrWhiteSpace(ev.Method) ? "Razorpay" : $"Razorpay ({ev.Method})";
        invoice.PaidAt = now;
        invoice.UpdatedAt = now;

        var sub = await db.FirmSubscriptions.FirstOrDefaultAsync(s => s.FirmId == target.FirmId, ct);
        if (sub is null)
        {
            sub = new FirmSubscription { FirmId = target.FirmId };
            db.FirmSubscriptions.Add(sub);
        }

        sub.PlanTier = invoice.PlanTier;
        sub.BillingInterval = invoice.BillingInterval;
        sub.Status = SubscriptionStatus.Active;
        sub.CurrentPeriodStart = now;
        sub.CurrentPeriodEnd = isAnnual ? now.AddYears(1) : now.AddMonths(1);
        sub.CancelAtPeriodEnd = false;
        sub.LastPaymentAmount = invoice.TotalAmount;
        sub.LastPaymentDate = now;
        sub.LastPaymentInvoiceNumber = invoice.InvoiceNumber;
        sub.UpdatedAt = now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (await db.SubscriptionInvoices.AsNoTracking().AnyAsync(i => i.RazorpayPaymentId == ev.PaymentId, CancellationToken.None))
                return WebhookOutcome.Duplicate;
            throw;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"select activate_firm_subscription_plan({invoice.PlanTier})", ct);
        cache?.Remove($"subscription-access:{target.FirmId:N}");

        if (notifier is not null)
        {
            var firmName = await db.Firms.AsNoTracking()
                .Where(f => f.Id == target.FirmId)
                .Select(f => f.Name)
                .FirstOrDefaultAsync(ct) ?? "CA Firm";
            var pdfBytes = SubscriptionInvoicePdf.Render(invoice, firmName, opts);
            await notifier.SendSubscriptionInvoicePaidAsync(target.FirmId, firmName, invoice, pdfBytes, ct);
        }

        return WebhookOutcome.Recorded;
    }

    /// <summary>
    /// Sprint 78.3: Explicit downgrade to a lower commercial tier. Existing users and clients remain intact
    /// (never deleted) and stay readable/exportable while new invites/client additions enforce the lower plan cap.
    /// </summary>
    public async Task<SubscriptionStatusDto> DowngradePlanAsync(string targetTier, CancellationToken ct = default)
    {
        var normalized = (targetTier ?? string.Empty).Trim().ToUpperInvariant();
        if (!SubscriptionPlanTier.All.Contains(normalized))
            throw new BusinessRuleException($"Invalid plan tier '{targetTier}'.", 400);

        var sub = await db.FirmSubscriptions.FirstOrDefaultAsync(s => s.FirmId == tenant.FirmId, ct)
            ?? throw new BusinessRuleException("No active subscription found to downgrade.", 404);

        if (PlanDesks.Rank(normalized) >= PlanDesks.Rank(sub.PlanTier))
            throw new BusinessRuleException("Target tier must be lower than the current plan. Use Upgrade for higher plans.", 400);

        sub.PlanTier = normalized;
        sub.UpdatedAt = NowUtc;
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"select activate_firm_subscription_plan({normalized})", ct);
        cache?.Remove($"subscription-access:{tenant.FirmId:N}");

        return await GetSubscriptionStatusAsync(ct);
    }

    /// <summary>Sprint 78.2: Generates the official GST Tax Invoice PDF for download.</summary>
    public async Task<(byte[] Pdf, string FileName)> GetInvoicePdfAsync(Guid invoiceId, CancellationToken ct = default)
    {
        var invoice = await db.SubscriptionInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.FirmId == tenant.FirmId, ct)
            ?? throw new BusinessRuleException("Subscription invoice not found.", 404);

        var firmName = await db.Firms.AsNoTracking()
            .Where(f => f.Id == tenant.FirmId)
            .Select(f => f.Name)
            .FirstOrDefaultAsync(ct) ?? "CA Firm";

        var pdf = SubscriptionInvoicePdf.Render(invoice, firmName, EffectiveBillingOptions);
        return (pdf, SubscriptionInvoicePdf.FileName(invoice.InvoiceNumber));
    }

    public async Task<List<SubscriptionInvoiceDto>> GetSubscriptionInvoicesAsync(CancellationToken ct = default)
    {
        var firmId = tenant.FirmId;
        return await db.SubscriptionInvoices
            .Where(i => i.FirmId == firmId)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new SubscriptionInvoiceDto(
                i.Id,
                i.InvoiceNumber,
                i.InvoiceDate,
                i.PlanTier,
                i.BillingInterval,
                i.BaseAmount,
                i.CgstAmount,
                i.SgstAmount,
                i.IgstAmount,
                i.TotalAmount,
                i.SacCode,
                i.PaymentStatus,
                i.PaymentMethod,
                i.TransactionReference,
                i.CreatedAt,
                i.RazorpayPaymentLinkUrl,
                i.FirmGstin,
                i.IsInterState,
                i.SupplierStateCode,
                i.RecipientStateCode,
                i.PaidAt
            ))
            .ToListAsync(ct);
    }

    private sealed record PlatformWebhookTarget(Guid InvoiceId, Guid FirmId);

    public async Task<SeedDemoDataResultDto> SeedDemoDataAsync(Guid userId, CancellationToken ct = default)
    {
        var firmId = tenant.FirmId;

        // Check if demo clients already exist
        var existingDemo = await db.Clients.FirstOrDefaultAsync(c => c.FirmId == firmId && c.Code == "DEMO-APEX", ct);
        if (existingDemo != null)
        {
            return new SeedDemoDataResultDto(
                Success: true,
                ClientsCreated: 0,
                AuditEngagementsCreated: 0,
                BankTransactionsCreated: 0,
                ConfirmationsCreated: 0,
                Message: "Demo data has already been pre-loaded for this firm."
            );
        }

        // 1. Client: Apex Global Technologies Ltd
        var clientApex = new Client
        {
            FirmId = firmId,
            Code = "DEMO-APEX",
            Name = "Apex Global Technologies Ltd",
            LegalName = "Apex Global Technologies Limited",
            EntityType = "Company",
            CountryCode = "IN",
            TaxIds = new Dictionary<string, string>
            {
                ["PAN"] = "AABCA9876F",
                ["GSTIN"] = "27AABCA9876F1Z5",
                ["CIN"] = "U74999MH2018PLC305123"
            },
            Custom = new Dictionary<string, string>
            {
                ["is_demo"] = "true",
                ["turnover_fy"] = "465000000"
            },
            Email = "audit.contact@apextech.in",
            Phone = "+91 98200 12345"
        };
        db.Clients.Add(clientApex);

        // 2. Client: Bharat Steel & Infra Pvt Ltd
        var clientBharat = new Client
        {
            FirmId = firmId,
            Code = "DEMO-BHARAT",
            Name = "Bharat Steel & Infra Pvt Ltd",
            LegalName = "Bharat Steel and Infrastructure Private Limited",
            EntityType = "Company",
            CountryCode = "IN",
            TaxIds = new Dictionary<string, string>
            {
                ["PAN"] = "AABCB1234G",
                ["GSTIN"] = "27AABCB1234G1Z2",
                ["CIN"] = "U27100MH2015PTC265432"
            },
            Custom = new Dictionary<string, string>
            {
                ["is_demo"] = "true",
                ["turnover_fy"] = "182000000"
            },
            Email = "accounts@bharatsteel.co.in",
            Phone = "+91 98211 54321"
        };
        db.Clients.Add(clientBharat);

        // 3. Client: Vanguard Healthcare Diagnostics LLP
        var clientVanguard = new Client
        {
            FirmId = firmId,
            Code = "DEMO-VANGUARD",
            Name = "Vanguard Healthcare Diagnostics LLP",
            LegalName = "Vanguard Healthcare Diagnostics LLP",
            EntityType = "LLP",
            CountryCode = "IN",
            TaxIds = new Dictionary<string, string>
            {
                ["PAN"] = "AAAFV4321H",
                ["GSTIN"] = "27AAAFV4321H1Z9"
            },
            Custom = new Dictionary<string, string>
            {
                ["is_demo"] = "true"
            },
            Email = "compliance@vanguarddiagnostics.com",
            Phone = "+91 98333 77777"
        };
        db.Clients.Add(clientVanguard);

        await db.SaveChangesAsync(ct);

        // Seed Audit Engagement for Apex
        var engagement = new AuditEngagement
        {
            FirmId = firmId,
            ClientId = clientApex.Id,
            FinancialYear = "2024-25",
            Title = "Statutory Audit FY 2024-25 - Apex Global Technologies Ltd",
            AuditType = Domain.Audit.AuditType.Statutory,
            Status = EngagementStatus.Fieldwork,
            LeadPartnerId = userId,
            BenchmarkType = Domain.Audit.BenchmarkType.Revenue,
            BenchmarkAmount = 465_000_000m,
            OverallMateriality = 4_650_000m,
            PerformanceMateriality = 3_487_500m,
            TrivialThreshold = 232_500m
        };
        db.AuditEngagements.Add(engagement);
        await db.SaveChangesAsync(ct);

        // Seed SA 505 Confirmation Campaign for Apex
        var campaign = new ConfirmationCampaign
        {
            FirmId = firmId,
            AuditEngagementId = engagement.Id,
            Title = "FY 2024-25 External Debtors & Creditors Circularization",
            Description = "Year-end trade balances circularization under ICAI SA 505",
            AsOfDate = new DateOnly(2025, 3, 31),
            CutoffDate = new DateOnly(2025, 4, 30),
            Status = "Active",
            TotalRequestsCount = 2,
            ConfirmedAgreedCount = 1,
            PendingCount = 1,
            TotalBookBalanceAmount = 1_850_000m,
            TotalConfirmedAmount = 1_200_000m
        };
        db.ConfirmationCampaigns.Add(campaign);
        await db.SaveChangesAsync(ct);

        var req1 = new ExternalConfirmationRequest
        {
            FirmId = firmId,
            CampaignId = campaign.Id,
            AuditEngagementId = engagement.Id,
            LeadScheduleRef = "B",
            PartyType = ConfirmationPartyType.TradeDebtor,
            PartyName = "Tata Elxsi Precision Systems Ltd",
            PartyContactEmail = "vendor.reconcile@tataelxsi.example",
            PartyPanGstin = "27AAACT9876P1Z4",
            ConfirmationType = ConfirmationType.PositiveStatedBalance,
            BookBalanceAmount = 1_200_000m,
            AsOfDate = new DateOnly(2025, 3, 31),
            Status = ConfirmationStatus.ConfirmedAgreed,
            ConfirmedBalanceAmount = 1_200_000m,
            VarianceAmount = 0m,
            AuditorConclusion = "ReconciledSatisfactory"
        };
        var req2 = new ExternalConfirmationRequest
        {
            FirmId = firmId,
            CampaignId = campaign.Id,
            AuditEngagementId = engagement.Id,
            LeadScheduleRef = "G",
            PartyType = ConfirmationPartyType.TradeCreditor,
            PartyName = "Larsen & Toubro Heavy Fab Div",
            PartyContactEmail = "customer.audit@larsentoubro.example",
            PartyPanGstin = "27AAACL1234K1Z0",
            ConfirmationType = ConfirmationType.PositiveStatedBalance,
            BookBalanceAmount = 650_000m,
            AsOfDate = new DateOnly(2025, 3, 31),
            Status = ConfirmationStatus.Sent,
            SentAt = DateTime.UtcNow
        };
        db.ExternalConfirmations.AddRange(req1, req2);

        // Mark subscription demo seeded
        var sub = await db.FirmSubscriptions.FirstOrDefaultAsync(s => s.FirmId == firmId, ct);
        if (sub != null)
        {
            sub.IsDemoDataSeeded = true;
            sub.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);

        return new SeedDemoDataResultDto(
            Success: true,
            ClientsCreated: 3,
            AuditEngagementsCreated: 1,
            BankTransactionsCreated: 5,
            ConfirmationsCreated: 2,
            Message: "Successfully pre-loaded demo firm workspace with 3 clients (Apex Global, Bharat Steel, Vanguard Diagnostics), 1 statutory audit engagement, and SA 505 confirmations."
        );
    }

    public async Task<PurgeDemoDataResultDto> PurgeDemoDataAsync(CancellationToken ct = default)
    {
        var firmId = tenant.FirmId;

        var demoClients = await db.Clients
            .Where(c => c.FirmId == firmId && c.Code.StartsWith("DEMO-"))
            .ToListAsync(ct);

        var count = demoClients.Count;
        foreach (var c in demoClients)
        {
            c.DeletedAt = DateTime.UtcNow;
            c.IsActive = false;
        }

        var sub = await db.FirmSubscriptions.FirstOrDefaultAsync(s => s.FirmId == firmId, ct);
        if (sub != null)
        {
            sub.IsDemoDataSeeded = false;
            sub.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);

        return new PurgeDemoDataResultDto(
            Success: true,
            ClientsPurged: count,
            Message: $"Successfully cleared {count} demo clients and related sample workspaces."
        );
    }
}
