using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>A W3C OpenTelemetry trace id: 32 lowercase hex digits, not all zeros.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<OtelTraceId>))]
public readonly partial struct OtelTraceId : ITypedId<OtelTraceId, string>
{
    /// <summary>Normalizes a 32-character hex trace id (any case) into a valid <see cref="OtelTraceId"/>.</summary>
    /// <param name="raw">The raw hex string.</param>
    /// <param name="traceId">The normalized id when valid.</param>
    /// <returns>True when valid and non-zero.</returns>
    public static bool TryNormalize(string? raw, out OtelTraceId traceId) =>
        TryFrom(raw?.Trim().ToLowerInvariant(), out traceId);

    private static Validation Validate(string value) =>
        value is { Length: 32 } && value.All(char.IsAsciiHexDigitLower) && value.Any(static c => c != '0')
            ? Validation.Ok
            : Validation.Invalid("OtelTraceId must be 32 lowercase hex digits and not all zeros");
}
