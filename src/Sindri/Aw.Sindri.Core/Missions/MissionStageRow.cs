using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Missions;

/// <summary>One stage of a mission and its card.</summary>
/// <param name="Stage">The stage.</param>
/// <param name="Title">The title of its card in the plan. It comes from the packet, so an answer to an agent session fences it.</param>
/// <param name="Wave">The number of dependency steps before it, from 1.</param>
/// <param name="Deps">The stages it needs.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Attempt">The attempt in force, from 1.</param>
/// <param name="Merge">Who merges its pull request.</param>
/// <param name="Suggested">What the packet suggests; it never sets <paramref name="Merge"/>.</param>
public sealed record MissionStageRow(StageId Stage, string Title, int Wave, IReadOnlyList<StageId> Deps, MissionStageState State, int Attempt, CardMerge Merge, CardMerge Suggested)
{
    /// <summary>Who set <see cref="Merge"/>: the person, a session or the Mate; null while it is the default.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MergeSetBy { get; init; }

    /// <summary>The stage's card on the mission's board; null until the approval makes it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardCardId? Card { get; init; }

    /// <summary>The stage's pull request ('owner/name#42'), or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Pull { get; init; }

    /// <summary>Why it is held or failed, or null. It may hold text from outside.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Why { get; init; }

    /// <summary>The Linear issue in the mission's milestone for this stage (issue 6110); null when unlinked.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissionStageIssue? Issue { get; init; }
}
