using System.Diagnostics;
using System.Threading.RateLimiting;
using CaDesk.Api;
using CaDesk.Api.Auth;
using CaDesk.Api.Configuration;
using CaDesk.Application.Configuration;
using CaDesk.Api.Endpoints;
using CaDesk.Api.Observability;
using CaDesk.Api.Ops;
using CaDesk.Api.Tenancy;
using CaDesk.Api.Users;
using CaDesk.Application.Clients;
using CaDesk.Infrastructure;
using CaDesk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

if (OpsCli.IsOpsCommand(args))
{
    var basePath = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"))
        ? Directory.GetCurrentDirectory()
        : AppContext.BaseDirectory;
    var opsConfig = new ConfigurationBuilder()
        .SetBasePath(basePath)
        .AddJsonFile("appsettings.json", optional: true)
        .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production"}.json", optional: true)
        .AddEnvironmentVariables()
        .Build();
    Environment.ExitCode = await OpsCli.RunAsync(args, opsConfig);
    return;
}

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var isDevOrTest = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
var metricsPort = config.GetValue("Observability:MetricsPort", isDevOrTest ? 0 : 9090);
var exposeMetrics = config.GetValue("Observability:ExposeMetrics", isDevOrTest || metricsPort > 0);

if (!isDevOrTest && metricsPort > 0)
{
    var currentUrls = config[WebHostDefaults.ServerUrlsKey];
    if (string.IsNullOrWhiteSpace(currentUrls))
        currentUrls = "http://+:8080";
    if (!currentUrls.Contains($":{metricsPort}", StringComparison.Ordinal))
    {
        var mergedUrls = currentUrls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Append($"http://+:{metricsPort}")
            .ToArray();
        builder.WebHost.UseUrls(mergedUrls);
    }
}

if (!string.IsNullOrWhiteSpace(config["Sentry:Dsn"]))
{
    builder.WebHost.UseSentry(o => SentryConfig.Configure(o, config, builder.Environment));
}

// ---- structured logging: JSON formatting in Production / Container environments
if (builder.Environment.IsProduction() || config.GetValue<string>("Logging:Console:FormatterName") == "json")
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
        options.JsonWriterOptions = new System.Text.Json.JsonWriterOptions { Indented = false };
    });
}

// ---- database + tenancy
var appConnectionString = config.GetConnectionString("App")
    ?? throw new InvalidOperationException("ConnectionStrings:App is missing.");
var ownerConnectionString = config.GetConnectionString("Owner")
    ?? throw new InvalidOperationException("ConnectionStrings:Owner is missing.");

// ---- Sprint 73.6: validate Production startup configuration invariants early
var startupEmailOptions = config.GetSection("Notifications:Email").Get<CaDesk.Api.Notifications.EmailOptions>() ?? new();
var startupWaOptions = config.GetSection("Notifications:WhatsApp").Get<CaDesk.Api.Notifications.WhatsAppOptions>() ?? new();
var startupJwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
StartupGuards.Validate(
    isProductionLike: !isDevOrTest,
    appConnectionString: appConnectionString,
    ownerConnectionString: ownerConnectionString,
    jwtSigningKey: startupJwt.SigningKey,
    emailMode: startupEmailOptions.Mode,
    whatsAppMode: startupWaOptions.Mode,
    whatsAppVerifyToken: config["Notifications:WhatsApp:VerifyToken"]);
StartupGuards.ValidateWhatsAppWebhook(!isDevOrTest, startupWaOptions.Mode, config["Notifications:WhatsApp:AppSecret"]);
StartupGuards.ValidateSubscriptionPayments(!isDevOrTest,
    keyId: config["Subscriptions:Razorpay:KeyId"] ?? config["Subscriptions:RazorpayKeyId"],
    keySecret: config["Subscriptions:Razorpay:KeySecret"] ?? config["Subscriptions:RazorpayKeySecret"],
    webhookSecret: config["Subscriptions:Razorpay:WebhookSecret"] ?? config["Subscriptions:RazorpayWebhookSecret"],
    supplierName: config["Subscriptions:Supplier:Name"] ?? config["Subscriptions:SupplierName"],
    supplierGstin: config["Subscriptions:Supplier:Gstin"] ?? config["Subscriptions:SupplierGstin"],
    supplierAddress: config["Subscriptions:Supplier:Address"] ?? config["Subscriptions:SupplierAddress"],
    allowTestPayments: config.GetValue("Subscriptions:Razorpay:AllowTestPayments", false));

