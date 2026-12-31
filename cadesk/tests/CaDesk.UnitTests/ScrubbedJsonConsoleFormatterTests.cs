using System.Text.Json;
using CaDesk.Api.Observability;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CaDesk.UnitTests;

/// <summary>Sprint 77.4: personal data must not reach the log store, whichever part of the log entry it is in.</summary>
public sealed class ScrubbedJsonConsoleFormatterTests
{
    private const string Pan = "ABCDE1234F", Email = "client@firm.in", Phone = "9876543210", Aadhaar = "2345 6789 0123";

    private static string Format(IReadOnlyList<KeyValuePair<string, object?>> state, string message, Exception? ex = null, params object[] scopes)
    {
        var scopeProvider = new LoggerExternalScopeProvider();
        foreach (var s in scopes) scopeProvider.Push(s);
        var output = new StringWriter();
        var entry = new LogEntry<IReadOnlyList<KeyValuePair<string, object?>>>(
            LogLevel.Error, "CaDesk.Test", new EventId(7), state, ex, (_, _) => message);
        new ScrubbedJsonConsoleFormatter().Write(entry, scopeProvider, output);
        return output.ToString();
    }

    [Fact]
    public void Message_state_exception_and_scopes_are_all_scrubbed()
    {
        var line = Format(
            [new("Pan", Pan), new("Emails", new[] { Email }), new("Status", 500), new("Missing", null)],
            $"Failed for {Pan}",
            new InvalidOperationException($"outer {Phone}", new ArgumentException($"inner {Aadhaar}")),
            $"scope {Email}", new Dictionary<string, object?> { ["Path"] = $"/api/clients/{Phone}" });

        foreach (var secret in new[] { Pan, Email, Phone, Aadhaar }) Assert.DoesNotContain(secret, line);

        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        Assert.Equal("Failed for [REDACTED_PAN]", root.GetProperty("Message").GetString());
        Assert.Equal("Error", root.GetProperty("LogLevel").GetString());
        Assert.Equal("500", root.GetProperty("State").GetProperty("Status").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("State").GetProperty("Missing").ValueKind);
        Assert.Equal(2, root.GetProperty("Scopes").GetArrayLength());
    }

    [Fact]
    public void Error_reference_and_ids_stay_searchable_and_each_entry_is_one_line()
    {
        var firm = Guid.Parse("01950a20-1234-7000-8000-000000000001");
        var line = Format([new("FirmId", firm)], $"Unhandled X\non GET / [error E-00ABCD1234] [firm {firm}]");

        Assert.Contains("[error E-00ABCD1234]", line);
        Assert.Contains(firm.ToString(), line);
        Assert.Single(line.TrimEnd().Split('\n'));
    }
}
