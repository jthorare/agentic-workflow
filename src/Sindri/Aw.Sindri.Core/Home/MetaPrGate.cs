namespace Aw.Sindri.Core.Home;

/// <summary>Where one pull request stands in an aw-meta team's merge path (D12): the lane's ready, the latest gate, a merge, GitHub's merge queue and a queue drop.</summary>
/// <param name="Pr">The pull request number.</param>
/// <param name="Team">The team read, or null for the legacy flat layout.</param>
/// <param name="Outcome">Where the read came from, or why it is empty.</param>
/// <param name="ReadyFrom">Who sent the latest 'ready' for it, or null when none was sent.</param>
/// <param name="ReadyAt">When that ready arrived, or null.</param>
/// <param name="ReadyDismissed">Whether the meta dismissed that ready.</param>
/// <param name="Gate">The latest gate verdict ('Pass', 'Fail', 'Conflict'), or 'none'.</param>
/// <param name="GateHead">The head sha the latest gate tested, or null.</param>
/// <param name="GateAt">When the latest gate ran, or null.</param>
/// <param name="MergedSha">The sha aw-meta merged it at, or null.</param>
/// <param name="HandedToGithub">Whether merge-run handed it to GitHub's merge queue and the watch has not seen it end.</param>
/// <param name="DroppedAt">When its merge-queue entry was dropped, or null.</param>
/// <param name="Problem">Why the read is unavailable or refused, or what made it fall back to the program; null for a plain db read.</param>
public sealed record MetaPrGate(
    int Pr,
    string? Team,
    MetaReadOutcome Outcome,
    string? ReadyFrom,
    DateTimeOffset? ReadyAt,
    bool ReadyDismissed,
    string Gate,
    string? GateHead,
    DateTimeOffset? GateAt,
    string? MergedSha,
    bool HandedToGithub,
    DateTimeOffset? DroppedAt,
    string? Problem)
{
    /// <summary>The verdict a pull request with no gate run has.</summary>
    public const string NoGate = "none";

    /// <summary>A read with nothing known about the pull request.</summary>
    /// <param name="pr">The pull request number.</param>
    /// <param name="team">The team asked for.</param>
    /// <param name="outcome">The outcome.</param>
    /// <param name="problem">Why, or null.</param>
    /// <returns>The read.</returns>
    public static MetaPrGate Empty(int pr, string? team, MetaReadOutcome outcome, string? problem) =>
        new(pr, team, outcome, ReadyFrom: null, ReadyAt: null, ReadyDismissed: false, NoGate, GateHead: null, GateAt: null, MergedSha: null, HandedToGithub: false, DroppedAt: null, problem);
}