builder.Services.AddInfrastructure(new DatabaseOptions
{
    AppConnectionString = appConnectionString,
    OwnerConnectionString = ownerConnectionString,
    MigrateOnStartup = config.GetValue("Database:MigrateOnStartup", true),
});

// ---- use cases
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ClientService>();
builder.Services.AddScoped<ClientPartsService>();
builder.Services.AddScoped<ClientImportService>();
builder.Services.AddScoped<CaDesk.Application.Compliance.DeadlineService>();
builder.Services.AddScoped<CaDesk.Application.Tasks.TaskService>();

// ---- reminders: outbox + channels (Notifications:Email / Notifications:WhatsApp; "Log" mode sends nothing)
builder.Services.AddScoped<CaDesk.Application.Notifications.NotificationService>();
builder.Services.AddScoped<CaDesk.Application.Notifications.NotificationDispatcher>();
var emailOptions = config.GetSection("Notifications:Email").Get<CaDesk.Api.Notifications.EmailOptions>() ?? new();
var waOptions = config.GetSection("Notifications:WhatsApp").Get<CaDesk.Api.Notifications.WhatsAppOptions>() ?? new();
if (emailOptions.Mode.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
{
    if (emailOptions.Host.Length == 0 || emailOptions.FromAddress.Length == 0)
        throw new InvalidOperationException("Notifications:Email:Host and FromAddress are required when Mode is Smtp.");
    builder.Services.AddSingleton(emailOptions);
    builder.Services.AddSingleton<CaDesk.Application.Notifications.INotificationChannel, CaDesk.Api.Notifications.SmtpEmailChannel>();
}
else if (emailOptions.Mode.Equals("SendGrid", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton(emailOptions);
    builder.Services.AddHttpClient<CaDesk.Api.Notifications.SendGridEmailChannel>();
    builder.Services.AddTransient<CaDesk.Application.Notifications.INotificationChannel>(sp =>
        sp.GetRequiredService<CaDesk.Api.Notifications.SendGridEmailChannel>());
}
else if (emailOptions.Mode.Equals("Ses", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton(emailOptions);
    builder.Services.AddSingleton<CaDesk.Application.Notifications.INotificationChannel, CaDesk.Api.Notifications.AwsSesEmailChannel>();
}
else
{
    if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
        Console.WriteLine("WARNING: Notifications:Email:Mode is not Smtp - reminder emails are only logged, not sent.");
    builder.Services.AddSingleton<CaDesk.Application.Notifications.INotificationChannel>(sp =>
        new CaDesk.Api.Notifications.LogChannel("email", sp.GetRequiredService<ILogger<CaDesk.Api.Notifications.LogChannel>>()));
    if (isDevOrTest)
        builder.Services.AddSingleton<DevEmailMailbox>();
}
if (waOptions.Mode.Equals("Cloud", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHttpClient<CaDesk.Api.Notifications.WhatsAppCloudChannel>(c =>
    {
        c.BaseAddress = new Uri(waOptions.BaseUrl);
        c.Timeout = TimeSpan.FromSeconds(20);
    });
    builder.Services.AddTransient<CaDesk.Application.Notifications.INotificationChannel>(sp =>
        sp.GetRequiredService<CaDesk.Api.Notifications.WhatsAppCloudChannel>());
}
else
    builder.Services.AddSingleton<CaDesk.Application.Notifications.INotificationChannel>(sp =>
        new CaDesk.Api.Notifications.LogChannel("whatsapp", sp.GetRequiredService<ILogger<CaDesk.Api.Notifications.LogChannel>>()));
// ---- document vault: files on disk (Documents:StoragePath), virus scan with ClamAV (Documents:Scan:Mode = ClamAv | None)
builder.Services.AddScoped<CaDesk.Application.Documents.DocumentService>();
builder.Services.AddScoped<CaDesk.Application.Documents.PortalService>();
builder.Services.AddScoped<CaDesk.Application.Billing.BillingService>();
// ---- online payments (Sprint 69): each firm's own Razorpay keys, from Settings + Secrets
builder.Services.AddHttpClient<CaDesk.Application.Billing.IRazorpayClient, CaDesk.Api.Payments.RazorpayHttpClient>(c =>
{
    c.BaseAddress = new Uri("https://api.razorpay.com/");
    c.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddScoped<CaDesk.Application.Billing.OnlinePaymentService>();
builder.Services.AddScoped<CaDesk.Application.Billing.TimesheetService>();
builder.Services.AddScoped<CaDesk.Application.Dsc.DscService>();
builder.Services.AddScoped<CaDesk.Application.Portal.ClientPortalService>();
builder.Services.AddScoped<CaDesk.Application.Tax.TaxComputationService>();
builder.Services.AddScoped<CaDesk.Application.Audit.AuditService>();
builder.Services.AddScoped<CaDesk.Application.Gst.GstReconciliationService>();
builder.Services.AddScoped<CaDesk.Application.Tds.TdsService>();
builder.Services.AddScoped<CaDesk.Application.Mca.IMcaComplianceService, CaDesk.Application.Mca.McaComplianceService>();
builder.Services.AddScoped<CaDesk.Application.Engagements.IEngagementService, CaDesk.Application.Engagements.EngagementService>();
builder.Services.AddScoped<CaDesk.Application.BankFeeds.IBankFeedService, CaDesk.Application.BankFeeds.BankFeedService>();
builder.Services.AddScoped<CaDesk.Application.Reports.IPracticeReportService, CaDesk.Application.Reports.PracticeReportService>();
builder.Services.AddScoped<CaDesk.Application.TaxNotices.ITaxNoticeService, CaDesk.Application.TaxNotices.TaxNoticeService>();
builder.Services.AddScoped<CaDesk.Application.Payroll.IPayrollService, CaDesk.Application.Payroll.PayrollService>();
builder.Services.AddScoped<CaDesk.Application.EInvoicing.IEInvoicingService, CaDesk.Application.EInvoicing.EInvoicingService>();
builder.Services.AddScoped<CaDesk.Application.FixedAssets.IFixedAssetService, CaDesk.Application.FixedAssets.FixedAssetService>();
builder.Services.AddScoped<CaDesk.Application.AdvanceTax.IAdvanceTaxService, CaDesk.Application.AdvanceTax.AdvanceTaxService>();
builder.Services.AddScoped<CaDesk.Application.Gstr9.IGstr9Service, CaDesk.Application.Gstr9.Gstr9Service>();
builder.Services.AddScoped<CaDesk.Application.Presumptive.PresumptiveTaxService>();
builder.Services.AddScoped<CaDesk.Application.Caro.CaroService>();
builder.Services.AddScoped<CaDesk.Application.TaxAudit.Form3CdService>();
builder.Services.AddScoped<CaDesk.Application.Schedule3.Schedule3Service>();
builder.Services.AddScoped<CaDesk.Application.BranchAudit.BranchAuditService>();
builder.Services.AddScoped<CaDesk.Application.AuditCommittee.AuditCommitteeService>();
builder.Services.AddScoped<CaDesk.Application.ForeignRemittance.ForeignRemittanceService>();
builder.Services.AddScoped<CaDesk.Application.RelatedParty.RelatedPartyService>();
builder.Services.AddScoped<CaDesk.Application.InternalAudit.InternalAuditService>();
builder.Services.AddScoped<CaDesk.Application.AntiProfiteering.AntiProfiteeringService>();
builder.Services.AddScoped<CaDesk.Application.SecretarialAudit.SecretarialAuditService>();
builder.Services.AddScoped<CaDesk.Application.TransferPricing.TransferPricingService>();
builder.Services.AddScoped<CaDesk.Application.CostAudit.CostAuditService>();
builder.Services.AddScoped<CaDesk.Application.TrialBalance.TrialBalanceSyncEngine>();
builder.Services.AddScoped<CaDesk.Application.TrialBalance.TrialBalanceService>();
builder.Services.AddSingleton(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    return new CaDesk.Application.Subscriptions.SubscriptionBillingOptions(
        SupplierName: cfg["Subscriptions:Supplier:Name"] ?? cfg["Subscriptions:SupplierName"] ?? "",
        SupplierGstin: cfg["Subscriptions:Supplier:Gstin"] ?? cfg["Subscriptions:SupplierGstin"] ?? "",
        SupplierAddress: cfg["Subscriptions:Supplier:Address"] ?? cfg["Subscriptions:SupplierAddress"] ?? "",
        RazorpayKeyId: cfg["Subscriptions:Razorpay:KeyId"] ?? cfg["Subscriptions:RazorpayKeyId"],
        RazorpayKeySecret: cfg["Subscriptions:Razorpay:KeySecret"] ?? cfg["Subscriptions:RazorpayKeySecret"],
        RazorpayWebhookSecret: cfg["Subscriptions:Razorpay:WebhookSecret"] ?? cfg["Subscriptions:RazorpayWebhookSecret"]);
});
builder.Services.AddScoped<CaDesk.Application.Subscriptions.ISubscriptionNotifier, CaDesk.Api.Subscriptions.SubscriptionNotifier>();
builder.Services.AddScoped<CaDesk.Application.Subscriptions.SubscriptionService>();
builder.Services.AddScoped<CaDesk.Application.Subscriptions.PlanAccessService>();
builder.Services.AddSingleton(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    return cfg.GetSection(CaDesk.Api.Ops.OpsOptions.SectionName).Get<CaDesk.Api.Ops.OpsOptions>()
        ?? new CaDesk.Api.Ops.OpsOptions();
});
builder.Services.AddSingleton<CaDesk.Api.Ops.OpsIpAllowlist>();
builder.Services.AddSingleton<CaDesk.Api.Ops.OpsTokenIssuer>();
builder.Services.AddScoped<CaDesk.Api.Ops.OpsService>();
builder.Services.AddScoped<CaDesk.Application.Legal.LegalService>();
builder.Services.AddScoped<CaDesk.Application.Support.ProblemReportService>();
builder.Services.AddScoped<CaDesk.Application.Privacy.DataPrincipalRequestService>(); // 77.2: DPDP rights requests
builder.Services.AddScoped<CaDesk.Application.Tds.NilTdsDeclarationService>();    // Form 121 / 15G / 15H register
builder.Services.AddScoped<CaDesk.Application.Tax.UpdatedReturnService>();        // ITR-U
builder.Services.AddScoped<CaDesk.Application.Tax.NpoAuditService>();             // Form 10B / 10BB / 112
builder.Services.AddScoped<CaDesk.Application.Aqmm.AqmmService>();
builder.Services.AddScoped<CaDesk.Application.Notifications.CommunicationGatewayService>();
builder.Services.AddScoped<CaDesk.Application.SecurityCompliance.SecurityComplianceService>();
builder.Services.AddScoped<CaDesk.Application.PartnerCompanion.PartnerCompanionService>();
builder.Services.AddScoped<CaDesk.Application.ConnectedBanking.ConnectedBankingService>();
builder.Services.AddScoped<CaDesk.Application.TaxNotices.ITaxCopilotService, CaDesk.Application.TaxNotices.TaxCopilotService>();
builder.Services.AddScoped<CaDesk.Application.UaeTax.IUaeCorporateTaxService, CaDesk.Application.UaeTax.UaeCorporateTaxService>();
builder.Services.AddScoped<CaDesk.Application.PracticeHealth.IPracticeHealthService, CaDesk.Application.PracticeHealth.PracticeHealthService>();
builder.Services.AddScoped<CaDesk.Application.LedgerSync.ILedgerSyncService, CaDesk.Application.LedgerSync.LedgerSyncService>();
builder.Services.AddScoped<CaDesk.Application.TaxLitigation.ITaxLitigationService, CaDesk.Application.TaxLitigation.TaxLitigationService>();
builder.Services.AddScoped<CaDesk.Application.EsgCsr.IEsgCsrService, CaDesk.Application.EsgCsr.EsgCsrService>();
builder.Services.AddScoped<CaDesk.Application.Ibc.IIbcCirpService, CaDesk.Application.Ibc.IbcCirpService>();
builder.Services.AddScoped<CaDesk.Application.Features.IFeatureFlagService, CaDesk.Application.Features.FeatureFlagService>();
builder.Services.AddScoped<CaDesk.Application.Office.OfficeService>();
var docOptions = config.GetSection("Documents").Get<CaDesk.Api.Documents.DocumentOptions>() ?? new();
var storagePath = docOptions.StoragePath;
var useS3 = docOptions.Storage.Equals("S3", StringComparison.OrdinalIgnoreCase);
if (useS3)
{
    // Sprint 70: documents in an S3-compatible bucket (Documents:Storage = S3, Documents:S3:*)
    docOptions.S3.Validate();
    var s3Http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) })
    {
        Timeout = TimeSpan.FromMinutes(2),
    };
    builder.Services.AddSingleton<CaDesk.Application.Documents.IFileStore>(
        new CaDesk.Infrastructure.Documents.S3FileStore(s3Http, docOptions.S3));
}
else if (storagePath.Length == 0)
{
    if (builder.Environment.IsEnvironment("Testing"))
        storagePath = Path.Combine(Path.GetTempPath(), "cadesk-test-documents");
    else if (builder.Environment.IsDevelopment())
        storagePath = Path.Combine(builder.Environment.ContentRootPath, "data", "documents");
    else
        throw new InvalidOperationException("Documents:StoragePath must be set outside Development (a folder that is backed up).");
}
if (!useS3)
    builder.Services.AddSingleton<CaDesk.Application.Documents.IFileStore>(new CaDesk.Infrastructure.Documents.LocalFileStore(storagePath));
if (docOptions.Scan.Mode.Equals("ClamAv", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton(docOptions.Scan);
    builder.Services.AddSingleton<CaDesk.Application.Documents.IVirusScanner, CaDesk.Api.Documents.ClamAvScanner>();
}
else
{
    if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
        Console.WriteLine("WARNING: Documents:Scan:Mode is not ClamAv - uploaded files are not scanned for viruses.");
    builder.Services.AddSingleton<CaDesk.Application.Documents.IVirusScanner, CaDesk.Api.Documents.NoVirusScanner>();
}

builder.Services.AddSingleton<PerEmailTokenLimiter>();
builder.Services.AddScoped<TransactionalEmailSender>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<SecretStore>();
builder.Services.AddScoped<ISecretStore>(sp => sp.GetRequiredService<SecretStore>());
builder.Services.AddScoped<CaDesk.Api.Audit.AuditQueryService>();
builder.Services.AddScoped<CaDesk.Api.Firms.FirmDataService>();          // 77.3: export + close account
builder.Services.AddSingleton<CaDesk.Api.Firms.FirmDeletionJob>();       // 77.3: erases closed firms after the DPA window
builder.Services.AddSingleton<CaDesk.Api.Subscriptions.SubscriptionLifecycleJob>(); // 78.3: trial-ending reminders (7/3/1d)
// BackgroundJobs:Enabled=false on extra API replicas (k8s): the jobs must run in one process only (80.4)
if (!builder.Environment.IsEnvironment("Testing") && config.GetValue("BackgroundJobs:Enabled", true))
{
    builder.Services.AddHostedService<CaDesk.Api.Compliance.DeadlineJob>();   // daily: next deadlines, extensions
    builder.Services.AddHostedService<CaDesk.Api.Notifications.NotificationJob>(); // every 5 min: reminders
    builder.Services.AddHostedService<CaDesk.Api.Documents.DocumentJob>();         // every 10 min: waiting scans, trash
    builder.Services.AddHostedService(sp => sp.GetRequiredService<CaDesk.Api.Firms.FirmDeletionJob>()); // hourly: closed firms past the DPA window
    builder.Services.AddHostedService(sp => sp.GetRequiredService<CaDesk.Api.Subscriptions.SubscriptionLifecycleJob>()); // hourly: 7/3/1d trial reminders
}
builder.Services.AddHostedService<CaDesk.Api.Audit.AuditPartitionJob>(); // keeps next months' audit partitions ready

// ---- keys that protect MFA & SecretStore secrets: persist in FileSystem (/keys volume) or PostgreSQL (stateless PaaS)
var dpStorage = config["DataProtection:Storage"] ?? string.Empty;
var dp = builder.Services.AddDataProtection().SetApplicationName("CaDesk");
if (dpStorage.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
{
    dp.Services.Configure<KeyManagementOptions>(o =>
        o.XmlRepository = new PostgresDataProtectionKeyRepository(new DatabaseOptions
        {
            AppConnectionString = appConnectionString,
            OwnerConnectionString = ownerConnectionString,
        }));
}
else if (config["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    dp.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
else if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    throw new InvalidOperationException(
        "Set DataProtection:KeysPath (mounted volume) or DataProtection:Storage=Postgres outside Development, or MFA secrets become unreadable after a restart.");
}

// ---- authentication (JWT) + authorization
var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton<TokenIssuer>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false; // keep "sub", "firm_id", "role", "perm" as they are
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = jwt.Key(),
            NameClaimType = AppClaims.Name,
            RoleClaimType = AppClaims.Role,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
// check token lifetimes against the app's TimeProvider (same clock that issues them)
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<TimeProvider>((o, clock) =>
        o.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var skew = TimeSpan.FromSeconds(30);
            return (notBefore is null || notBefore.Value <= now + skew) && expires is { } exp && exp > now - skew;
        });
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.FirmMember, p => p.RequireAuthenticatedUser().RequireClaim(AppClaims.FirmId));

// ---- brute-force protection on sign-in endpoints (per client IP)
var authPerMinute = config.GetValue("RateLimits:AuthPerMinute", 20);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
    // client upload links (no sign-in): enough for a client sending a batch of files, not for guessing links
    var portalPerMinute = config.GetValue("RateLimits:PortalPerMinute", 60);
    o.AddPolicy(DocumentEndpoints.PortalRateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = portalPerMinute, Window = TimeSpan.FromMinutes(1) }));
    // crash reports and "Report a problem": per signed-in user, so a crash loop can't flood the table
    o.AddPolicy(ProblemReportEndpoints.RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst(AppClaims.Subject)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(10) }));

    // 76.2: every route that works without a sign-in has a limit (per client IP)
    static string Ip(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    var publicPerMinute = config.GetValue("RateLimits:PublicPerMinute", 30);
    o.AddPolicy(RateLimitPolicies.Public, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = publicPerMinute, Window = TimeSpan.FromMinutes(1) }));
    var otpPer10Minutes = config.GetValue("RateLimits:OtpPer10Minutes", 5);
    o.AddPolicy(RateLimitPolicies.Otp, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = otpPer10Minutes, Window = TimeSpan.FromMinutes(10) }));
    var webhookPerMinute = config.GetValue("RateLimits:WebhookPerMinute", 300);
    o.AddPolicy(RateLimitPolicies.Webhook, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = webhookPerMinute, Window = TimeSpan.FromMinutes(1) }));
    var agentPerMinute = config.GetValue("RateLimits:AgentPerMinute", 120);
    o.AddPolicy(RateLimitPolicies.Agent, ctx => RateLimitPartition.GetFixedWindowLimiter(Ip(ctx),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = agentPerMinute, Window = TimeSpan.FromMinutes(1) }));

    // 76.2: one shared limit per signed-in user across the whole API, so a stolen token or a runaway
    // script can't hammer the database. Anonymous traffic is covered by the per-route policies above.
    var perUserPerMinute = config.GetValue("RateLimits:PerUserPerMinute", 600);
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        ctx.User.FindFirst(AppClaims.Subject)?.Value is { Length: > 0 } userId
            ? RateLimitPartition.GetFixedWindowLimiter("user:" + userId,
                _ => new FixedWindowRateLimiterOptions { PermitLimit = perUserPerMinute, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter("anonymous"));
});

