using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Reopens a card when the revert of its fix merges (issue 5247), as part of the 'board-pr-sweep' tick. Two steps. An open PR whose head branch is <c lang="text">revert-&lt;N&gt;-...</c> is
/// linked to every card that holds #N, with "revert of #N" as where the link came from. A linked revert PR that Context's stored record says Merged reopens those cards, once: a
/// second tick finds the reopen in the card's history. A revert PR that closed without merging, one with no stored record, and a source that can't be trusted do nothing. A revert of
/// the revert that reopened a card reopens nothing (the writer checks that).
/// </summary>
/// <param name="facts">The open PR records, with their head branches.</param>
/// <param name="index">Which PRs a stored record says closed, and whether they merged.</param>
/// <param name="cards">The card writer.</param>
/// <param name="views">The card history.</param>
internal sealed class BoardRevertWatch(IReviewFacts facts, IOpenPrIndex index, IBoardCards cards, IViewReader views)
{
    internal const string FromPrefix = "revert of ";

    /// <summary>Links the open revert PRs and reopens the cards of the merged ones.</summary>
    /// <param name="cancellationToken">Cancels the tick.</param>
    /// <returns>How many cards it reopened.</returns>
    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var linked = await LinkOpen(cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : await ReopenMerged(cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> LinkOpen(CancellationToken cancellationToken)
    {
        var read = await facts.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return NoProfile(read.Error) ? Unit.Value : read.Error;
        }

        foreach (var pull in read.Value.Pulls)
        {
            if (BoardCardRules.RevertedPr(pull.Repo, pull.HeadRef) is not { } reverted)
            {
                continue;
            }

            var holders = await Holders(reverted, cancellationToken).ConfigureAwait(false);
            if (holders.IsError)
            {
                return holders.Error;
            }

            var revert = BoardPr.Format(pull.Repo, pull.Number);
            foreach (var card in holders.Value)
            {
                var link = await cards.Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, revert, Primary: false, FromPrefix + reverted), cancellationToken).ConfigureAwait(false);
                if (link.IsError && link.Error.Code != SindriErrors.CardLinkConflict.Code)
                {
                    return link.Error;   // why: a revert PR another card holds is that card's conflict to show, not this tick's failure
                }
            }
        }

        return Unit.Value;
    }

    // why: the sweep runs with no profile entry, so a box with no profile, or an invalid one (doctor names it), has nothing to watch, as in ContextOpenPrIndex
    private static bool NoProfile(Error error) =>
        string.Equals(error.Code, SindriErrors.ProfileMissing.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.ProfileInvalid.Code, StringComparison.Ordinal);

    private async ValueTask<Result<IReadOnlyList<BoardCardId>>> Holders(string pr, CancellationToken cancellationToken)
    {
        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, BoardCardTarget.OfPr(pr), cancellationToken).ConfigureAwait(false);
        return lines.IsError ? lines.Error : Results.Success<IReadOnlyList<BoardCardId>>([.. lines.Value.Where(static l => l.IsHold()).Select(static l => l.Card).Distinct()]);
    }

    private async ValueTask<Result<int>> ReopenMerged(CancellationToken cancellationToken)
    {
        // why: every history line is read each tick: a board has hundreds of cards, not millions, and no column holds the 'from' text
        var all = await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        if (all.IsError)
        {
            return all.Error;
        }

        var pairs = Pairs(all.Value);
        if (pairs.Count == 0)
        {
            return 0;
        }

        var closed = await index.Closed([.. pairs.Select(static p => p.Revert).Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        var reopened = 0;
        foreach (var (revert, reverted) in pairs)
        {
            if (closed.Value is { } answer && answer.TryGetValue(revert, out var info) && info.Merged)
            {
                var written = await cards.ReopenReverted(reverted, revert, cancellationToken).ConfigureAwait(false);
                if (written.IsError)
                {
                    return written.Error;
                }

                reopened += written.Value.Count(static w => w.Changed);
            }
        }

        return reopened;
    }

    // every revert PR the history links (including link conflicts when another card also held the revert PR), with the PR it reverts
    private static List<(string Revert, string Reverted)> Pairs(IReadOnlyList<BoardCardHistoryRow> lines) =>
        [.. lines.Where(static l => (l.Change == BoardCardChange.Linked || l.Change == BoardCardChange.LinkConflict)
                && l.Target is not null
                && string.Equals(BoardCardTarget.Kind(l.Target), "pr", StringComparison.Ordinal)
                && l.From?.StartsWith(FromPrefix, StringComparison.Ordinal) == true)
            .Select(static l => (Revert: BoardCardTarget.Reference(l.Target!), Reverted: l.From![FromPrefix.Length..]))   // why: the filter keeps only PR links that have both, and the compiler does not carry that into the Select
            .Where(static p => BoardPr.TryParse(p.Reverted, out _, out _))   // why: a person may type 'revert of #101' as a link's note, and that names no PR
            .Distinct()];
}
