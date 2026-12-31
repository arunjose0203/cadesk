using System.Collections;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace CaDesk.Api.Observability;

/// <summary>
/// Production console log format (Sprint 77.4). One JSON object per line with the same property names as the
/// built-in JSON formatter (Promtail and the alerts read LogLevel and Message), but every text value goes through
/// <see cref="PiiScrubber"/> first, so PAN, Aadhaar, GSTIN, phone and email never reach the 180-day log store.
/// </summary>
public sealed class ScrubbedJsonConsoleFormatter(TimeProvider? clock = null) : ConsoleFormatter(FormatterName)
{
    public const string FormatterName = "json-scrubbed";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
    {
        var message = logEntry.Formatter?.Invoke(logEntry.State, logEntry.Exception);
        if (message is null && logEntry.Exception is null) return;

        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("Timestamp", _clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
            json.WriteNumber("EventId", logEntry.EventId.Id);
            json.WriteString("LogLevel", logEntry.LogLevel.ToString());
            json.WriteString("Category", logEntry.Category);
            json.WriteString("Message", PiiScrubber.Scrub(message));
            if (logEntry.Exception is { } ex) json.WriteString("Exception", PiiScrubber.Scrub(ex.ToString()));

            if (logEntry.State is IEnumerable<KeyValuePair<string, object?>> state)
            {
                json.WriteStartObject("State");
                WritePairs(json, state);
                json.WriteEndObject();
            }

            if (scopeProvider is not null)
            {
                json.WriteStartArray("Scopes");
                scopeProvider.ForEachScope(static (scope, w) =>
                {
                    if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                    {
                        w.WriteStartObject();
                        WritePairs(w, pairs);
                        w.WriteEndObject();
                    }
                    else w.WriteStringValue(PiiScrubber.Scrub(Text(scope)));
                }, json);
                json.WriteEndArray();
            }
            json.WriteEndObject();
        }
        textWriter.WriteLine(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    private static void WritePairs(Utf8JsonWriter json, IEnumerable<KeyValuePair<string, object?>> pairs)
    {
        foreach (var (key, value) in pairs)
        {
            if (value is null) json.WriteNull(key);
            else json.WriteString(key, PiiScrubber.Scrub(Text(value)));
        }
    }

    /// <summary>Lists are spelled out, as they are in the message, so nothing hides behind a type name.</summary>
    private static string? Text(object? value) => value switch
    {
        string s => s,
        IEnumerable list => string.Join(", ", list.Cast<object?>()),
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value?.ToString(),
    };
}