// ---- behind Caddy or managed PaaS proxy: trust X-Forwarded-For / -Proto from known networks (or edge proxy when TrustProxyHeaders=true)
var proxyNetworks = config.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];
var trustProxyHeaders = config.GetValue("ForwardedHeaders:TrustProxyHeaders", false);
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (trustProxyHeaders)
    {
#pragma warning disable ASPDEPR005
        o.KnownNetworks.Clear();
#pragma warning restore ASPDEPR005
        o.KnownProxies.Clear();
        o.ForwardLimit = 2;
    }
    foreach (var cidr in proxyNetworks)
    {
        var parts = cidr.Split('/');
        if (parts.Length != 2 || !System.Net.IPAddress.TryParse(parts[0], out _) || !int.TryParse(parts[1], out _))
            throw new InvalidOperationException($"ForwardedHeaders:KnownNetworks entry '{cidr}' must look like 172.16.0.0/12.");
#pragma warning disable ASPDEPR005 // KnownNetworks: newer KnownIPNetworks alternative exists in .NET 10
        o.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(System.Net.IPAddress.Parse(parts[0]), int.Parse(parts[1])));
#pragma warning restore ASPDEPR005
    }
});

// ---- observability (Sprint 75.1: OpenTelemetry Prometheus metrics + owner background collector)
builder.Services.AddSingleton<PlatformMetrics>();
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Services.AddHostedService<PlatformMetricsJob>();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService(
        serviceName: "CaDesk.Api",
        serviceVersion: typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.0.0"))
    .WithMetrics(m => m
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddNpgsqlInstrumentation()
        .AddMeter(PlatformMetrics.MeterName)
        .AddPrometheusExporter());

// ---- errors
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

var app = builder.Build();

if (app.Services.GetRequiredService<DatabaseOptions>().MigrateOnStartup)
    await app.Services.GetRequiredService<DbMigrator>().MigrateAsync();

app.UseForwardedHeaders();
var wwwrootPath = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
var hasWwwroot = Directory.Exists(wwwrootPath);

if (!exposeMetrics)
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path == "/metrics" || context.Request.Path == "/api/metrics")
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        await next();
    });
}
else if (metricsPort > 0)
{
    app.Use(async (context, next) =>
    {
        var isMetricsPath = context.Request.Path == "/metrics" || context.Request.Path == "/api/metrics";
        if (context.Connection.LocalPort == metricsPort && context.Request.Path != "/metrics")
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        if (context.Connection.LocalPort != metricsPort && isMetricsPath)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        await next();
    });
}
if (exposeMetrics)
{
    app.UseOpenTelemetryPrometheusScrapingEndpoint(ctx =>
        ctx.Request.Path == "/metrics" && SystemEndpoints.ShouldServePrometheusMetrics(ctx, metricsPort));
}
app.UseExceptionHandler();
app.UseStatusCodePages();
if (hasWwwroot)
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.Value?.EndsWith(".map", StringComparison.OrdinalIgnoreCase) == true)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        await next();
    });
    app.UseDefaultFiles();
    app.UseStaticFiles(new StaticFileOptions
    {
        OnPrepareResponse = ctx =>
        {
            var path = ctx.Context.Request.Path.Value ?? string.Empty;
            if (path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            }
            else if (path.EndsWith("index.html", StringComparison.OrdinalIgnoreCase) ||
                     path.EndsWith("/sw.js", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
            }
        }
    });
}
app.UseAuthentication();
app.UseRateLimiter(); // after authentication, so per-user limits see the signed-in user
app.UseMiddleware<TenantMiddleware>(); // after authentication, before authorization
app.UseMiddleware<MfaSetupGate>();
app.UseMiddleware<SubscriptionGate>(); // 78.3: read-only after the trial / lapsed period (off unless Subscriptions:EnforceExpiry)
app.UseAuthorization();

