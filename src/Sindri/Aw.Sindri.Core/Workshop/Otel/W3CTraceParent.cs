using System.Diagnostics.CodeAnalysis;

namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>A parsed W3C Trace Context 'traceparent' header ('00-&lt;traceId&gt;-&lt;spanId&gt;-&lt;flags&gt;').</summary>
/// <param name="TraceId">The 32-hex trace identifier.</param>
/// <param name="ParentSpanId">The 16-hex parent span identifier.</param>
/// <param name="TraceFlags">The 2-hex trace flags.</param>
public sealed record W3CTraceParent(OtelTraceId TraceId, OtelSpanId ParentSpanId, string TraceFlags)
{
    /// <summary>Attempts to parse a W3C 'traceparent' header value.</summary>
    /// <param name="header">The raw header value.</param>
    /// <param name="parsed">The parsed value when valid.</param>
    /// <returns>True when <paramref name="header"/> is a valid W3C 'traceparent'.</returns>
    public static bool TryParse(string? header, [NotNullWhen(true)] out W3CTraceParent? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(header))
        {
            return false;
        }

        var parts = header.Trim().Split('-');
        if (parts.Length < 4 || !IsValidVersion(parts[0], parts.Length))
        {
            return false;
        }

        var flags = parts[3].ToLowerInvariant();
        if (flags.Length != 2 || !flags.All(char.IsAsciiHexDigitLower))
        {
            return false;
        }

        if (!OtelTraceId.TryNormalize(parts[1], out var traceId) || !OtelSpanId.TryNormalize(parts[2], out var parentSpanId))
        {
            return false;
        }

        parsed = new W3CTraceParent(traceId, parentSpanId, flags);
        return true;
    }

    /// <summary>Formats this traceparent in canonical lowercase W3C form.</summary>
    /// <returns>The formatted header value.</returns>
    public string Format() => $"00-{TraceId.Value}-{ParentSpanId.Value}-{TraceFlags}";

    private static bool IsValidVersion(string version, int partCount)
    {
        var lower = version.ToLowerInvariant();
        if (lower.Length != 2 || !lower.All(char.IsAsciiHexDigitLower) || string.Equals(lower, "ff", StringComparison.Ordinal))
        {
            return false;
        }

        return !string.Equals(lower, "00", StringComparison.Ordinal) || partCount == 4;
    }
}
