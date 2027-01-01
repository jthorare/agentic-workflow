namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Result of resolving a <see cref="SemanticTarget"/> against one world's DOM candidates.</summary>
/// <param name="Matched">True when a visible candidate matched semantically.</param>
/// <param name="Rank">Priority rank that produced the match, or <see cref="SemanticMatchRank.None"/>.</param>
/// <param name="Candidate">Matched candidate when <paramref name="Matched"/> is true.</param>
/// <param name="Reason">Short diagnostic explanation when unmatched or matched.</param>
public sealed record SemanticMatchResult(
    bool Matched,
    SemanticMatchRank Rank,
    DomElementCandidate? Candidate,
    string Reason)
{
    /// <summary>Creates a successful match result.</summary>
    /// <param name="rank">Winning priority rank.</param>
    /// <param name="candidate">Matched DOM candidate.</param>
    /// <returns>Successful match result.</returns>
    public static SemanticMatchResult Found(SemanticMatchRank rank, DomElementCandidate candidate) =>
        new(Matched: true, rank, candidate, $"Matched by {rank}.");

    /// <summary>Creates a safe missing-target result without coordinate fallback.</summary>
    /// <param name="reason">Why the target could not be matched.</param>
    /// <returns>Missing match result.</returns>
    public static SemanticMatchResult Missing(string reason) =>
        new(Matched: false, SemanticMatchRank.None, Candidate: null, reason);
}