// ---- Sprint 73.3: enforce sandbox CSP on API text/html responses; SPA security headers when serving wwwroot
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var ct = context.Response.ContentType;
        var isApi = context.Request.Path.StartsWithSegments("/api");
        if (!string.IsNullOrEmpty(ct) && ct.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
        {
            if (isApi)
            {
                if (!context.Response.Headers.ContainsKey("Content-Security-Policy"))
                    context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            }
            else if (hasWwwroot)
            {
                if (!context.Response.Headers.ContainsKey("Content-Security-Policy"))
                    context.Response.Headers.ContentSecurityPolicy =
                        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https:; font-src 'self' data:; connect-src 'self' https:;";
                if (!context.Response.Headers.ContainsKey("Cache-Control"))
                    context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
                if (!context.Response.Headers.ContainsKey("X-Frame-Options"))
                    context.Response.Headers["X-Frame-Options"] = "DENY";
                if (!context.Response.Headers.ContainsKey("Referrer-Policy"))
                    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                if (!context.Response.Headers.ContainsKey("Permissions-Policy"))
                    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            }
            if (!context.Response.Headers.ContainsKey("X-Content-Type-Options"))
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        }
        return Task.CompletedTask;
    });
    await next();
});

// ---- structured HTTP telemetry middleware (trace latency, status, firm & user)
app.Use(async (context, next) =>
{
    var sw = Stopwatch.StartNew();
    await next();
    sw.Stop();

    var path = context.Request.Path.Value ?? string.Empty;
    // Skip health/metrics polling spam from logs unless request failed
    if ((!path.StartsWith("/health") && !path.StartsWith("/metrics") && !path.StartsWith("/api/health") && !path.StartsWith("/api/metrics")) || context.Response.StatusCode >= 400)
    {
        var firmId = context.User.FindFirst(AppClaims.FirmId)?.Value ?? "anonymous";
        var userId = context.User.FindFirst(AppClaims.Subject)?.Value ?? "anonymous";
        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
        logger.LogInformation(
            "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs}ms [Firm: {FirmId}] [User: {UserId}]",
            context.Request.Method,
            path,
            context.Response.StatusCode,
            sw.ElapsedMilliseconds,
            firmId,
            userId);
    }
});

