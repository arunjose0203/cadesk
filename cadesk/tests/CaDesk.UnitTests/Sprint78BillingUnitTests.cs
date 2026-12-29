using System.Net;
using System.Text;
using CaDesk.Api.Auth;
using CaDesk.Api.Ops;
using CaDesk.Application.Subscriptions;
using CaDesk.Domain.Subscriptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace CaDesk.UnitTests;

public sealed class Sprint78BillingUnitTests
{
    private sealed class StubHostEnv(string envName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = envName;
        public string ApplicationName { get; set; } = "CaDesk.Api";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static SubscriptionBillingOptions SampleSupplier => new(
        SupplierName: "CaDesk Technologies Pvt. Ltd.",
        SupplierGstin: "32AAACC1234D1ZL",
        SupplierAddress: "Infopark Phase II, Kochi, Kerala 682042",
        RazorpayKeyId: null,
        RazorpayKeySecret: null,
        RazorpayWebhookSecret: null);

    [Fact]
    public void Invoice_pdf_renders_valid_pdf_with_cgst_sgst_for_intrastate_and_escapes_special_chars()
    {
        var invoice = new SubscriptionInvoice
        {
            Id = Guid.NewGuid(),
            FirmId = Guid.NewGuid(),
            InvoiceNumber = "CD/2025-26/0001",
            InvoiceDate = new DateOnly(2025, 11, 15),
            PlanTier = "GROWTH",
            BillingInterval = "Annual",
            BaseAmount = 49990m,
            CgstAmount = 4499.10m,
            SgstAmount = 4499.10m,
            IgstAmount = 0m,
            TotalAmount = 58988.20m,
            SacCode = "998311",
            PaymentStatus = "Paid",
            PaymentMethod = "Razorpay",
            TransactionReference = "pay_Rzp12345",
            FirmGstin = "32AAACC9999K1Z1",
            SupplierGstin = SampleSupplier.SupplierGstin,
            SupplierStateCode = "32",
            RecipientStateCode = "32",
            IsInterState = false,
            PaidAt = new DateTime(2025, 11, 15, 10, 0, 0, DateTimeKind.Utc)
        };

        var bytes = SubscriptionInvoicePdf.Render(invoice, "Menon & (Associates) \\ Co", SampleSupplier);
        var pdfText = Encoding.ASCII.GetString(bytes);

        Assert.StartsWith("%PDF-1.4", pdfText);
        Assert.Contains("%%EOF", pdfText);
        Assert.Contains("TAX INVOICE", pdfText);
        Assert.Contains("CD/2025-26/0001", pdfText);
        Assert.Contains("SAC Code: 998311", pdfText);
        Assert.Contains("CGST @ 9%:", pdfText);
        Assert.Contains("SGST @ 9%:", pdfText);
        Assert.DoesNotContain("IGST @ 18%:", pdfText);
        Assert.Contains("Menon & \\(Associates\\) \\\\ Co", pdfText);
        Assert.Equal("CaDesk-Tax-Invoice-CD-2025-26-0001.pdf", SubscriptionInvoicePdf.FileName(invoice.InvoiceNumber));
    }

    [Fact]
    public void Invoice_pdf_renders_igst_for_interstate_recipient()
    {
        var invoice = new SubscriptionInvoice
        {
            Id = Guid.NewGuid(),
            FirmId = Guid.NewGuid(),
            InvoiceNumber = "CD/2025-26/0002",
            InvoiceDate = new DateOnly(2025, 11, 16),
            PlanTier = "ENTERPRISE",
            BillingInterval = "Monthly",
            BaseAmount = 14999m,
            CgstAmount = 0m,
            SgstAmount = 0m,
            IgstAmount = 2699.82m,
            TotalAmount = 17698.82m,
            SacCode = "998311",
            PaymentStatus = "Paid",
            PaymentMethod = "Razorpay",
            TransactionReference = "pay_Rzp999",
            FirmGstin = "27AABCU9603R1ZM",
            SupplierGstin = SampleSupplier.SupplierGstin,
            SupplierStateCode = "32",
            RecipientStateCode = "27",
            IsInterState = true
        };

        var pdfText = Encoding.ASCII.GetString(SubscriptionInvoicePdf.Render(invoice, "Bombay Audit LLP", SampleSupplier));
        Assert.Contains("IGST @ 18%:", pdfText);
        Assert.Contains("Maharashtra \\(27\\)", pdfText);
        Assert.DoesNotContain("CGST @ 9%:", pdfText);
    }

    [Fact]
    public void Ops_ip_allowlist_fails_closed_in_production_and_enforces_cidr_ranges()
    {
        var emptyConfig = new ConfigurationBuilder().Build();

        var prodEmpty = new OpsIpAllowlist(emptyConfig, new StubHostEnv(Environments.Production));
        Assert.False(prodEmpty.IsAllowed(IPAddress.Loopback));
        Assert.False(prodEmpty.IsAllowed(IPAddress.Parse("10.0.0.5")));
        Assert.False(prodEmpty.IsAllowed(null));

        var devEmpty = new OpsIpAllowlist(emptyConfig, new StubHostEnv(Environments.Development));
        Assert.True(devEmpty.IsAllowed(IPAddress.Loopback));
        Assert.True(devEmpty.IsAllowed(null));
        Assert.False(devEmpty.IsAllowed(IPAddress.Parse("203.0.113.50")));

        var cidrConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ops:AllowedCidrs"] = "198.51.100.10/32, 10.20.0.0/16, 2001:db8::/32"
            })
            .Build();
        var prodWithCidr = new OpsIpAllowlist(cidrConfig, new StubHostEnv(Environments.Production));
        Assert.True(prodWithCidr.IsAllowed(IPAddress.Parse("198.51.100.10")));
        Assert.True(prodWithCidr.IsAllowed(IPAddress.Parse("10.20.42.9").MapToIPv6()));
        Assert.True(prodWithCidr.IsAllowed(IPAddress.Parse("2001:db8::1")));
        Assert.False(prodWithCidr.IsAllowed(IPAddress.Parse("198.51.100.11")));
        Assert.False(prodWithCidr.IsAllowed(null));
    }

    [Fact]
    public void Ops_cli_parses_create_operator_and_rejects_weak_inputs()
    {
        var secret = Base32.Encode(Totp.NewSecret());
        var ok = OpsCli.TryParseCreateOperatorArgs(
            ["ops", "create-operator", "--email", "Ops@CaDesk.in", "--name", "Platform Admin", "--password", "Strong-Shield-Pass-99", "--totp-secret", secret],
            out var email, out var name, out var password, out var totpBytes, out var err);

        Assert.True(ok, err);
        Assert.Equal("ops@cadesk.in", email);
        Assert.Equal("Platform Admin", name);
        Assert.Equal("Strong-Shield-Pass-99", password);
        Assert.NotNull(totpBytes);
        Assert.True(totpBytes!.Length >= 10);

        Assert.False(OpsCli.TryParseCreateOperatorArgs(
            ["ops", "create-operator", "--email", "bad-email", "--name", "Admin", "--password", "Strong-Ops-Pass-99"],
            out _, out _, out _, out _, out _));

        Assert.False(OpsCli.TryParseCreateOperatorArgs(
            ["ops", "create-operator", "--email", "ops@cadesk.in", "--name", "Admin", "--password", "short"],
            out _, out _, out _, out _, out _));
    }

    [Fact]
    public void Trial_days_remaining_matches_expected_reminder_boundaries()
    {
        var trialEnd = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(7, SubscriptionEngine.GetTrialDaysRemaining(trialEnd, trialEnd.AddDays(-7)));
        Assert.Equal(3, SubscriptionEngine.GetTrialDaysRemaining(trialEnd, trialEnd.AddDays(-3)));
        Assert.Equal(1, SubscriptionEngine.GetTrialDaysRemaining(trialEnd, trialEnd.AddDays(-1)));
        Assert.Equal(0, SubscriptionEngine.GetTrialDaysRemaining(trialEnd, trialEnd.AddMinutes(1)));
    }
}
