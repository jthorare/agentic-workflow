using Aw.Kernel;

namespace Aw.Sindri.Core.Missions;

/// <summary>One stage as a checked packet describes it.</summary>
/// <param name="Id">The stage id.</param>
/// <param name="Deps">The stages it needs.</param>
/// <param name="CardText">The stage card, as written.</param>
/// <param name="MergeSuggest">The packet's suggestion, <c>me</c> or <c>auto</c>; it never sets the switch.</param>
public sealed record PlanStage(string Id, IReadOnlyList<string> Deps, string CardText, string MergeSuggest);

/// <summary>A packet that passed every import check.</summary>
/// <param name="Goal">The mission's goal.</param>
/// <param name="Stages">The stages in stage order.</param>
/// <param name="TasksJson">The stage list as imported.</param>
/// <param name="TasksHash">The SHA-256 of <paramref name="TasksJson"/>.</param>
/// <param name="DecisionsJson">The packet's decisions file.</param>
public sealed record MissionPlan(string Goal, IReadOnlyList<PlanStage> Stages, string TasksJson, string TasksHash, string DecisionsJson);

/// <summary>The first packet graph or scope rule that failed.</summary>
/// <param name="Rule">The rule id.</param>
/// <param name="Message">What failed.</param>
/// <param name="Fix">How to fix it.</param>
public sealed record RuleFailure(string Rule, string Message, string? Fix);

/// <summary>The three plan files as read, before Sindri's own rules.</summary>
/// <param name="Goal">The mission's goal.</param>
/// <param name="Stages">Each task's id and needs.</param>
/// <param name="Cards">Stage id to the card's packet-relative path.</param>
/// <param name="MergeSuggest">Stage id to the packet's suggestion.</param>
/// <param name="TasksJson">The stage list as imported.</param>
/// <param name="TasksHash">The SHA-256 of <paramref name="TasksJson"/>.</param>
/// <param name="DecisionsJson">The packet's decisions file.</param>
/// <param name="Failure">The first packet rule that failed, or null.</param>
public sealed record ReadPacket(
    string Goal,
    IReadOnlyList<StageDeps> Stages,
    IReadOnlyDictionary<string, string> Cards,
    IReadOnlyDictionary<string, string> MergeSuggest,
    string TasksJson,
    string TasksHash,
    string DecisionsJson,
    RuleFailure? Failure);

/// <summary>Reads the three plan files.</summary>
public interface IMissionPlanReader
{
    /// <summary>Parses the files and runs the packet rules on the stage list.</summary>
    /// <param name="planFiles">Packet-relative path to text.</param>
    /// <param name="repoFiles">The repo's files at the base commit.</param>
    /// <param name="sharedFiles">The profile's <c>missions.sharedFiles</c> globs.</param>
    /// <returns>What the files say, or SND-MISSION-015 for a missing or unreadable file.</returns>
    public Result<ReadPacket> Read(IReadOnlyDictionary<string, string> planFiles, IReadOnlyList<string> repoFiles, IReadOnlyList<string> sharedFiles);
}

/// <summary>The mission tables.</summary>
public interface IMissionStore
{
    /// <summary>Stores a new mission, its first revision and one card per stage, in one transaction.</summary>
    /// <param name="repo">The repo the mission changes.</param>
    /// <param name="plan">The checked plan.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The new mission's id.</returns>
    public ValueTask<Result<string>> Add(string repo, MissionPlan plan, CancellationToken cancellationToken);
}
