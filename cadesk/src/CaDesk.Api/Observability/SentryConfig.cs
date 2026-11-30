using System.Reflection;
using Sentry;
using Sentry.AspNetCore;

namespace CaDesk.Api.Observability;

/// <summary>
/// Configures Sentry / GlitchTip error tracking with strict PII scrubbing for Indian tax/identity
/// numbers and contact fields (Sprint 75.2). Works identically with Sentry SaaS or self-hosted GlitchTip.
/// </summary>
public static class SentryConfig
{
    public static void Configure(SentryAspNetCoreOptions options, IConfiguration config, IHostEnvironment env)
    {
        options.Dsn = config["Sentry:Dsn"] ?? string.Empty;
        options.Environment = env.EnvironmentName;
        options.Release = typeof(SentryConfig).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(SentryConfig).Assembly.GetName().Version?.ToString()
            ?? "1.0.0";
        options.SendDefaultPii = false;
        options.MaxRequestBodySize = Sentry.Extensibility.RequestSize.None;
        options.TracesSampleRate = config.GetValue("Sentry:TracesSampleRate", 0.0);
        options.AttachStacktrace = true;
        options.SetBeforeSend((sentryEvent, _) => ScrubEvent(sentryEvent));
    }

    public static SentryEvent ScrubEvent(SentryEvent sentryEvent)
    {
        if (sentryEvent.Message is { } msg)
        {
            msg.Message = PiiScrubber.Scrub(msg.Message);
            msg.Formatted = PiiScrubber.Scrub(msg.Formatted);
        }

        if (sentryEvent.SentryExceptions is not null)
        {
            foreach (var ex in sentryEvent.SentryExceptions)
            {
                if (!string.IsNullOrEmpty(ex.Value))
                    ex.Value = PiiScrubber.Scrub(ex.Value);
            }
        }

        if (sentryEvent.Request is { } req)
        {
            req.Data = null;
            req.Cookies = null;
            req.QueryString = string.IsNullOrEmpty(req.QueryString) ? req.QueryString : PiiScrubber.Scrub(req.QueryString);
            req.Url = string.IsNullOrEmpty(req.Url) ? req.Url : PiiScrubber.Scrub(req.Url);

            if (req.Headers is { Count: > 0 })
            {
                foreach (var k in req.Headers.Keys.ToList())
                {
                    if (k.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("Cookie", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("X-Api-Key", StringComparison.OrdinalIgnoreCase))
                    {
                        req.Headers[k] = "[REDACTED]";
                    }
                    else
                    {
                        req.Headers[k] = PiiScrubber.Scrub(req.Headers[k]);
                    }
                }
            }
        }

        if (sentryEvent.User is { } user)
        {
            user.Email = null;
            user.Username = null;
            user.IpAddress = null;
            user.Other.Clear();
        }

        foreach (var k in sentryEvent.Extra.Keys.ToList())
        {
            if (sentryEvent.Extra[k] is string s)
                sentryEvent.SetExtra(k, PiiScrubber.Scrub(s));
        }

        return sentryEvent;
    }
}
