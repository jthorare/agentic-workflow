using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>'context map review' (listing): what is left to decide in the latest draft.</summary>
/// <param name="Draft">The draft read ('v14@7c3e1a2').</param>
/// <param name="Version">The draft's number and commit.</param>
/// <param name="Entries">The undecided entries, each group cut at the call's limit: deterministic first, then model by impact, then orphaned.</param>
/// <param name="Decided">How many proposals of this draft have a standing decision.</param>
/// <param name="Proposals">Decided, deterministic and model proposals together (orphaned overrides are not proposals).</param>
/// <param name="Counts">Undecided entries per group, before the cut.</param>
/// <param name="ByKind">The undecided deterministic node proposals per node kind.</param>
/// <param name="Truncated">Which groups were cut.</param>
public sealed record ReviewQueueView(
    string Draft,
    ReviewVersion Version,
    IReadOnlyList<ReviewEntry> Entries,
    int Decided,
    int Proposals,
    QueueCounts Counts,
    IReadOnlyDictionary<string, int> ByKind,
    ReviewTruncated Truncated)
{
    /// <summary>Proposals still waiting for a decision across all groups.</summary>
    [JsonIgnore]
    public int Undecided => Counts.Deterministic + Counts.Model + Counts.Orphaned;
}
