using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Boards;

/// <summary>The stored pull request records a board reads: the open ones, and what became of those that are no longer open.</summary>
/// <param name="open">The open PR records and the GitHub source's state.</param>
/// <param name="closed">Which PRs a stored record says closed; null knows of none.</param>
/// <param name="ledger">The ledger, which holds the merges the board's sweep found.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardPullReads(IReviewFacts open, IOpenPrIndex? closed, IBoardLedger? ledger = null)
{
    private static readonly Dictionary<string, ClosedPull> _none = new(StringComparer.Ordinal);

    /// <summary>The open PRs.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The open PR records, or the read's error.</returns>
    internal ValueTask<Result<ReviewFactsSnapshot>> Open(CancellationToken cancellationToken) => open.ReadPulls(cancellationToken);

    /// <summary>What became of PRs that are no longer open, including merges the board wrote down. A PR no record or ledger entry names is left out, and a read that failed or can't be trusted names none, so the board still shows.</summary>
    /// <param name="prs">The PRs to ask about ('owner/name#42').</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The closed PRs ('owner/name#42', the repo in lower case).</returns>
    internal async ValueTask<IReadOnlyDictionary<string, ClosedPull>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
    {
        if (prs.Count == 0)
        {
            return _none;
        }

        var stored = await FromRecords(prs, cancellationToken).ConfigureAwait(false);
        if (ledger is null)
        {
            return stored;
        }

        var merged = new Dictionary<string, ClosedPull>(stored, StringComparer.Ordinal);
        foreach (var pr in prs)
        {
            if (merged.ContainsKey(pr))
            {
                continue;
            }

            var line = await ledger.ByKey(MergedCards.Key(pr), cancellationToken).ConfigureAwait(false);
            if (line is { IsSuccess: true, Value: not null })
            {
                merged[pr] = new ClosedPull(Merged: true);
            }
        }

        return merged;
    }

    private async ValueTask<IReadOnlyDictionary<string, ClosedPull>> FromRecords(IReadOnlyList<string> prs, CancellationToken cancellationToken)
    {
        if (closed is null)
        {
            return _none;
        }

        var read = await closed.Closed(prs, cancellationToken).ConfigureAwait(false);
        return read.IsError ? _none : read.Value ?? _none;
    }
}
