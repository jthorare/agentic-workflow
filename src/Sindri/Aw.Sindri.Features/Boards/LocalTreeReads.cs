using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads what a pass over the worktrees under '.claude/worktrees' needs before its first tree (issue 7651).</summary>
/// <param name="views">The cards and their links.</param>
/// <param name="index">The stored records of closed pull requests.</param>
/// <param name="pulls">The forge's list of open pull requests.</param>
/// <param name="worktrees">The profile's wait.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class LocalTreeReads(IBoardViewReader views, IOpenPrIndex index, BranchPulls pulls, ILaunchWorktrees worktrees)
{
    private const int Batch = 200;   // pull requests a read of the records is asked about

    /// <summary>Reads the facts for these trees.</summary>
    /// <param name="trees">The trees of the pass.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The facts, or the error of the views.</returns>
    internal async ValueTask<Result<LocalTreeFacts>> Read(IReadOnlyList<CardWorktree> trees, CancellationToken cancellationToken)
    {
        var cards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var history = await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var open = new Dictionary<string, Result<RepoHeads?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var slug in trees.Select(static t => t.Slug).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            _ = await pulls.Listed(slug, open, cancellationToken).ConfigureAwait(false);
        }

        var merged = await Merged(cards.Value, history.Value, cancellationToken).ConfigureAwait(false);
        var keep = await worktrees.KeepAfterRun(cancellationToken).ConfigureAwait(false);
        return new LocalTreeFacts(keep, InWork(cards.Value, history.Value), merged, new OpenPullGuard(open));
    }

    private static HashSet<string> InWork(IReadOnlyList<BoardCardRow> cards, IReadOnlyList<BoardCardHistoryRow> history)
    {
        var working = cards.Where(static c => !c.Archived && !BoardDoneColumn.Is(c.Column)).Select(static c => c.Id).ToHashSet();
        return history.Where(l => working.Contains(l.Card) && CardSessionLinks.IsLink(l)).Select(static l => l.Target).OfType<string>()
            .Select(static t => CardSessionLinks.Id(BoardCardTarget.Reference(t))).ToHashSet(StringComparer.Ordinal);
    }

    // why a source that can't answer leaves the set empty: a tree then needs its commits on a remote branch, as before
    private async ValueTask<HashSet<string>> Merged(
        IReadOnlyList<BoardCardRow> cards, IReadOnlyList<BoardCardHistoryRow> history, CancellationToken cancellationToken)
    {
        var linked = history.Select(static l => l.Target).OfType<string>()
            .Where(static t => string.Equals(BoardCardTarget.Kind(t), "pr", StringComparison.Ordinal)).Select(BoardCardTarget.Reference);
        var heads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var some in cards.Select(static c => c.PrimaryPr).OfType<string>().Concat(linked).Distinct(StringComparer.OrdinalIgnoreCase).Chunk(Batch))
        {
            var closed = await index.Closed(some, cancellationToken).ConfigureAwait(false);
            if (closed.IsError || closed.Value is not { } known)
            {
                return heads;
            }

            heads.UnionWith(known.Values.Where(static p => p.Merged && WorktreeMergedHead.IsFullSha(p.HeadSha)).Select(static p => p.HeadSha).OfType<string>());
        }

        return heads;
    }
}
