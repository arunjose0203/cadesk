using System.Text;
using System.Text.Json.Nodes;
using CaDesk.Api.Configuration;
using CaDesk.Application.Billing;
using CaDesk.Application.Subscriptions;
using CaDesk.Domain.Subscriptions;

namespace CaDesk.UnitTests;

/// <summary>Sprint 78.1: rules for CaDesk's own subscription payments.</summary>
public class SubscriptionPaymentRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);

    private static FirmSubscription Sub(string tier, string status, DateTime end) =>
        new() { PlanTier = tier, Status = status, CurrentPeriodStart = Now.AddDays(-20), CurrentPeriodEnd = end };

    [Fact]
    public void Renewing_the_same_plan_early_adds_to_the_end()
    {
        var end = Now.AddDays(10);
        Assert.Equal((Now.AddDays(-20), end.AddMonths(1)), SubscriptionPeriods.Next(Sub("GROWTH", "Active", end), "GROWTH", "Monthly", Now));
        Assert.Equal(end.AddYears(1), SubscriptionPeriods.Next(Sub("GROWTH", "Active", end), "GROWTH", "Annual", Now).End);
    }

    [Theory]
    [InlineData("STARTER", "Active", 10)]    // another plan
    [InlineData("GROWTH", "Active", -1)]     // already ended
    [InlineData("GROWTH", "Trialing", 10)]   // still on trial
    public void Anything_else_starts_now(string tier, string status, int endsInDays) =>
        Assert.Equal((Now, Now.AddMonths(1)), SubscriptionPeriods.Next(Sub(tier, status, Now.AddDays(endsInDays)), "GROWTH", "Monthly", Now));

    [Fact]
    public void First_payment_starts_now() => Assert.Equal((Now, Now.AddYears(1)), SubscriptionPeriods.Next(null, "GROWTH", "Annual", Now));

    [Fact]
    public void A_fetched_link_gives_the_captured_payment()
    {
        var s = RazorpayRules.ParseLinkState("""
            {"id":"plink_1","status":"paid","amount":589882,"amount_paid":589882,"currency":"INR","payments":[
              {"payment_id":"pay_bad","amount":589882,"status":"failed","method":"card","created_at":1793000000},
              {"payment_id":"pay_ok","amount":601000,"status":"captured","method":"upi","created_at":"1793000001"}]}
            """)!;
        Assert.Equal(("plink_1", "paid", 589882L, "INR", "pay_ok", "upi"), (s.LinkId, s.Status, s.AmountPaidPaise, s.Currency, s.PaymentId, s.Method));
        Assert.Equal(1793000001, s.PaidAt!.Value.ToUnixTimeSeconds());
    }

    [Theory]
    [InlineData("""{"id":"plink_1","status":"created","amount_paid":0,"currency":"INR","payments":null}""")]
    [InlineData("""{"id":"plink_1","status":"created","amount_paid":0,"currency":"INR","payments":[]}""")]
    [InlineData("""{"id":"plink_1","status":"created"}""")]
    public void An_unpaid_link_has_no_payment(string json)
    {
        var s = RazorpayRules.ParseLinkState(json)!;
        Assert.Null(s.PaymentId);
        Assert.Equal(0, s.AmountPaidPaise);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Broken_replies_are_refused(string json)
    {
        Assert.Null(RazorpayRules.ParseLinkState(json));
        Assert.Null(RazorpayRules.ParseLinkWebhook(json));
    }

    [Fact]
    public void Return_address_is_sent_only_when_given()
    {
        PaymentLinkRequest Req(string? url) => new(100, "r", "d", null, null, null, new Dictionary<string, string>(), url);
        Assert.Null(JsonNode.Parse(RazorpayRules.PaymentLinkJson(Req(null)))!["callback_url"]);
        var body = JsonNode.Parse(RazorpayRules.PaymentLinkJson(Req("https://x.in/?page=subscriptions")))!;
        Assert.Equal("https://x.in/?page=subscriptions", (string?)body["callback_url"]);
        Assert.Equal("get", (string?)body["callback_method"]);
    }

    private static void Guard(bool production, string? key, string? gstin = "32ABCDE1234F1Z5", bool allowTest = false, string? webhook = "whsec") =>
        StartupGuards.ValidateSubscriptionPayments(production, key, "secret", webhook, "Real Name", gstin, "Real address", allowTest);

    [Fact]
    public void Production_refuses_test_keys_unless_allowed_and_needs_real_supplier_details()
    {
        Guard(true, null);
        Guard(true, "rzp_live_abc");
        Guard(true, "rzp_test_abc", allowTest: true);
        Assert.Contains("test card", Assert.Throws<InvalidOperationException>(() => Guard(true, "rzp_test_abc")).Message);
        Assert.Throws<InvalidOperationException>(() => Guard(true, "rzp_live_abc", webhook: ""));
        Assert.Throws<InvalidOperationException>(() => Guard(true, "rzp_live_abc", gstin: ""));
        Assert.Throws<InvalidOperationException>(() => Guard(true, "rzp_live_abc", gstin: SubscriptionBillingOptions.SampleGstin));
        Assert.Throws<InvalidOperationException>(() => Guard(true, "something-else"));
    }

    [Fact]
    public void Development_takes_test_keys_and_refuses_live_ones()
    {
        Guard(false, "rzp_test_abc", gstin: "");
        Assert.Throws<InvalidOperationException>(() => Guard(false, "rzp_live_abc"));
    }

    [Theory]
    [InlineData("Paid", "32ABCDE1234F1Z5", true)]
    [InlineData("Pending", "32ABCDE1234F1Z5", false)]
    [InlineData("Paid", "", false)]
    public void Only_a_paid_invoice_with_supplier_details_is_a_tax_invoice(string status, string gstin, bool tax)
    {
        var supplier = new SubscriptionBillingOptions("Real Name", gstin, "Real address", null, null, null);
        var invoice = new SubscriptionInvoice { InvoiceNumber = "CD/2026-27/0001", PlanTier = "GROWTH", PaymentStatus = status };
        var text = Encoding.ASCII.GetString(SubscriptionInvoicePdf.Render(invoice, "Firm", supplier));
        Assert.Equal(tax, text.Contains("(TAX INVOICE)"));
        Assert.Equal(!tax, text.Contains("(PRO-FORMA INVOICE)"));
        Assert.Equal(tax, SubscriptionInvoicePdf.FileName(invoice, supplier).Contains("Tax-Invoice"));
    }
}
