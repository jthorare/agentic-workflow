using System.Text.Json.Serialization;

namespace Aw.Hooks.Infrastructure;

/// <summary>Serialized JSON row written to 'logs/failopen.log'.</summary>
internal sealed record FailOpenLogLine(
    [property: JsonPropertyName("ts")] string Ts,
    [property: JsonPropertyName("event")] string Event,
    [property: JsonPropertyName("hook")] string Hook,
    [property: JsonPropertyName("cause")] string Cause,
    [property: JsonPropertyName("provider")] string Provider);
