using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Finds the pull request of each card's branch and shows it on the card (issue 6750), on every 'board-pr-sweep' tick: the one an agent opened by hand. A card that has a pull request, is done,
/// removed or hands-off is not asked about. A card whose workflow still runs is left to that run.
/// </summary>
/// <param name="views">The boards, cards and runs.</param>
/// <param name="branches">The branches of a card.</param>
/// <param name="finder">The pull request of a branch.</param>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="shown">Puts it on the card.</param>
/// <param name="log">Says which card refused one.</param>
internal sealed partial class CardBranchPulls(IViewReader views, CardBranches branches, BranchPulls finder, ICardAutomationGate gate, CardPullShown shown, ILogger<CardBranchPulls> log)
{
    /// <summary>Runs one pass.</summary>
    /// <param name="cancellationToken">Cancels the reads and the writes.</param>
    /// <returns>How many cards got their pull request, or the first error of a read or of the forge.</returns>
    internal async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var waiting = await Waiting(cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        var shownNow = 0;
        Error? failed = null;
        foreach (var (card, repo) in waiting.Value)
        {
            // why the next card after an error: one repo's forge must not keep every other card without its pull request
            var got = await One(card, repo, cancellationToken).ConfigureAwait(false);
            failed ??= got.IsError ? got.Error : null;
            shownNow += got is { IsSuccess: true, Value: true } ? 1 : 0;
        }

        return failed is { } error ? error : shownNow;
    }

    // the cards that could get a pull request, each with its board's repo
    private async ValueTask<Result<List<(BoardCardRow Card, string? Repo)>>> Waiting(CancellationToken cancellationToken)
    {
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        var cards = boards.IsError ? boards.Error : await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        var runs = cards.IsError ? cards.Error : await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var open = boards.Value.Where(static b => !b.Archived).ToDictionary(static b => b.Id.Value, StringComparer.Ordinal);
        var waiting = new List<(BoardCardRow Card, string? Repo)>();
        foreach (var card in cards.Value.Where(static c => c is { Removed: false, Archived: false, HandsOff: false, PrimaryPr: null }))
        {
            if (open.TryGetValue(card.Board.Value, out var board) && !BoardDoneColumn.Finished(card.Column, board.Columns)
                && !runs.Value.Of(card.Id.Value).Any(static r => RunWords.IsActive(r.Status)))
            {
                waiting.Add((card, board.Repo));
            }
        }

        return waiting;
    }

    private async ValueTask<Result<bool>> One(BoardCardRow card, string? boardRepo, CancellationToken cancellationToken)
    {
        var named = await branches.Of(card, cancellationToken).ConfigureAwait(false);
        if (named.IsError)
        {
            return named.Error;
        }

        foreach (var branch in named.Value.Where(b => boardRepo is null || string.Equals(b.Repo, boardRepo, StringComparison.OrdinalIgnoreCase)))
        {
            var found = await finder.Of(branch, cancellationToken).ConfigureAwait(false);
            if (found.IsError || found.Value is not { } pull)
            {
                if (found.IsError)
                {
                    return found.Error;
                }

                continue;
            }

            var done = await gate.Automated(card.Id, (row, ct) => row.PrimaryPr is null ? shown.Show(row, pull, ct) : ValueTask.FromResult(Results.Success(value: false)), cancellationToken).ConfigureAwait(false);
            if (done.IsError)
            {
                Refused(log, card.Id.Value, pull.Pr, done.Error.Code);
            }
            else if (done.Value)
            {
                return true;
            }
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The card {Card} did not get the pull request {Pr} ({Code})")]
    private static partial void Refused(ILogger logger, string card, string pr, string code);
}
