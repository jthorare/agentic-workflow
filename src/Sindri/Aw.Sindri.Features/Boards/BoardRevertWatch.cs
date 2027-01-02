using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Reopens a card when the revert of its fix merges (issue 5247), as part of the 'board-pr-sweep' tick. Two steps. An open PR whose head branch is <c lang="text">revert-&lt;N&gt;-...</c> is
/// linked to every card that holds #N, with "revert of #N" as where the link came from. A linked revert PR (including one that recorded a link conflict) that Context's stored record says Merged
/// reopens those cards, once: a second tick finds the reopen in the card's history and skips both the index lookup and the card writer. A revert PR that closed without merging, one with no
/// stored record, and a source that can't be trusted do nothing. A revert of the revert that reopened a card reopens nothing.
/// </summary>
/// <param name="heads">The open PR records, with their head branches, under the same trust check as the closed-PR index.</param>
/// <param name="index">Which PRs a stored record says closed, and whether they merged.</param>
/// <param name="cards">The card writer.</param>
/// <param name="views">The card history.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardRevertWatch(IOpenPrHeads heads, IOpenPrIndex index, IBoardCards cards, IBoardViewReader views)
{
    internal const string FromPrefix = "revert of ";
    private const string PrPrefix = "pr:";

    /// <summary>Links the open revert PRs and reopens the cards of the merged ones.</summary>
    /// <param name="cancellationToken">Cancels the tick.</param>
    /// <returns>How many cards it reopened.</returns>
    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        // why: both steps run whatever the first one met, and the first error is the pass's (as in BoardPrSweepService.Run)
        var linked = await LinkOpen(cancellationToken).ConfigureAwait(false);
        var reopened = await ReopenMerged(cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : reopened;
    }

    private async ValueTask<Result<Unit>> LinkOpen(CancellationToken cancellationToken)
    {
        var open = await heads.Open(cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        if (open.Value is not { } pulls)
        {
            return Unit.Value;
        }

        foreach (var pull in pulls)
        {
            var linked = await LinkPull(pull, cancellationToken).ConfigureAwait(false);
            if (linked.IsError)
            {
                return linked.Error;
            }
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> LinkPull(OpenPrHead pull, CancellationToken cancellationToken)
    {
        if (BoardCardRules.RevertedPr(pull.Repo, pull.HeadRef) is not { } reverted)
        {
            return Unit.Value;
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
            if (link.IsError && !string.Equals(link.Error.Code, SindriErrors.CardLinkConflict.Code, StringComparison.Ordinal))
            {
                return link.Error;   // why: a revert PR another card holds is that card's conflict to show, not this tick's failure
            }
        }

        return Unit.Value;
    }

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

        var pairs = PendingPairs(all.Value);
        if (pairs.Count == 0)
        {
            return 0;
        }

        var closed = await index.Closed([.. pairs.Select(static p => p.Revert).Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        return closed.Value is { } answer ? await ReopenPairs(pairs, answer, cancellationToken).ConfigureAwait(false) : 0;
    }

    private async ValueTask<Result<int>> ReopenPairs(List<(string Revert, string Reverted)> pairs, IReadOnlyDictionary<string, ClosedPull> closed, CancellationToken cancellationToken)
    {
        var reopened = 0;
        foreach (var (revert, reverted) in pairs)
        {
            if (!closed.TryGetValue(revert, out var info) || !info.Merged)
            {
                continue;
            }

            var written = await cards.ReopenReverted(reverted, revert, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            reopened += written.Value.Count(static w => w.Changed);
        }

        return reopened;
    }

    // every linked (or conflicted) revert PR that still has at least one holding card not yet reopened by it
    private static List<(string Revert, string Reverted)> PendingPairs(IReadOnlyList<BoardCardHistoryRow> lines)
    {
        var reopened = ReopenedTargets(lines);
        var holders = HoldersByTarget(lines);
        var seen = new HashSet<(string Revert, string Reverted)>();
        var pairs = new List<(string Revert, string Reverted)>();
        foreach (var line in lines)
        {
            if (RevertPair(line) is { } pair && seen.Add(pair) && NeedsReopen(pair, holders, reopened))
            {
                pairs.Add(pair);
            }
        }

        return pairs;
    }

    private static (string Revert, string Reverted)? RevertPair(BoardCardHistoryRow line)
    {
        if (!IsRevertLinkChange(line.Change) || !TryPrefix(line.Target, PrPrefix, out var revertRef) || !TryPrefix(line.From, FromPrefix, out var revertedRef))
        {
            return null;
        }

        // why: a person may type 'revert of #101' as a link's note, and that names no PR
        return BoardPr.TryParse(revertRef, out var rRepo, out var rNum) && BoardPr.TryParse(revertedRef, out var fRepo, out var fNum)
            ? (BoardPr.Format(rRepo, rNum), BoardPr.Format(fRepo, fNum))
            : null;
    }

    private static bool IsRevertLinkChange(BoardCardChange change) => change is BoardCardChange.Linked or BoardCardChange.LinkConflict;

    private static bool TryPrefix(string? value, string prefix, out string rest)
    {
        if (value is not null && value.StartsWith(prefix, StringComparison.Ordinal))
        {
            rest = value[prefix.Length..];
            return true;
        }

        rest = string.Empty;
        return false;
    }

    private static HashSet<(BoardCardId Card, string Target)> ReopenedTargets(IReadOnlyList<BoardCardHistoryRow> lines)
    {
        var reopened = new HashSet<(BoardCardId Card, string Target)>();
        foreach (var line in lines)
        {
            if (line.Change == BoardCardChange.Reopened && line.Target is { } target)
            {
                _ = reopened.Add((line.Card, target));
            }
        }

        return reopened;
    }

    private static Dictionary<string, HashSet<BoardCardId>> HoldersByTarget(IReadOnlyList<BoardCardHistoryRow> lines)
    {
        var holders = new Dictionary<string, HashSet<BoardCardId>>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            if (!line.IsHold() || line.Target is not { } target)
            {
                continue;
            }

            if (!holders.TryGetValue(target, out var holding))
            {
                holding = [];
                holders[target] = holding;
            }

            _ = holding.Add(line.Card);
        }

        return holders;
    }

    private static bool NeedsReopen(
        (string Revert, string Reverted) pair,
        Dictionary<string, HashSet<BoardCardId>> holders,
        HashSet<(BoardCardId Card, string Target)> reopened)
    {
        var revertedTarget = BoardCardTarget.OfPr(pair.Reverted);
        if (!holders.TryGetValue(revertedTarget, out var holding))
        {
            return false;
        }

        var revertTarget = BoardCardTarget.OfPr(pair.Revert);
        // why: skip cards already reopened by this revert, and cards where the reverted PR itself reopened the card (a revert of a revert)
        return holding.Any(c => !reopened.Contains((c, revertTarget)) && !reopened.Contains((c, revertedTarget)));
    }
}
