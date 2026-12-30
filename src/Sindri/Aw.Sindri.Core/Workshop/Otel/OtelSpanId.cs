using System.Text.Json.Serialization;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>A W3C OpenTelemetry span id: 16 lowercase hex digits, not all zeros.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<OtelSpanId>))]
public readonly partial struct OtelSpanId : ITypedId<OtelSpanId, string>
{
    /// <summary>Normalizes a 16-character hex span id (any case) into a valid <see cref="OtelSpanId"/>.</summary>
    /// <param name="raw">The raw hex string.</param>
    /// <param name="spanId">The normalized id when valid.</param>
    /// <returns>True when valid and non-zero.</returns>
    public static bool TryNormalize(string? raw, out OtelSpanId spanId) =>
        TryFrom(raw?.Trim().ToLowerInvariant(), out spanId);

    private static Validation Validate(string value) =>
        value is { Length: 16 } && value.All(char.IsAsciiHexDigitLower) && value.Any(static c => c != '0')
            ? Validation.Ok
            : Validation.Invalid("OtelSpanId must be 16 lowercase hex digits and not all zeros");
}
