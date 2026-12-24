using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Missions;

/// <summary>One mission, as a list and a board's strip show it.</summary>
/// <param name="Id">The mission.</param>
/// <param name="Repo">The repo it changes.</param>
/// <param name="Goal">Its goal. It comes from the packet, so an answer to an agent session fences it.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Revision">The plan revision in force, from 1.</param>
/// <param name="Version">Counts every change; a write carries the one it saw, and a stale one is refused.</param>
/// <param name="Merged">How many stages merged.</param>
/// <param name="Total">How many stages there are.</param>
/// <param name="NeedsYou">How many rows wait for the owner.</param>
public sealed record MissionRow(MissionId Id, string Repo, string Goal, MissionState State, int Revision, long Version, int Merged, int Total, int NeedsYou)
{
    /// <summary>The mission's board; null until the approval makes it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardId? Board { get; init; }

    /// <summary>The most stages that run at once; null for no limit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Cap { get; init; }

    /// <summary>Set while the base branch is red.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissionRedMain? RedMain { get; init; }
}
