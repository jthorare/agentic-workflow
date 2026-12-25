using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Projects.Cards;

/// <summary>One part of the freshness line (projects page spec §3.1): "Linear synced 4 min ago".</summary>
/// <param name="Source">The source id ('linear', 'github', or 'context' when Context itself failed).</param>
/// <param name="State">ok, syncing, failing.</param>
/// <param name="Text">The sentence part, such as "synced 4 min ago" or "isn't connected" (never carries an error code).</param>
/// <param name="At">When it last synced, or null.</param>
public sealed record ProjectFreshnessRow(string Source, ProjectFreshnessState State, string Text, DateTimeOffset? At)
{
    /// <summary>The source's failure code, for a tooltip; null when the source did not fail.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Code { get; init; }

    /// <summary>True when reconnecting or signing in again is the fix for this failure.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Reconnect { get; init; }
}