app.MapSystemEndpoints();
app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapClientEndpoints();
app.MapComplianceEndpoints();
app.MapTaskEndpoints();
app.MapNotificationEndpoints();
app.MapDocumentEndpoints();
app.MapBillingEndpoints();
app.MapOnlinePaymentEndpoints();
app.MapLegalEndpoints();
app.MapFirmEndpoints();
app.MapDataRequestEndpoints();
app.MapProblemReportEndpoints();
app.MapTimesheetEndpoints();
app.MapDscEndpoints();
app.MapClientPortalEndpoints();
app.MapTaxComputationEndpoints();
app.MapStatutoryAuditEndpoints();
app.MapGstReconciliationEndpoints();
app.MapTdsEndpoints();
app.MapMcaComplianceEndpoints();
app.MapEngagementEndpoints();
app.MapBankFeedEndpoints();
app.MapPracticeReportEndpoints();
app.MapTaxNoticeEndpoints();
app.MapPayrollEndpoints();
app.MapEInvoicingEndpoints();
app.MapFixedAssetEndpoints();
app.MapAdvanceTaxEndpoints();
app.MapGstr9Endpoints();
app.MapPresumptiveTaxEndpoints();
app.MapCaroEndpoints();
app.MapForm3CdEndpoints();
app.MapSchedule3Endpoints();
app.MapBranchAuditEndpoints();
app.MapAuditCommitteeEndpoints();
app.MapForeignRemittanceEndpoints();
app.MapRelatedPartyEndpoints();
app.MapInternalAuditEndpoints();
app.MapAntiProfiteeringEndpoints();
app.MapSecretarialAuditEndpoints();
app.MapTransferPricingEndpoints();
app.MapCostAuditEndpoints();
app.MapSettingsEndpoints();
app.MapAuditEndpoints();
app.MapTrialBalanceEndpoints();
app.MapSubscriptionEndpoints();
app.MapOpsEndpoints();
app.MapAqmmEndpoints();
app.MapCommunicationGatewayEndpoints();
app.MapSecurityComplianceEndpoints();
app.MapPartnerCompanionEndpoints();
app.MapConnectedBankingEndpoints();
app.MapTaxCopilotEndpoints();
app.MapUaeCorporateTaxEndpoints();
app.MapPracticeHealthEndpoints();
app.MapLedgerSyncEndpoints();
app.MapTaxLitigationEndpoints();
app.MapEsgCsrEndpoints();
app.MapIbcCirpEndpoints();
app.MapOfficeEndpoints();
CaDesk.Api.Endpoints.FeatureEndpoints.Map(app);

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
{
    app.MapGet("/dev/emails", (string? to, DevEmailMailbox? mailbox) =>
        mailbox is null ? Results.Ok(Array.Empty<DevEmailMessage>()) : Results.Ok(mailbox.ForRecipient(to)))
        .AllowAnonymous();
}

if (hasWwwroot)
{
    app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
    app.MapFallbackToFile("index.html").AllowAnonymous();
}

app.Run();

public static class Policies
{
    public const string FirmMember = "FirmMember";
}

/// <summary>Lets integration tests start the API with WebApplicationFactory.</summary>
public partial class Program { }
