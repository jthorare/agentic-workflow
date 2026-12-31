using System.Globalization;
using System.Text;
using Aw.Sindri.Contracts.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// Display row for one correlated X-Ray trace entry. Sanitizes untrusted trace strings by stripping control characters.
/// Ported from Clawban, blood/workshop/xray.blood and blood/screens/workshop/screen.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
/// <param name="Method">Sanitized HTTP method.</param>
/// <param name="Path">Sanitized request path.</param>
/// <param name="StatusText">HTTP status text or 'OTLP' for span-only entries.</param>
/// <param name="DurationText">Formatted duration text.</param>
/// <param name="HandlerText">Formatted handler 'file:line' (and optional function), or empty.</param>
/// <param name="SqlQueries">Sanitized normalized SQL queries.</param>
/// <param name="TraceId">Optional W3C trace id.</param>
internal sealed record WorkshopXrayRow(
    string Method,
    string Path,
    string StatusText,
    string DurationText,
    string HandlerText,
    IReadOnlyList<string> SqlQueries,
    string? TraceId)
{
    private const int MaxTextLength = 300;

    /// <summary>Single-line summary combining method, path, status, and duration.</summary>
    public string HeaderText => $"{Method} {Path} · {StatusText} · {DurationText}";

    /// <summary>True when a handler source location was captured.</summary>
    public bool HasHandler => HandlerText.Length > 0;

    /// <summary>True when one or more normalized SQL queries were captured.</summary>
    public bool HasSql => SqlQueries.Count > 0;

    /// <summary>Maps an untrusted API trace entry into a sanitized display row.</summary>
    /// <param name="entry">The API entry.</param>
    /// <returns>The display row.</returns>
    internal static WorkshopXrayRow From(WorkshopXrayEntryView entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var method = Clean(entry.Method, fallback: "REQ");
        var path = Clean(entry.Path, fallback: "/");
        var status = entry.Status > 0 ? entry.Status.ToString(CultureInfo.InvariantCulture) : "OTLP";
        var duration = string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, entry.DurationMs)} ms");
        var handler = FormatHandler(entry.HandlerFile, entry.HandlerLine, entry.HandlerFunction);
        List<string> sql = [.. (entry.SqlQueries ?? []).Select(static q => Clean(q)).Where(static q => q.Length > 0)];
        var trace = Clean(entry.TraceId);
        return new WorkshopXrayRow(method, path, status, duration, handler, sql, trace.Length == 0 ? null : trace);
    }

    private static string FormatHandler(string? file, int? line, string? function)
    {
        var cleanFile = Clean(file);
        var cleanFn = Clean(function);
        if (cleanFile.Length == 0)
        {
            return cleanFn;
        }

        var location = line is > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{cleanFile}:{line.Value}")
            : cleanFile;
        return cleanFn.Length > 0 ? $"{location} · {cleanFn}" : location;
    }

    private static string Clean(string? value, string fallback = "")
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        // Session responses fence the scrubbed fields. Decode one Workshop fence only for plain-text display.
        const string open = "<untrusted source=\"sindri:workshop\">";
        const string close = "</untrusted>";
        if (value.StartsWith(open, StringComparison.Ordinal) && value.EndsWith(close, StringComparison.Ordinal))
        {
            value = value[open.Length..^close.Length]
                .Replace("&quot;", "\"", StringComparison.Ordinal)
                .Replace("&gt;", ">", StringComparison.Ordinal)
                .Replace("&lt;", "<", StringComparison.Ordinal)
                .Replace("&amp;", "&", StringComparison.Ordinal);
        }

        var builder = new StringBuilder(Math.Min(value.Length, MaxTextLength));
        foreach (var ch in value)
        {
            if (char.IsControl(ch))
            {
                continue;
            }

            _ = builder.Append(ch);
            if (builder.Length >= MaxTextLength)
            {
                break;
            }
        }

        var cleaned = builder.ToString().Trim();
        return cleaned.Length == 0 ? fallback : cleaned;
    }
}
