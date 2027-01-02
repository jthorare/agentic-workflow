namespace Aw.Sindri.Core.Missions;

/// <summary>A packet that passed every import check.</summary>
/// <param name="Goal">The mission's goal.</param>
/// <param name="Stages">The stages in stage order.</param>
/// <param name="TasksJson">The stage list as imported.</param>
/// <param name="TasksHash">The SHA-256 of the stage list.</param>
/// <param name="DecisionsJson">The packet's decisions file.</param>
public sealed record MissionPlan(string Goal, IReadOnlyList<PlanStage> Stages, string TasksJson, string TasksHash, string DecisionsJson)
{
    /// <summary>What the mission must change; at least one is objective.</summary>
    public IReadOnlyList<MissionProofCriterion> ProofCriteria { get; init; } = [];
}
