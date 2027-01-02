using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Finds the pull request of each card's branch and shows it on the card (issue 6750), on every 'board-pr-sweep' tick: the one an agent opened by hand. A card that has a pull request (unless its move is still owed), is done,
/// removed or hands-off is not asked about. A card whose workflow still runs is left to that run.
/// </summary>
/// <param name="views">The boards, cards and runs.</param>
/// <param name="branches">The branches of a card.</param>
/// <param name="finder">The pull request of a branch.</param>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="shown">Puts it on the card.</param>
/// <param name="columns">Sends the column's skill when a pull request moves the card.</param>
/// <param name="log">Says which card refused one.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class CardBranchPulls(IBoardViewReader views, CardBranches branches, BranchPulls finder,
    ICardAutomationGate gate, CardPullShown shown, IBoardBindingDispatcher columns, ILogger<CardBranchPulls> log)
{
    /// <summary>Runs one pass.</summary>
    /// <param name="cancellationToken">Cancels the reads and the writes.</param>
    /// <returns>How many cards got their pull request, or the first error of a read or of the forge.</returns>
    internal ValueTask<Result<int>> Run(CancellationToken cancellationToken) => Run(new(StringComparer.OrdinalIgnoreCase), cancellationToken);

    // why the list is passed in: the merge check after this reads the same repos, and a repo is listed once a tick
    internal async ValueTask<Result<int>> Run(Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        var waiting = await Waiting(cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        var shownNow = 0;
        var away = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Error? failed = null;
        foreach (var (card, repo) in waiting.Value)
        {
            // why the next card after an error: one repo's forge must not keep every other card without its pull request
            var got = await One(card, repo, away, read, cancellationToken).ConfigureAwait(false);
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
        foreach (var card in cards.Value.Where(static c => c is { Removed: false, Archived: false, HandsOff: false }))
        {
            if (open.TryGetValue(card.Board.Value, out var board) && !BoardDoneColumn.Finished(card.Column, board.Columns)
                && (card.PrimaryPr is null || BeforeReview(card.Column, board.Columns))
                && !runs.Value.Of(card.Id.Value).Any(static r => RunWords.IsActive(r.Status)))
            {
                waiting.Add((card, board.Repo));
            }
        }

        return waiting;
    }

    // only there can a move still be owed
    private static bool BeforeReview(string column, IReadOnlyList<string> columns) =>
        columns.TakeWhile(static c => !string.Equals(c, DefaultBoard.InReview, StringComparison.OrdinalIgnoreCase))
            .Contains(column, StringComparer.OrdinalIgnoreCase);

    // a card that shows a pull request and still owes a move: that one, looked up by its number
    private async ValueTask<Result<bool>> Again(BoardCardRow card, string pr, HashSet<string> away, Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        var history = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        // why only Sindri's own links: a pull request that a person linked does not move the card
        if (CardPullShown.Owed(history.Value, pr) is not { } from || !CardPull.BySindri(from) || !BoardPr.TryParse(pr, out var repo, out _) || away.Contains(repo))
        {
            return false;
        }

        var bound = await Bound(from, cancellationToken).ConfigureAwait(false);
        if (bound is not { IsSuccess: true, Value: false })
        {
            return bound.IsError ? bound.Error : false;
        }

        var found = await finder.Shown(pr, from, read, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return Away(repo, found.Error, away);
        }

        return found.Value is { } pull && await Offer(card.Id, pull, cancellationToken).ConfigureAwait(false);
    }

    // why: a run that a column's binding started only links; the binding decides where its card goes. A run that can't be read counts as one
    private async ValueTask<Result<bool>> Bound(string from, CancellationToken cancellationToken)
    {
        if (!from.StartsWith(CardPull.OfRun, StringComparison.Ordinal))
        {
            return false;
        }

        var run = await views.Get<WorkflowRunRow>(ViewNames.WorkflowRuns, from[CardPull.OfRun.Length..], cancellationToken).ConfigureAwait(false);
        return run.IsError ? run.Error : run.Value is not { } started || BoardRunTrigger.Parse(started.Trigger) is not null;
    }

    private async ValueTask<Result<bool>> One(BoardCardRow card, string? boardRepo, HashSet<string> away, Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        if (card.PrimaryPr is { } shownPr)
        {
            return await Again(card, shownPr, away, read, cancellationToken).ConfigureAwait(false);
        }

        var named = await branches.Of(card, boardRepo, cancellationToken).ConfigureAwait(false);
        if (named.IsError)
        {
            return named.Error;
        }

        foreach (var branch in named.Value.Where(b => !away.Contains(b.Repo) && (boardRepo is null || string.Equals(b.Repo, boardRepo, StringComparison.OrdinalIgnoreCase))))
        {
            var found = await finder.Of(branch, read, cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                var gone = Away(branch.Repo, found.Error, away);
                if (gone.IsError)
                {
                    return gone;
                }

                continue;
            }

            if (found.Value is { } pull && await Offer(card.Id, pull, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    // a repo that turns Sindri away is said once a pass, not an error: its other branches get the same answer
    private Result<bool> Away(string repo, Error error, HashSet<string> away)
    {
        if (!TurnsAway(error))
        {
            return error;
        }

        _ = away.Add(repo);
        TurnedAway(log, repo, error.Code);
        return false;
    }

    // true when the card got it; a refusal is said and the next branch is tried
    private async ValueTask<bool> Offer(BoardCardId card, CardPull pull, CancellationToken cancellationToken)
    {
        string? before = null;
        var done = await gate.Automated(card, (row, ct) =>
        {
            before = row.Column;
            return row.PrimaryPr is null || string.Equals(row.PrimaryPr, pull.Pr, StringComparison.OrdinalIgnoreCase) ? shown.Show(row, pull, ct) : ValueTask.FromResult(Results.Success(value: false));
        }, cancellationToken).ConfigureAwait(false);
        if (done.IsError)
        {
            Refused(log, card.Value, pull.Pr, done.Error.Code);
        }
        else if (done.Value && before is { } from)
        {
            await SendColumnSkill(card, from, pull.Pr, cancellationToken).ConfigureAwait(false);
        }

        return done is { IsSuccess: true, Value: true };
    }

    private static bool TurnsAway(Error error) =>
        error.Code == SindriErrors.ForgeRepoRefused.Code || error.Code == SindriErrors.ForgeSsoRequired.Code;

    [LoggerMessage(Level = LogLevel.Warning, Message = "The forge turned Sindri away from {Repo}; its cards were not asked about ({Code})")]
    private static partial void TurnedAway(ILogger logger, string repo, string code);

    [LoggerMessage(Level = LogLevel.Information, Message = "The card {Card} did not get the pull request {Pr} ({Code})")]
    private static partial void Refused(ILogger logger, string card, string pr, string code);
}
