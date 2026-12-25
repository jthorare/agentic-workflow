using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Boards;

/// <summary>The stored pull request records a board reads: the open ones, and what became of those that are no longer open.</summary>
/// <param name="open">The open PR records and the GitHub source's state.</param>
/// <param name="closed">Which PRs a stored record says closed; null knows of none.</param>
internal sealed class BoardPullReads(IReviewFacts open, IOpenPrIndex? closed)
{
    /// <summary>Which PRs a stored record says closed.</summary>
    internal IOpenPrIndex? Index { get; } = closed;

    /// <summary>The open PRs.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The open PR records, or the read's error.</returns>
    internal ValueTask<Result<ReviewFactsSnapshot>> Open(CancellationToken cancellationToken) => open.ReadPulls(cancellationToken);
}
