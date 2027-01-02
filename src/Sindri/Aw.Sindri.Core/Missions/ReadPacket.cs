namespace Aw.Sindri.Core.Missions;

/// <summary>The three plan files as read, before Sindri's own rules.</summary>
/// <param name="Goal">The mission's goal.</param>
/// <param name="Stages">The stages as the file names them.</param>
/// <param name="Cards">Stage name to the card's packet-relative path.</param>
/// <param name="MergeSuggest">Stage name to the packet's suggestion.</param>
/// <param name="TasksJson">The stage list as imported.</param>
/// <param name="TasksHash">The SHA-256 of the stage list.</param>
/// <param name="DecisionsJson">The packet's decisions file.</param>
/// <param name="Failure">The first packet rule that failed, or null.</param>
public sealed record ReadPacket(
    string Goal,
    IReadOnlyList<ReadStage> Stages,
    IReadOnlyDictionary<string, string> Cards,
    IReadOnlyDictionary<string, string> MergeSuggest,
    string TasksJson,
    string TasksHash,
    string DecisionsJson,
    RuleFailure? Failure)
{
    /// <summary>What the mission must change, as the packet says it.</summary>
    public IReadOnlyList<MissionProofCriterion> ProofCriteria { get; init; } = [];
}
