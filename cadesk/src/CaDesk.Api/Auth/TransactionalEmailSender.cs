using System.Collections.Concurrent;
using CaDesk.Application.Notifications;
using CaDesk.Domain.Notifications;

namespace CaDesk.Api.Auth;

public sealed record DevEmailMessage(
    Guid Id,
    string To,
    string Subject,
    string Body,
    string? ActionUrl,
    string? Token,
    DateTime SentAt,
    IReadOnlyList<string>? AttachmentNames = null);

/// <summary>
/// Registered ONLY in Development/Testing when Notifications:Email:Mode is "Log".
/// Holds recently dispatched transactional emails in memory so automated integration and
/// Playwright tests can follow real reset/verification links without exposing tokens in API JSON.
/// </summary>
public sealed class DevEmailMailbox
{
    private readonly ConcurrentQueue<DevEmailMessage> _messages = new();

    public void Add(DevEmailMessage msg)
    {
        _messages.Enqueue(msg);
        while (_messages.Count > 200) _messages.TryDequeue(out _);
    }

    public IReadOnlyList<DevEmailMessage> ForRecipient(string? email)
    {
        var list = _messages.ToArray();
        if (string.IsNullOrWhiteSpace(email)) return list.Reverse().ToList();
        return list
            .Where(m => string.Equals(m.To, email.Trim(), StringComparison.OrdinalIgnoreCase))
            .Reverse()
            .ToList();
    }

    public void Clear()
    {
        while (_messages.TryDequeue(out _)) { }
    }
}

/// <summary>
/// Thread-safe per-email/per-key fixed/sliding window rate limiter driven by <see cref="TimeProvider"/>
/// so forgot-password and resend-verification requests are throttled cleanly without leaking account existence.
/// </summary>
public sealed class PerEmailTokenLimiter(TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _buckets = new(StringComparer.OrdinalIgnoreCase);

    public bool TryAcquire(string kind, string key, int maxAttempts, TimeSpan window)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var bucketKey = $"{kind}:{key.Trim().ToLowerInvariant()}";
        var q = _buckets.GetOrAdd(bucketKey, _ => new Queue<DateTime>());
        lock (q)
        {
            while (q.Count > 0 && now - q.Peek() >= window) q.Dequeue();
            if (q.Count >= maxAttempts) return false;
            q.Enqueue(now);
            return true;
        }
    }
}

