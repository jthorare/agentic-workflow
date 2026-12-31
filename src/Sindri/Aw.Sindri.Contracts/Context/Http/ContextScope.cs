using System.Text.Json;
using Aw.Sindri.Contracts.Boards.Http;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>What a facade call runs against: the approved profile's context section and repos, and who asks.</summary>
/// <param name="Settings">The profile's 'context:' section, or null when it has none.</param>
/// <param name="Repos">The profile's repos (name and checkout path).</param>
/// <param name="Caller">The caller.</param>
/// <param name="SyncConfigured">True when the host runs an intent sync (Sindri: the profile names context-sync), so an unmatched item key is explained by the state, not by a missing service.</param>
public sealed record ContextScope(JsonElement? Settings, IReadOnlyList<ContextRepo> Repos, ContextCaller Caller, bool SyncConfigured = false)
{
    public string? Job { get; init; }
    public bool OmitPages { get; init; }
    public IReadOnlyList<string> LeftOut { get; init; } = [];
}
