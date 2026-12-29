using CaDesk.Api.Auth;
using CaDesk.Application.Subscriptions;
using CaDesk.Domain.Subscriptions;
using CaDesk.Infrastructure.Persistence;

namespace CaDesk.Api.Subscriptions;

/// <summary>
/// Dispatches CaDesk platform subscription GST tax invoice PDFs and 7/3/1-day trial-ending
/// reminder emails to active partner contacts using owner-level lookups.
/// </summary>
public sealed class SubscriptionNotifier(
    PlatformDb platform,
    TransactionalEmailSender emails,
    ILogger<SubscriptionNotifier> log) : ISubscriptionNotifier
{
    public async Task SendSubscriptionInvoicePaidAsync(
        Guid firmId, string firmName, SubscriptionInvoice invoice, byte[] pdfBytes, CancellationToken ct)
    {
        var recipients = await platform.PartnerEmailsAsync(firmId, ct);
        if (recipients.Count == 0)
        {
            log.LogWarning("No active partner email found for firm {FirmId} when sending invoice {InvoiceNumber}",
                firmId, invoice.InvoiceNumber);
            return;
        }

        var fileName = SubscriptionInvoicePdf.FileName(invoice.InvoiceNumber);
        foreach (var recipient in recipients)
        {
            await emails.SendSubscriptionInvoiceAsync(
                recipient,
                firmName,
                invoice.InvoiceNumber,
                invoice.PlanTier,
                invoice.TotalAmount,
                fileName,
                pdfBytes,
                ct);
        }
    }

    public async Task SendTrialExpiryReminderAsync(
        Guid firmId, string firmName, int daysRemaining, DateTime trialEndsAt, CancellationToken ct)
    {
        var recipients = await platform.PartnerEmailsAsync(firmId, ct);
        if (recipients.Count == 0)
        {
            log.LogWarning("No active partner email found for firm {FirmId} when sending {Days}d trial reminder",
                firmId, daysRemaining);
            return;
        }

        foreach (var recipient in recipients)
        {
            await emails.SendTrialExpiryReminderAsync(recipient, firmName, daysRemaining, trialEndsAt, ct);
        }
    }
}
