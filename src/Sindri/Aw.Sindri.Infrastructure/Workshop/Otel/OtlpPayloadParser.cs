using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>
/// Converts decoded OTLP/HTTP JSON trace requests into normalized <see cref="WorkshopSpan"/> records,
/// scrubbing SQL literals via <see cref="WorkshopSqlNormalizer"/> before any span enters the ring buffer.
/// </summary>
internal static class OtlpPayloadParser
{
    private const string DefaultServiceName = "unknown";

    internal static IReadOnlyList<WorkshopSpan> Parse(OtlpWireRequest request)
    {
        if (request.ResourceSpans is not { Count: > 0 } resourceSpans)
        {
            return [];
        }

        var spans = new List<WorkshopSpan>();
        foreach (var resourceSpan in resourceSpans)
        {
            if (resourceSpan is null)
            {
                continue;
            }

            var resourceService = FindString(resourceSpan.Resource?.Attributes, "service.name");
            AppendScopeSpans(resourceSpan.ScopeSpans, resourceService, spans);
            AppendScopeSpans(resourceSpan.InstrumentationLibrarySpans, resourceService, spans);
        }

        return spans;
    }

    private static void AppendScopeSpans(IReadOnlyList<OtlpWireScopeSpan>? scopes, string? resourceService, List<WorkshopSpan> target)
    {
        if (scopes is null)
        {
            return;
        }

        foreach (var scope in scopes)
        {
            if (scope?.Spans is null)
            {
                continue;
            }

            foreach (var wire in scope.Spans)
            {
                if (wire is not null && TryBuildSpan(wire, resourceService) is { } span)
                {
                    target.Add(span);
                }
            }
        }
    }

    private static WorkshopSpan? TryBuildSpan(OtlpWireSpan wire, string? resourceService)
    {
        if (!TryParseTraceId(wire.TraceId, out var traceId) || !TryParseSpanId(wire.SpanId, out var spanId))
        {
            return null;
        }

        OtelSpanId? parentSpanId = TryParseSpanId(wire.ParentSpanId, out var parent) ? parent : null;
        var attrs = wire.Attributes;
        var service = FirstNonBlank(resourceService, FindString(attrs, "service.name")) ?? DefaultServiceName;
        var name = FirstNonBlank(wire.Name) ?? "span";
        var rawSql = FirstNonBlank(FindString(attrs, "db.query.text"), FindString(attrs, "db.statement"));
        var normalizedSql = rawSql is null ? null : NormalizeOrNull(rawSql);
        var method = FirstNonBlank(FindString(attrs, "http.request.method"), FindString(attrs, "http.method"))?.ToUpperInvariant();
        var route = StripQuery(FirstNonBlank(FindString(attrs, "http.route"), FindString(attrs, "url.path"), FindString(attrs, "http.target")));

        return new WorkshopSpan(
            traceId,
            spanId,
            parentSpanId,
            service,
            name,
            ParseUnixNano(wire.StartTimeUnixNano),
            ParseUnixNano(wire.EndTimeUnixNano),
            FirstNonBlank(FindString(attrs, "code.file.path"), FindString(attrs, "code.filepath")),
            FindInt(attrs, "code.line.number") ?? FindInt(attrs, "code.lineno"),
            FirstNonBlank(FindString(attrs, "code.function.name"), FindString(attrs, "code.function")),
            normalizedSql,
            method,
            route);
    }

    private static string? NormalizeOrNull(string rawSql)
    {
        var normalized = WorkshopSqlNormalizer.Normalize(rawSql);
        return normalized.Length == 0 ? null : normalized;
    }

    private static bool TryParseTraceId(string? raw, out OtelTraceId traceId)
    {
        if (OtelTraceId.TryNormalize(raw, out traceId))
        {
            return true;
        }

        return TryDecodeBase64Hex(raw, expectedBytes: 16) is { } hex && OtelTraceId.TryNormalize(hex, out traceId);
    }

    private static bool TryParseSpanId(string? raw, out OtelSpanId spanId)
    {
        if (OtelSpanId.TryNormalize(raw, out spanId))
        {
            return true;
        }

        return TryDecodeBase64Hex(raw, expectedBytes: 8) is { } hex && OtelSpanId.TryNormalize(hex, out spanId);
    }

    private static string? TryDecodeBase64Hex(string? raw, int expectedBytes)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var buffer = new byte[expectedBytes];
        return Convert.TryFromBase64String(raw.Trim(), buffer, out var written) && written == expectedBytes
            ? Convert.ToHexStringLower(buffer)
            : null;
    }

    private static long ParseUnixNano(JsonElement? element)
    {
        if (element is not { } value)
        {
            return 0L;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var numeric))
        {
            return numeric;
        }

        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return 0L;
    }

    private static string? FindString(IReadOnlyList<OtlpWireKeyValue>? attributes, string key)
    {
        if (attributes is null)
        {
            return null;
        }

        foreach (var pair in attributes)
        {
            if (pair is not null && string.Equals(pair.Key, key, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(pair.Value?.StringValue))
            {
                return pair.Value.StringValue.Trim();
            }
        }

        return null;
    }

    private static int? FindInt(IReadOnlyList<OtlpWireKeyValue>? attributes, string key)
    {
        if (attributes is null)
        {
            return null;
        }

        foreach (var pair in attributes)
        {
            if (pair is not null && string.Equals(pair.Key, key, StringComparison.Ordinal) && TryExtractInt(pair.Value) is { } number)
            {
                return number;
            }
        }

        return null;
    }

    private static int? TryExtractInt(OtlpWireAnyValue? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value.IntValue is { } element)
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var numeric))
            {
                return numeric;
            }

            if (element.ValueKind == JsonValueKind.String
                && int.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fromIntString))
            {
                return fromIntString;
            }
        }

        return int.TryParse(value.StringValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fromString)
            ? fromString
            : null;
    }

    private static string? FirstNonBlank(params ReadOnlySpan<string?> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate.Trim();
            }
        }

        return null;
    }

    private static string? StripQuery(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var trimmed = path.Trim();
        var cut = trimmed.IndexOfAny(['?', '#']);
        var clean = cut < 0 ? trimmed : trimmed[..cut];
        return clean.Length == 0 ? null : clean;
    }
}