/// <summary>
/// Sends time-critical authentication emails (password reset, email verification, MFA reset)
/// immediately via the configured email <see cref="INotificationChannel"/>.
/// </summary>
public sealed class TransactionalEmailSender(
    IEnumerable<INotificationChannel> channels,
    IConfiguration config,
    IHttpContextAccessor http,
    TimeProvider clock,
    ILogger<TransactionalEmailSender> log,
    DevEmailMailbox? devMailbox = null)
{
    public string ResolveBaseUrl()
    {
        var configured = config["App:PublicBaseUrl"]?.Trim();
        if (!string.IsNullOrEmpty(configured)) return configured.TrimEnd('/');

        var req = http.HttpContext?.Request;
        if (req is not null)
        {
            var origin = req.Headers.Origin.ToString().Trim();
            if (Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
                && (originUri.Scheme is "http" or "https"))
            {
                return origin.TrimEnd('/');
            }

            if (req.Host.HasValue)
                return $"{req.Scheme}://{req.Host.Value}".TrimEnd('/');
        }

        return "https://app.cadesk.in";
    }

    public Task SendPasswordResetAsync(string toEmail, string firmName, string rawToken, CancellationToken ct)
    {
        var url = $"{ResolveBaseUrl()}/?reset={Uri.EscapeDataString(rawToken)}";
        var subject = $"Reset your CaDesk password ({firmName})";
        var body =
            $"We received a request to reset the password for your {firmName} account on CaDesk.\n\n" +
            $"Use this single-use link within 30 minutes:\n{url}\n\n" +
            "If you did not request a password reset, you can ignore this message — your password has not been changed.";
        return SendInternalAsync(toEmail, subject, body, url, rawToken, ct);
    }

    public Task SendEmailVerificationAsync(string toEmail, string firmName, string rawToken, CancellationToken ct)
    {
        var url = $"{ResolveBaseUrl()}/?verify={Uri.EscapeDataString(rawToken)}";
        var subject = $"Verify your email for {firmName} on CaDesk";
        var body =
            $"Welcome to CaDesk. Verify your email address for {firmName} to unlock team invitations and bulk client imports:\n\n" +
            $"{url}\n\n" +
            "This link is valid for 24 hours and can only be used once.";
        return SendInternalAsync(toEmail, subject, body, url, rawToken, ct);
    }

    public Task SendMfaResetNoticeAsync(string toEmail, string firmName, string resetBy, CancellationToken ct)
    {
        var url = $"{ResolveBaseUrl()}/?auth=signin";
        var subject = $"Two-step sign-in was reset for your {firmName} account";
        var body =
            $"A partner ({resetBy}) cleared two-step sign-in (authenticator MFA) on your {firmName} CaDesk account.\n\n" +
            $"Sign in at {url} to set up a new authenticator device if required.\n\n" +
            "If you did not expect this change, contact a firm partner immediately.";
        return SendInternalAsync(toEmail, subject, body, url, token: null, ct);
    }

    /// <summary>Sprint 77.3: sent to every partner when the firm's account is closed.</summary>
    public Task SendFirmClosedAsync(string toEmail, string firmName, DateTime deletionDueAt, CancellationToken ct)
    {
        var subject = $"Your CaDesk account for {firmName} has been closed";
        var body =
            $"The CaDesk account for {firmName} was closed and nobody in the firm can sign in any more.\n\n" +
            $"All of the firm's data and documents will be permanently deleted on {deletionDueAt:dd MMM yyyy} (UTC).\n" +
            "If you have not downloaded the firm's data export yet, or the account was closed by mistake, " +
            "reply to this email or contact CaDesk support before that date.";
        return SendInternalAsync(toEmail, subject, body, actionUrl: null, token: null, ct);
    }

    /// <summary>Sprint 77.3: confirmation that a closed firm's data has been erased.</summary>
    public Task SendFirmDeletedAsync(string toEmail, string firmName, DateTime deletedAt, int documents, CancellationToken ct)
    {
        var subject = $"{firmName}: your data has been deleted from CaDesk";
        var body =
            $"As promised when the account was closed, CaDesk deleted all data belonging to {firmName} " +
            $"on {deletedAt:dd MMM yyyy HH:mm} (UTC), including {documents} stored document file(s).\n\n" +
            "Encrypted backups that still contain the data expire on their normal schedule and are not restored.\n" +
            "Records the law requires you to keep must be kept from the export you downloaded.";
        return SendInternalAsync(toEmail, subject, body, actionUrl: null, token: null, ct);
    }

    /// <summary>Sprint 78.2: sends the GST tax invoice PDF receipt after verified subscription payment.</summary>
    public Task SendSubscriptionInvoiceAsync(string toEmail, string firmName, string invoiceNumber, string planTier,
        decimal totalAmount, string fileName, byte[] pdfBytes, CancellationToken ct)
    {
        var subject = $"CaDesk GST Tax Invoice {invoiceNumber} ({planTier})";
        var body =
            $"Thank you for subscribing to CaDesk ({firmName}).\n\n" +
            $"Plan: {planTier}\nInvoice Number: {invoiceNumber}\nTotal Paid (incl. 18% GST): INR {totalAmount:N2}\n\n" +
            "Your official SAC 998311 GST Tax Invoice PDF is attached.";
        var attachments = new[] { new NotificationAttachment(fileName, "application/pdf", pdfBytes) };
        return SendInternalAsync(toEmail, subject, body, actionUrl: null, token: null, ct, attachments);
    }

    /// <summary>Sprint 78.3: trial expiry warning at 7, 3, and 1 days remaining.</summary>
    public Task SendTrialExpiryReminderAsync(string toEmail, string firmName, int daysRemaining, DateTime trialEndsAt, CancellationToken ct)
    {
        var url = $"{ResolveBaseUrl()}/?page=subscriptions";
        var subject = daysRemaining <= 1
            ? $"Action needed: Your CaDesk trial for {firmName} ends tomorrow"
            : $"Your CaDesk free trial for {firmName} ends in {daysRemaining} days";
        var body =
            $"Hello {firmName},\n\n" +
            $"Your 14-day free trial on CaDesk ends on {trialEndsAt:dd MMM yyyy}.\n" +
            "Choose a plan under Plan & Billing to keep creating and editing work without interruption " +
            "(even if a trial ends, your existing data stays readable and exportable).\n\n" +
            $"Upgrade or manage billing: {url}";
        return SendInternalAsync(toEmail, subject, body, url, token: null, ct);
    }

    private async Task SendInternalAsync(string toEmail, string subject, string body, string? actionUrl, string? token,
        CancellationToken ct, IReadOnlyList<NotificationAttachment>? attachments = null)
    {
        var id = Guid.CreateVersion7();
        var attachmentNames = attachments?.Select(a => a.FileName).ToArray();
        devMailbox?.Add(new DevEmailMessage(id, toEmail, subject, body, actionUrl, token, clock.GetUtcNow().UtcDateTime, attachmentNames));

        var emailChannel = channels.FirstOrDefault(c => string.Equals(c.Channel, Channels.Email, StringComparison.OrdinalIgnoreCase));
        if (emailChannel is null)
        {
            log.LogWarning("No email notification channel is configured; skipped sending '{Subject}' to {To}", subject, toEmail);
            return;
        }

        try
        {
            var result = await emailChannel.SendAsync(
                new OutgoingMessage(id, toEmail, subject, body, ReplyTo: null, FromName: "CaDesk",
                    WaTemplate: null, WaValues: [], WaLanguage: null, WaPhoneNumberId: null, WaToken: null,
                    Attachments: attachments),
                ct);
            if (!result.Ok)
                log.LogWarning("Transactional email '{Subject}' to {To} reported error: {Error}", subject, toEmail, result.Error);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Failed to dispatch transactional email '{Subject}' to {To}", subject, toEmail);
        }
    }
}
