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
using Microsoft.Extensions.Logging;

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
    IConfiguration? config = null,
    ILogger<SubscriptionService>? log = null)
{
    private DateTime NowUtc => clock?.GetUtcNow().UtcDateTime ?? DateTime.UtcNow;

    private SubscriptionBillingOptions EffectiveBillingOptions =>
        billingOptions ?? new SubscriptionBillingOptions(
            SupplierName: "",
            SupplierGstin: "",
            SupplierAddress: "",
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
            var initialTier = firm?.PlanCode is { Length: > 0 } code && SubscriptionPlanTier.All.Contains(code.ToUpperInvariant())
                ? code.ToUpperInvariant()
                : SubscriptionPlanTier.Starter;
            var trialStart = firm?.CreatedAt ?? now;
            var trialEnd = firm?.TrialEndsAt ?? trialStart.AddDays(SubscriptionAccess.TrialDays);
            sub = new FirmSubscription
            {
                FirmId = firmId,
                PlanTier = initialTier,
                Status = string.Equals(firm?.Status, "active", StringComparison.OrdinalIgnoreCase)
                    ? SubscriptionStatus.Active
                    : SubscriptionStatus.Trialing,
                BillingInterval = SubscriptionBillingInterval.Monthly,
                TrialStartsAt = trialStart,
                TrialEndsAt = trialEnd,
                CurrentPeriodStart = trialStart,
                CurrentPeriodEnd = trialEnd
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
            IsOverClientLimit: overClients,
            OnlinePayment: razorpay is not null && EffectiveBillingOptions.CanTakePayments,
            PaymentTestMode: EffectiveBillingOptions.IsTestMode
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

    public async Task<UpgradePlanResponseDto> UpgradePlanAsync(UpgradePlanRequest req, CancellationToken ct = default, string? returnBaseUrl = null)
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

        var interval = isAnnual ? SubscriptionBillingInterval.Annual : SubscriptionBillingInterval.Monthly;
        var canPayOnline = razorpay is not null && opts.CanTakePayments;

        // A second click (or a retry after Razorpay failed) goes back to the open order instead of adding another
        var openSince = NowUtc.AddDays(-OpenOrderDays);
        var open = await db.SubscriptionInvoices.AsNoTracking()
            .Where(i => i.FirmId == firmId && i.PaymentStatus == "Pending" && i.PlanTier == targetTier && i.BillingInterval == interval
                && i.TotalAmount == totalAmount && i.FirmGstin == normalizedGstin && i.SupplierGstin == opts.SupplierGstin
                && i.CreatedAt > openSince)
            .OrderByDescending(i => i.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (open is not null && canPayOnline && open.RazorpayPaymentLinkId is not null)
        {
            var link = await AskRazorpayAsync(() => razorpay!.FetchPaymentLinkAsync(Credentials(opts), open.RazorpayPaymentLinkId, ct));
            await ApplyLinkStateAsync(open.Id, link, ct);
            if (link.Status != "created" && link.Status != "paid") open = null; // expired or cancelled: start again
            else return await OrderResponseAsync(open.Id, planDef.DisplayName, ct);
        }
        if (open is not null)
        {
            if (canPayOnline) await AttachPaymentLinkAsync(open.Id, planDef.DisplayName, returnBaseUrl, ct);
            return await OrderResponseAsync(open.Id, planDef.DisplayName, ct);
        }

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
            BillingInterval = interval,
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

        if (canPayOnline) await AttachPaymentLinkAsync(invoice.Id, planDef.DisplayName, returnBaseUrl, ct);
        return await OrderResponseAsync(invoice.Id, planDef.DisplayName, ct);
    }

    /// <summary>An unpaid order is reused for this long; after that a new one is made.</summary>
    private const int OpenOrderDays = 7;

    private static RazorpayCredentials Credentials(SubscriptionBillingOptions o) => new(o.RazorpayKeyId!, o.RazorpayKeySecret!);

    /// <summary>Razorpay's own errors are about CaDesk's account, not the firm's, so the partner gets a plain message.</summary>
    private async Task<T> AskRazorpayAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (BusinessRuleException ex)
        {
            log?.LogError("CaDesk's own Razorpay account: {Error}", ex.Message);
            throw new BusinessRuleException("Online payment is not available right now. Try again in a few minutes.", 502);
        }
    }

    private async Task AttachPaymentLinkAsync(Guid invoiceId, string planName, string? returnBaseUrl, CancellationToken ct)
    {
        var opts = EffectiveBillingOptions;
        var invoice = await db.SubscriptionInvoices.FirstAsync(i => i.Id == invoiceId, ct);
        var firmName = await db.Firms.AsNoTracking().Where(f => f.Id == invoice.FirmId).Select(f => f.Name).FirstOrDefaultAsync(ct);
        var partner = await db.Users.AsNoTracking()
            .Where(u => u.FirmId == invoice.FirmId && u.IsActive && u.DeletedAt == null)
            .OrderBy(u => u.CreatedAt)
            .Select(u => new { u.Name, u.Email })
            .FirstOrDefaultAsync(ct);
        // Razorpay sends the partner back here; the page then asks us to check the payment, so the return itself proves nothing
        var callback = returnBaseUrl?.StartsWith("https://", StringComparison.OrdinalIgnoreCase) == true
            ? $"{returnBaseUrl.TrimEnd('/')}/?page=subscriptions&payment={invoice.Id}" : null;

        var created = await AskRazorpayAsync(() => razorpay!.CreatePaymentLinkAsync(Credentials(opts),
            new PaymentLinkRequest(
                AmountPaise: RazorpayRules.ToPaise(invoice.TotalAmount),
                ReferenceId: RazorpayRules.ReferenceId(invoice.Id, new DateTimeOffset(NowUtc, TimeSpan.Zero)),
                Description: $"CaDesk {planName} ({invoice.BillingInterval}) - {invoice.InvoiceNumber}",
                CustomerName: firmName ?? partner?.Name,
                CustomerEmail: partner?.Email,
                CustomerContact: null,
                Notes: new Dictionary<string, string>
                {
                    ["subscription_invoice_id"] = invoice.Id.ToString(),
                    ["invoice_number"] = invoice.InvoiceNumber,
                    ["firm_id"] = invoice.FirmId.ToString(),
                    ["plan_tier"] = invoice.PlanTier,
                },
                CallbackUrl: callback),
            ct));

        invoice.RazorpayPaymentLinkId = created.Id;
        invoice.RazorpayPaymentLinkUrl = created.ShortUrl;
        invoice.TransactionReference = created.Id;
        invoice.UpdatedAt = NowUtc;
        await db.SaveChangesAsync(ct);
    }

    private async Task<UpgradePlanResponseDto> OrderResponseAsync(Guid invoiceId, string planName, CancellationToken ct)
    {
        var i = await db.SubscriptionInvoices.AsNoTracking().FirstAsync(x => x.Id == invoiceId, ct);
        var tier = await db.FirmSubscriptions.AsNoTracking().Where(x => x.FirmId == i.FirmId).Select(x => x.PlanTier).FirstOrDefaultAsync(ct);
        var paid = i.PaymentStatus == "Paid";
        var payUrl = paid ? null : i.RazorpayPaymentLinkUrl;
        return new UpgradePlanResponseDto(
            Success: true,
            PlanTier: tier ?? SubscriptionPlanTier.Starter,
            Status: paid ? "Paid" : payUrl is null ? "OrderCreated" : "CheckoutReady",
            InvoiceNumber: i.InvoiceNumber,
            TotalAmountPaid: paid ? i.TotalAmount : 0,
            CgstAmount: i.CgstAmount,
            SgstAmount: i.SgstAmount,
            IgstAmount: i.IgstAmount,
            Message: paid ? $"Payment received for invoice #{i.InvoiceNumber}. {planName} is active."
                : payUrl is null
                    ? $"Upgrade order created. Pro-forma invoice #{i.InvoiceNumber} generated. The plan will update upon verified payment confirmation or manual activation."
                    : $"Checkout link ready for invoice #{i.InvoiceNumber}. Complete payment via Razorpay to activate {planName}.",
            InvoiceId: i.Id,
            PaymentUrl: payUrl,
            CheckoutReady: payUrl is not null);
    }

    /// <summary>
    /// CaDesk's own Razorpay payment_link.* webhook: checks the signature, finds the firm, then applies the payment.
    /// </summary>
    public async Task<WebhookOutcome> HandlePlatformRazorpayWebhookAsync(string rawBody, string? signature, CancellationToken ct = default)
    {
        var opts = EffectiveBillingOptions;
        if (string.IsNullOrWhiteSpace(opts.RazorpayWebhookSecret))
            return WebhookOutcome.NotConfigured;
        if (!RazorpayRules.SignatureOk(rawBody, signature, opts.RazorpayWebhookSecret))
            return WebhookOutcome.BadSignature;
        if (RazorpayRules.ParseLinkWebhook(rawBody) is not { } hook || setTenant is null)
            return WebhookOutcome.Ignored;

        // the event name decides, not the status copied into the body
        var status = hook.Event switch
        {
            "payment_link.paid" => "paid",
            "payment_link.expired" => "expired",
            "payment_link.cancelled" => "cancelled",
            _ => null,
        };
        if (status is null) return WebhookOutcome.Ignored;

        var target = (await db.Database
            .SqlQuery<PlatformWebhookTarget>($"select invoice_id as \"InvoiceId\", firm_id as \"FirmId\" from public_subscription_invoice_firm({hook.Link.LinkId})")
            .ToListAsync(ct))
            .FirstOrDefault();
        if (target is null) return WebhookOutcome.Ignored;

        setTenant.Set(target.FirmId, null, "subscription-billing");
        return await ApplyLinkStateAsync(target.InvoiceId, hook.Link with { Status = status }, ct);
    }

    /// <summary>
    /// Asks Razorpay whether an order has been paid. Used when the partner comes back from the payment page, and
    /// where webhooks can't reach (a developer's PC).
    /// </summary>
    public async Task<UpgradePlanResponseDto> ConfirmPaymentAsync(Guid invoiceId, CancellationToken ct = default)
    {
        var invoice = await db.SubscriptionInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.FirmId == tenant.FirmId, ct)
            ?? throw new BusinessRuleException("Subscription invoice not found.", 404);
        var opts = EffectiveBillingOptions;
        if (invoice.PaymentStatus != "Paid" && invoice.RazorpayPaymentLinkId is { } linkId && razorpay is not null && opts.CanTakePayments)
        {
            var link = await AskRazorpayAsync(() => razorpay.FetchPaymentLinkAsync(Credentials(opts), linkId, ct));
            await ApplyLinkStateAsync(invoice.Id, link, ct);
        }
        return await OrderResponseAsync(invoice.Id, SubscriptionEngine.GetPlan(invoice.PlanTier).DisplayName, ct);
    }

    /// <summary>
    /// The only place a payment turns a plan on. The firm's row is locked, so the webhook and the page's own check
    /// can arrive together and the payment still counts once.
    /// </summary>
    private async Task<WebhookOutcome> ApplyLinkStateAsync(Guid invoiceId, PaymentLinkState link, CancellationToken ct)
    {
        if (link.Status is not ("paid" or "expired" or "cancelled")) return WebhookOutcome.Ignored;
        var firmId = tenant.FirmId;
        SubscriptionInvoice? invoice;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlAsync($"select 1 from firms where id = {firmId} for update", ct);
            invoice = await db.SubscriptionInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.FirmId == firmId, ct);
            if (invoice is null || invoice.RazorpayPaymentLinkId != link.LinkId) return WebhookOutcome.Ignored;
            if (invoice.PaymentStatus == "Paid") return WebhookOutcome.Duplicate;

            if (link.Status != "paid")
            {
                invoice.PaymentStatus = link.Status == "expired" ? "Expired" : "Cancelled";
                invoice.UpdatedAt = NowUtc;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return WebhookOutcome.Recorded;
            }

            if (string.IsNullOrEmpty(link.PaymentId) || link.Currency != "INR"
                || link.AmountPaidPaise != RazorpayRules.ToPaise(invoice.TotalAmount))
            {
                log?.LogError("Subscription invoice {Invoice}: Razorpay payment {Payment} of {Paise} {Currency} does not match {Total} INR; plan not changed",
                    invoice.InvoiceNumber, link.PaymentId, link.AmountPaidPaise, link.Currency, invoice.TotalAmount);
                return WebhookOutcome.Ignored;
            }

            var paidAt = link.PaidAt?.UtcDateTime ?? NowUtc;
            invoice.PaymentStatus = "Paid";
            invoice.RazorpayPaymentId = link.PaymentId;
            invoice.PaymentMethod = string.IsNullOrWhiteSpace(link.Method) ? "Razorpay" : $"Razorpay ({link.Method})";
            invoice.PaidAt = paidAt;
            invoice.UpdatedAt = NowUtc;

            var sub = await db.FirmSubscriptions.FirstOrDefaultAsync(x => x.FirmId == firmId, ct);
            var (start, end) = SubscriptionPeriods.Next(sub, invoice.PlanTier, invoice.BillingInterval, NowUtc);
            if (sub is null)
            {
                sub = new FirmSubscription { FirmId = firmId };
                db.FirmSubscriptions.Add(sub);
            }
            sub.PlanTier = invoice.PlanTier;
            sub.BillingInterval = invoice.BillingInterval;
            sub.Status = SubscriptionStatus.Active;
            sub.CurrentPeriodStart = start;
            sub.CurrentPeriodEnd = end;
            sub.CancelAtPeriodEnd = false;
            sub.LastPaymentAmount = invoice.TotalAmount;
            sub.LastPaymentDate = paidAt;
            sub.LastPaymentInvoiceNumber = invoice.InvoiceNumber;
            sub.UpdatedAt = NowUtc;
            await db.SaveChangesAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"select activate_firm_subscription_plan({invoice.PlanTier})", ct);
            await tx.CommitAsync(ct);
        }
        cache?.Remove($"subscription-access:{firmId:N}");

        if (notifier is not null)
        {
            try
            {
                var firmName = await db.Firms.AsNoTracking().Where(f => f.Id == firmId).Select(f => f.Name).FirstOrDefaultAsync(ct) ?? "CA Firm";
                var pdfBytes = SubscriptionInvoicePdf.Render(invoice, firmName, EffectiveBillingOptions);
                await notifier.SendSubscriptionInvoicePaidAsync(firmId, firmName, invoice, pdfBytes, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // the payment is saved; the invoice can still be downloaded
                log?.LogError(ex, "Could not email subscription invoice {Invoice}", invoice.InvoiceNumber);
            }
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
        return (pdf, SubscriptionInvoicePdf.FileName(invoice, EffectiveBillingOptions));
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
