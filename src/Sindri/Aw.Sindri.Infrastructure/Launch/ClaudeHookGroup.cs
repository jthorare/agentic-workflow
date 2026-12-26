using System.Text.Json.Serialization;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>One group of hook commands.</summary>
/// <param name="Hooks">The commands.</param>
internal sealed record ClaudeHookGroup(IReadOnlyList<ClaudeHookCommand> Hooks)
{
    /// <summary>What the group runs for, or absent for every time.</summary>
    [JsonPropertyName("matcher")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Matcher { get; init; }
}
