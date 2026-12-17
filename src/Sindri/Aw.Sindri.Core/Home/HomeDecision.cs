using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>What makes a Home row one decision across the places that ask for it (issue 5250): its identity, the facts it was asked with, and every surface that reports it.</summary>
/// <param name="Key">The identity (<see cref="HomeDecisionIdentity"/>); the row's id is 'need:' and this key.</param>
/// <param name="Digest">The digest of <paramref name="Facts"/>; a different digest is a materially changed ask.</param>
/// <param name="Facts">The facts behind the digest.</param>
/// <param name="Surfaces">Every surface that asks for the decision, ordered by source and then ref; on an answered decision, those that asked when it was answered.</param>
/// <param name="Seen">Every fact value any surface gave while Home held the decision (<see cref="HomeDecisionFacts.Values"/>), oldest first: a value in it never opens the decision again.</param>
/// <param name="Urgency">How much waits on it.</param>
/// <param name="NextAction">What the owner does next, in words ("Answer the question", "Review the PR").</param>
/// <param name="Project">The project it belongs to, as its source names it, or null.</param>
/// <param name="Card">The board card it belongs to, or null when no source knows one.</param>
/// <param name="AnsweredOn">The source that said it is answered, or null while it is open.</param>
public sealed record HomeDecision(
    string Key,
    string Digest,
    HomeDecisionFacts Facts,
    IReadOnlyList<HomeSurface> Surfaces,
    IReadOnlyList<string> Seen,
    HomeUrgency Urgency,
    string NextAction,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Project = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomeRowId? Card = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AnsweredOn = null)
{
    /// <summary>Whether <paramref name="other"/> says the same thing: every member equal, the surfaces in order.</summary>
    /// <param name="other">The other record, or null.</param>
    /// <returns>True when nothing differs.</returns>
    public bool Same(HomeDecision? other) =>
        other is not null
        && string.Equals(Key, other.Key, StringComparison.Ordinal)
        && string.Equals(Digest, other.Digest, StringComparison.Ordinal)
        && Surfaces.SequenceEqual(other.Surfaces)
        && Seen.SequenceEqual(other.Seen, StringComparer.Ordinal)
        && Urgency == other.Urgency
        && string.Equals(NextAction, other.NextAction, StringComparison.Ordinal)
        && string.Equals(Project, other.Project, StringComparison.Ordinal)
        && Nullable.Equals(Card, other.Card)
        && string.Equals(AnsweredOn, other.AnsweredOn, StringComparison.Ordinal);
}
