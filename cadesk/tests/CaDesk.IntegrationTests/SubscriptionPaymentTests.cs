using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CaDesk.Application.Abstractions;
using CaDesk.Application.Billing;
using CaDesk.Application.Subscriptions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CaDesk.IntegrationTests;

/// <summary>Sprint 78.1: what may and may not turn a plan on, against real PostgreSQL with a stand-in for Razorpay.</summary>
public sealed class SubscriptionPaymentTests : IClassFixture<ApiFactory>, IDisposable
{
    private const string Secret = "whsec_subscription_tests";
    private const long GrowthMonthlyPaise = 589882; // 4,999 + 18% GST

    private readonly ApiFactory _api;
    private readonly FakeRazorpay _razorpay = new();
    private readonly WebApplicationFactory<Program> _factory;

    public SubscriptionPaymentTests(ApiFactory api)
    {
        _api = api;
        _factory = api.WithWebHostBuilder(b =>
        {
            b.UseSetting("Subscriptions:Razorpay:KeyId", "rzp_test_abc");
            b.UseSetting("Subscriptions:Razorpay:KeySecret", "secret");
            b.UseSetting("Subscriptions:Razorpay:WebhookSecret", Secret);
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IRazorpayClient>();
                s.AddSingleton<IRazorpayClient>(_razorpay);
            });
        });
    }

    public void Dispose() => _factory.Dispose();

    private sealed class FakeRazorpay : IRazorpayClient
    {
        public ConcurrentDictionary<string, PaymentLinkState> Links { get; } = new();
        public bool Down { get; set; }

        public Task<PaymentLinkCreated> CreatePaymentLinkAsync(RazorpayCredentials c, PaymentLinkRequest r, CancellationToken ct)
        {
            if (Down) throw new BusinessRuleException("Razorpay rejected the key ID or key secret.", 502);
            var id = $"plink_{Guid.NewGuid():N}"[..24];
            Links[id] = new PaymentLinkState(id, "created", 0, "INR", null, null, null);
            return Task.FromResult(new PaymentLinkCreated(id, $"https://rzp.io/i/{id}", "created"));
        }

        public Task<PaymentLinkState> FetchPaymentLinkAsync(RazorpayCredentials c, string linkId, CancellationToken ct) => Task.FromResult(Links[linkId]);

        public void Pay(string linkId, long paise, string currency = "INR") =>
            Links[linkId] = new PaymentLinkState(linkId, "paid", paise, currency, $"pay_{Guid.NewGuid():N}"[..20], "upi", DateTimeOffset.UtcNow);
    }

    private HttpClient As(SignedUp firm)
    {
        var c = _factory.CreateClient();
        c.DefaultRequestHeaders.Authorization = new("Bearer", firm.AccessToken);
        return c;
    }

    private static async Task<UpgradePlanResponseDto> Order(HttpClient http, string tier = "GROWTH")
    {
        var res = await http.PostAsJsonAsync("/api/subscriptions/upgrade", new UpgradePlanRequest(tier, "Monthly", "Razorpay"));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<UpgradePlanResponseDto>())!;
    }

    private static async Task<UpgradePlanResponseDto> Confirm(HttpClient http, Guid? id)
    {
        var res = await http.PostAsync($"/api/subscriptions/invoices/{id}/confirm-payment", null);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<UpgradePlanResponseDto>())!;
    }

    private static async Task<SubscriptionStatusDto> Status(HttpClient http) =>
        (await http.GetFromJsonAsync<SubscriptionStatusDto>("/api/subscriptions/status"))!;

    private static string LinkOf(UpgradePlanResponseDto order) => order.PaymentUrl!.Split('/')[^1];

    private async Task<string> Webhook(PaymentLinkState link)
    {
        var body = JsonSerializer.Serialize(new
        {
            @event = "payment_link.paid",
            payload = new
            {
                payment_link = new { entity = new { id = link.LinkId, status = "paid", amount_paid = link.AmountPaidPaise, currency = link.Currency } },
                payment = new { entity = new { id = link.PaymentId, amount = link.AmountPaidPaise, currency = link.Currency, method = "upi" } },
            },
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/subscriptions/webhooks/razorpay") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add("X-Razorpay-Signature", Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(body))));
        var res = await _factory.CreateClient().SendAsync(req);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("outcome").GetString()!;
    }

    [Fact]
    public async Task Checking_with_razorpay_turns_the_plan_on_without_a_webhook()
    {
        var http = As(await _api.SignUpAsync("Pay Confirm", plan: "STARTER"));
        var order = await Order(http);
        Assert.Equal("CheckoutReady", (await Confirm(http, order.InvoiceId)).Status);
        Assert.Equal("STARTER", (await Status(http)).PlanTier);

        _razorpay.Pay(LinkOf(order), GrowthMonthlyPaise);
        Assert.Equal("Paid", (await Confirm(http, order.InvoiceId)).Status);
        var status = await Status(http);
        Assert.Equal(("GROWTH", "Active", true), (status.PlanTier, status.Status, status.PaymentTestMode));
    }

    [Theory]
    [InlineData(100, "INR")]
    [InlineData(0, "INR")]
    [InlineData(GrowthMonthlyPaise + 1, "INR")]
    [InlineData(GrowthMonthlyPaise, "USD")]
    [InlineData(GrowthMonthlyPaise, null)]
    public async Task A_payment_that_does_not_match_changes_nothing(long paise, string? currency)
    {
        var http = As(await _api.SignUpAsync("Pay Mismatch", plan: "STARTER"));
        var order = await Order(http);
        _razorpay.Pay(LinkOf(order), paise, currency!);
        Assert.Equal("CheckoutReady", (await Confirm(http, order.InvoiceId)).Status);
        Assert.Equal("Ignored", await Webhook(_razorpay.Links[LinkOf(order)]));
        Assert.Equal("STARTER", (await Status(http)).PlanTier);
    }

    [Fact]
    public async Task Webhook_and_page_check_together_count_once()
    {
        var http = As(await _api.SignUpAsync("Pay Race", plan: "STARTER"));
        var order = await Order(http);
        _razorpay.Pay(LinkOf(order), GrowthMonthlyPaise);
        var link = _razorpay.Links[LinkOf(order)];

        var hooks = Enumerable.Range(0, 4).Select(_ => Webhook(link)).ToArray();
        await Task.WhenAll(hooks.Cast<Task>().Concat(Enumerable.Range(0, 4).Select(_ => (Task)Confirm(http, order.InvoiceId))));
        Assert.True(hooks.Count(h => h.Result == "Recorded") <= 1);
        var end = (await Status(http)).CurrentPeriodEnd;
        Assert.InRange(end, DateTime.UtcNow.AddDays(27), DateTime.UtcNow.AddDays(32));
    }

    [Fact]
    public async Task Renewing_early_keeps_the_days_already_paid_for()
    {
        var http = As(await _api.SignUpAsync("Pay Renew", plan: "STARTER"));
        var first = await Order(http);
        _razorpay.Pay(LinkOf(first), GrowthMonthlyPaise);
        await Confirm(http, first.InvoiceId);
        var end = (await Status(http)).CurrentPeriodEnd;

        var second = await Order(http);
        Assert.NotEqual(first.InvoiceId, second.InvoiceId);
        _razorpay.Pay(LinkOf(second), GrowthMonthlyPaise);
        await Confirm(http, second.InvoiceId);
        Assert.Equal(end.AddMonths(1), (await Status(http)).CurrentPeriodEnd);
    }

    [Fact]
    public async Task Clicking_again_returns_the_same_order_and_notices_if_it_was_paid()
    {
        var http = As(await _api.SignUpAsync("Pay Twice", plan: "STARTER"));
        var first = await Order(http);
        var again = await Order(http);
        Assert.Equal((first.InvoiceId, first.PaymentUrl), (again.InvoiceId, again.PaymentUrl));

        _razorpay.Pay(LinkOf(first), GrowthMonthlyPaise);
        var paid = await Order(http);
        Assert.Equal((first.InvoiceId, "Paid"), (paid.InvoiceId, paid.Status));
        Assert.Single((await http.GetFromJsonAsync<List<SubscriptionInvoiceDto>>("/api/subscriptions/invoices"))!);
    }

    [Fact]
    public async Task An_expired_link_is_replaced_and_a_failed_one_is_retried_on_the_same_order()
    {
        var http = As(await _api.SignUpAsync("Pay Expired", plan: "STARTER"));
        _razorpay.Down = true;
        var failed = await http.PostAsJsonAsync("/api/subscriptions/upgrade", new UpgradePlanRequest("GROWTH", "Monthly", "Razorpay"));
        Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
        Assert.DoesNotContain("key secret", await failed.Content.ReadAsStringAsync());
        _razorpay.Down = false;

        var first = await Order(http);
        Assert.Single((await http.GetFromJsonAsync<List<SubscriptionInvoiceDto>>("/api/subscriptions/invoices"))!);
        _razorpay.Links[LinkOf(first)] = _razorpay.Links[LinkOf(first)] with { Status = "expired" };
        var second = await Order(http);
        Assert.NotEqual(first.PaymentUrl, second.PaymentUrl);
    }

    [Fact]
    public async Task Another_firm_cannot_check_or_see_the_order()
    {
        var order = await Order(As(await _api.SignUpAsync("Pay Owner", plan: "STARTER")));
        var other = As(await _api.SignUpAsync("Pay Other", plan: "STARTER"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/subscriptions/invoices/{order.InvoiceId}/confirm-payment", null)).StatusCode);
    }

    [Fact]
    public async Task Payment_from_a_suspended_firm_is_recorded_but_does_not_lift_the_suspension()
    {
        var firm = await _api.SignUpAsync("Pay Suspended", plan: "STARTER");
        var order = await Order(As(firm));
        _razorpay.Pay(LinkOf(order), GrowthMonthlyPaise);

        await using var conn = new Npgsql.NpgsqlConnection(ApiFactory.OwnerCs);
        await conn.OpenAsync();
        await using (var suspend = new Npgsql.NpgsqlCommand("update firms set status = 'suspended' where id = @f", conn))
        {
            suspend.Parameters.AddWithValue("f", firm.FirmId);
            await suspend.ExecuteNonQueryAsync();
        }
        Assert.Equal("Recorded", await Webhook(_razorpay.Links[LinkOf(order)]));
        await using var check = new Npgsql.NpgsqlCommand(
            "select f.status || '/' || i.payment_status from firms f join subscription_invoices i on i.firm_id = f.id where f.id = @f", conn);
        check.Parameters.AddWithValue("f", firm.FirmId);
        Assert.Equal("suspended/Paid", (string?)await check.ExecuteScalarAsync());
    }
}
