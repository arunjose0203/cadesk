using System.Net;
using System.Net.Http.Json;
using CaDesk.Api.Auth;
using CaDesk.Api.Endpoints;
using CaDesk.Application.BankFeeds;
using CaDesk.Application.Clients;
using CaDesk.Application.ConnectedBanking;
using CaDesk.Domain.ConnectedBanking;
using CaDesk.Domain.Features;
using CaDesk.Api.Users;
using CaDesk.Infrastructure.Configuration;
using Xunit;

namespace CaDesk.IntegrationTests;

/// <summary>Payment batches: prepared by one person, approved by another, paid by the bank, and closed only with its UTRs.</summary>
public class PayoutTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string ApproverPassword = "Approver-password-77";
    private const string Base = "/api/connected-banking/payouts";

    private async Task<(HttpClient Maker, HttpClient Approver, BankAccountDto Account)> FirmAsync(string name)
    {
        var u = await api.SignUpAsync(name);
        var maker = api.WithToken(u.AccessToken);
        foreach (var f in new[] { FeatureKeys.Banking, FeatureKeys.ConnectedBanking })
            (await maker.PostAsJsonAsync($"/api/features/{f}", new SetFeatureRequest(true))).EnsureSuccessStatusCode();
        var role = (await maker.GetFromJsonAsync<List<RoleItem>>("/api/roles"))!.Single(r => r.Name == "Partner").Id;
        var invite = (await (await maker.PostAsJsonAsync("/api/invitations",
            new InviteRequest($"{Guid.NewGuid():N}@staff.example", null, role))).Content.ReadFromJsonAsync<InviteCreated>())!;
        var second = (await (await api.Raw().PostAsJsonAsync("/api/auth/accept-invite",
            new AcceptInviteRequest(invite.InviteToken, "Second Partner", ApproverPassword))).Content.ReadFromJsonAsync<AuthResult>())!;
        var client = (await (await maker.PostAsJsonAsync("/api/clients", new SaveClientRequest(
            null, "Payout Client", null, null, "Company", new() { ["PAN"] = "AABCK1234M" }, null, null, null, null))).Content.ReadFromJsonAsync<ClientDto>())!;
        var account = (await (await maker.PostAsJsonAsync("/api/bank/accounts", new CreateBankAccountRequest(
            client.Id, "Current", "HDFC Bank", "Fort", "00500000765111", "HDFC0000001", "Current", 1_000m, "INR"))).Content.ReadFromJsonAsync<BankAccountDto>())!;
        return (maker, api.WithToken(second.AccessToken!), account);
    }

    private static CreatePayoutBatchRequest Batch(Guid account) => new(account, "Vendors", null, null,
    [
        new(PayoutItemType.VendorInvoice, "=Alpha, Supplies", "001122334455", "ICIC0000001", null, 50_000m, PayoutPaymentMode.Neft, "Inv 101", "INV-101"),
        new(PayoutItemType.VendorInvoice, "Beta Traders", "001122334466", "SBIN0000001", null, 7_500.5m, PayoutPaymentMode.Imps, "Inv 102", null),
    ]);

    private static async Task<T> OkAsync<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>())!;
    }

    [Fact]
    public async Task Approval_NeedsAnotherPersonAndTheirPassword_AndMovesNoMoney()
    {
        var (maker, approver, account) = await FirmAsync("Payout Flow");
        var fraction = Batch(account.Id);
        fraction.Items[0] = fraction.Items[0] with { Amount = 10.005m };
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync(Base, fraction)).StatusCode);
        var batch = await OkAsync<PayoutBatchDto>(await maker.PostAsJsonAsync(Base, Batch(account.Id)));
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsync($"{Base}/{batch.Id}/bank-file", null)).StatusCode); // not approved yet
        (await maker.PostAsync($"{Base}/{batch.Id}/submit", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync($"{Base}/{batch.Id}/authorize", new AuthorizePayoutBatchRequest(ApiFactory.Password, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await approver.PostAsJsonAsync($"{Base}/{batch.Id}/authorize", new AuthorizePayoutBatchRequest("849201", null))).StatusCode);
        var approved = await OkAsync<PayoutBatchDto>(await approver.PostAsJsonAsync($"{Base}/{batch.Id}/authorize", new AuthorizePayoutBatchRequest(ApproverPassword, null)));
        Assert.Equal((PayoutBatchStatus.Authorized, "Password"), (approved.Status, approved.AuthMethod));
        Assert.All(approved.Items, i => Assert.Null(i.UtrNumber));

        var file = await OkAsync<BankFileDto>(await maker.PostAsync($"{Base}/{batch.Id}/bank-file", null));
        var rows = file.Content.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, rows.Length);
        Assert.StartsWith("NEFT,00500000765111,Alpha Supplies,001122334455,ICIC0000001,50000.00,", rows[1]);

        var bad = await maker.PostAsJsonAsync($"{Base}/{batch.Id}/results", new RecordPayoutResultsRequest([new(approved.Items[0].Id, true, "", null)]));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var part = await OkAsync<PayoutBatchDto>(await maker.PostAsJsonAsync($"{Base}/{batch.Id}/results", new RecordPayoutResultsRequest([new(approved.Items[0].Id, true, "HDFCN52026123101", null)])));
        Assert.Equal(PayoutBatchStatus.Processing, part.Status);
        var done = await OkAsync<PayoutBatchDto>(await maker.PostAsJsonAsync($"{Base}/{batch.Id}/results", new RecordPayoutResultsRequest([new(approved.Items[1].Id, false, null, "Account closed")])));
        Assert.Equal(PayoutBatchStatus.Completed, done.Status);
        Assert.Equal([PayoutItemStatus.Failed, PayoutItemStatus.Paid], done.Items.Select(i => i.Status).Order());

        // only an imported bank statement changes the balance
        var after = (await maker.GetFromJsonAsync<List<BankAccountDto>>("/api/bank/accounts"))!.Single(a => a.Id == account.Id);
        Assert.Equal(1_000m, after.CurrentBalance);
    }

    [Fact]
    public async Task TaxChallan_UsesTheMandateFormsAccount_AndIsNotPaidTwice()
    {
        var (maker, _, account) = await FirmAsync("Payout Challan");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5));
        var req = new CreateTaxChallanPayoutRequest(account.Id, PayoutItemType.GstChallan, "32AABCK1234M1Z5", "26123200012345", "GST", "26123200012345", "ABCD0123456", 90_000m, PayoutPaymentMode.Neft, today.AddDays(10));
        var batch = await OkAsync<PayoutBatchDto>(await maker.PostAsJsonAsync($"{Base}/tax-challan", req));
        Assert.Equal(("26123200012345", "ABCD0123456"), (batch.Items[0].BeneficiaryAccountNumber, batch.Items[0].BeneficiaryIfsc));
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync($"{Base}/tax-challan", req)).StatusCode);
        var expired = await maker.PostAsJsonAsync($"{Base}/tax-challan", req with { ChallanReference = "26123200012346", ValidTill = today.AddDays(-1) });
        Assert.Contains("expired", await expired.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RejectedBatch_CannotBeSentAgain_AndTheFakeLiveFeedIsGone()
    {
        var (maker, approver, account) = await FirmAsync("Payout Reject");
        var batch = await OkAsync<PayoutBatchDto>(await maker.PostAsJsonAsync(Base, Batch(account.Id)));
        (await maker.PostAsync($"{Base}/{batch.Id}/submit", null)).EnsureSuccessStatusCode();
        (await approver.PostAsJsonAsync($"{Base}/{batch.Id}/reject", new RejectPayoutBatchRequest("Wrong amount"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsync($"{Base}/{batch.Id}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await maker.PostAsync($"/api/connected-banking/accounts/{account.Id}/sync", null)).StatusCode);
    }
}
