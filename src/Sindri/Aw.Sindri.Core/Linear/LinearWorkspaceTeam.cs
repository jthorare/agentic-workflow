using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Linear;

/// <summary>A picked team in the workspace's lookups, with what its filters offer.</summary>
/// <param name="Uuid">Linear's id for the team; null for a team never synced.</param>
/// <param name="Key">The team's key, 'ENG': what the issue list's team filter takes.</param>
/// <param name="Name">The team's name; null for a team never synced.</param>
/// <param name="SyncedAt">When the team's lists were last stored; null before the first sync.</param>
/// <param name="States">The states, in board order.</param>
/// <param name="Members">The members, the ones who left included.</param>
/// <param name="Labels">The labels.</param>
/// <param name="Cycles">The cycles.</param>
public sealed record LinearWorkspaceTeam(
    [property: JsonPropertyName("id")] string? Uuid,
    string Key,
    string? Name,
    DateTimeOffset? SyncedAt,
    IReadOnlyList<LinearStateOption> States,
    IReadOnlyList<LinearMemberOption> Members,
    IReadOnlyList<LinearLabelOption> Labels,
    IReadOnlyList<LinearCycleOption> Cycles);
