namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Structured divergence summary comparing one candidate branch world against the Master Driver world.</summary>
/// <param name="WorldId">Candidate world identifier.</param>
/// <param name="Branch">Candidate git branch name.</param>
/// <param name="Diverged">True when entity counts, routes, statuses, DOM text, or layout diverged from Master.</param>
/// <param name="Headline">Concise human-readable divergence headline (for example 2 orders vs 1 order).</param>
/// <param name="RouteDiffs">Per-route count and status differences.</param>
/// <param name="DomDiffs">Human-readable DOM and layout differences.</param>
/// <param name="TimingDeltaMs">Candidate duration minus Master duration in milliseconds.</param>
public sealed record WorldDivergence(
    MultiverseWorldId WorldId,
    string Branch,
    bool Diverged,
    string Headline,
    IReadOnlyList<RouteDivergence> RouteDiffs,
    IReadOnlyList<string> DomDiffs,
    double TimingDeltaMs);
