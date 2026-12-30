namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Outcome of replaying one <see cref="MultiverseAction"/> across all participating branch worlds.</summary>
/// <param name="Dispatched">True when all worlds resolved the target semantically and executed the action.</param>
/// <param name="PausedForMissingTarget">True when any world missed the target and entered safe pause without dispatching.</param>
/// <param name="PauseState">Current pause state after the attempt.</param>
/// <param name="Matches">Per-world semantic match results.</param>
/// <param name="Divergences">Updated divergences comparing every non-master world against the Master Driver.</param>
public sealed record MultiverseReplayOutcome(
    bool Dispatched,
    bool PausedForMissingTarget,
    MultiversePauseState PauseState,
    IReadOnlyDictionary<MultiverseWorldId, SemanticMatchResult> Matches,
    IReadOnlyList<WorldDivergence> Divergences);
