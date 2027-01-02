using System.Text.Json.Serialization;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>One entry of 'supported_reasoning_levels' in 'codex debug models'.</summary>
internal sealed record CodexReasoningLevelRow
{
    [JsonPropertyName("effort")]
    public string? Effort { get; init; }
}
