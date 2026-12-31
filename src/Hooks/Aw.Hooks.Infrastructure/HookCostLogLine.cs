using System.Text.Json.Serialization;

namespace Aw.Hooks.Infrastructure;

/// <summary>Serialized JSON row written to 'hook-costs/&lt;sid&gt;.jsonl' (frozen schema v1).</summary>
internal sealed record HookCostLogLine
{
    [JsonPropertyName("v")]
    public int Version { get; init; } = 1;

    [JsonPropertyName("ts")]
    public long? Timestamp { get; init; }

    [JsonPropertyName("hook")]
    public required string Hook { get; init; }

    [JsonPropertyName("hv")]
    public string? HookVersion { get; init; }

    [JsonPropertyName("provider")]
    public required string Provider { get; init; }

    [JsonPropertyName("event")]
    public string? Event { get; init; }

    [JsonPropertyName("sid")]
    public string? SessionId { get; init; }

    [JsonPropertyName("rc")]
    public int? ExitCode { get; init; }

    [JsonPropertyName("us")]
    public long? ElapsedMicroseconds { get; init; }

    [JsonPropertyName("out")]
    public long? OutputBytes { get; init; }

    [JsonPropertyName("err")]
    public long? ErrorBytes { get; init; }

    [JsonPropertyName("call")]
    public string? Call { get; init; }

    [JsonPropertyName("skip")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Skip { get; init; }

    [JsonPropertyName("wd")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Watchdog { get; init; }
}
