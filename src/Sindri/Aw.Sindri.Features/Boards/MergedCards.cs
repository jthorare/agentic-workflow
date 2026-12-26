using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Which cards go to Done because their pull request merged (issue 6811). The forge says so: a pull request in the repo's list of open ones costs nothing more, one that left it is read
/// once and the answer is kept in the ledger. A card with another open pull request, an agent at work, or a move by a person since the merge stays.
/// </summary>
/// <param name="store">The board views and the ledger.</param>
/// <param name="finder">The repo's open pull requests.</param>
/// <param name="pulls">The forge.</param>
/// <param name="sessions">The agent sessions of the collector's latest pass.</param>
/// <param name="clock">Says whether that pass is fresh.</param>
internal sealed class MergedCards(BoardBindings store, BranchPulls finder, IPullRequests pulls, ISessionSnapshot sessions, TimeProvider clock)
{
    /// <summary>How many pull requests one tick reads, so that a full board doesn't burst.</summary>
    internal const int ReadsPerTick = 10;

    /// <summary>The cards that go to Done now. A card whose board has Auto-move off says why it stays instead.</summary>
    /// <param name="cards">Cards that nothing holds: not hands-off, no run at work.</param>
    /// <param name="local">The session links.</param>
    /// <param name="read">The repos' open pull requests read so far this tick.</param>
    /// <param name="cancellationToken">Cancels the reads and writes.</param>
    /// <returns>Their ids, or the first error.</returns>
    public async ValueTask<Result<IReadOnlySet<BoardCardId>>> Finished(
        IReadOnlyList<(BoardCardRow Card, BoardRow Board)> cards, LocalWork local, Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        var done = new HashSet<BoardCardId>();
        // why: without a fresh pass nobody can say which cards an agent works on
        if (BoardWorkingSessions.Fresh(sessions.Current, clock.GetUtcNow()) is not { } scan)
        {
            return done;
        }

        var tick = new Tick(read);
        Error? failed = null;
        var waiting = cards
            .Where(c => c.Card.PrimaryPr is not null && !BoardDoneColumn.Finished(c.Card.Column, c.Board.Columns)
                && BoardWorkingSessions.On(c.Card, local, scan).All(static s => s.State == SessionState.Idle))
            .OrderBy(static c => c.Card.UpdatedAt);
        foreach (var (card, board) in waiting)
        {
            var moves = await Moves(card, board, tick, cancellationToken).ConfigureAwait(false);
            failed ??= moves.IsError ? moves.Error : null;
            if (moves is { IsSuccess: true, Value: true })
            {
                _ = done.Add(card.Id);
            }
        }

        return failed is { } error ? error : done;
    }

    private async ValueTask<Result<bool>> Moves(BoardCardRow card, BoardRow board, Tick tick, CancellationToken cancellationToken)
    {
        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        // why: only cards with a primary pull request get here
        var primary = BoardSessionScope.NormalPr(card.PrimaryPr!);
        var merge = await Merge(history.Value, primary, tick, cancellationToken).ConfigureAwait(false);
        if (merge.IsError || merge.Value is not { } merged || MovedSince(history.Value, board, merged.At ?? DateTimeOffset.MinValue))
        {
            return merge.IsError ? merge.Error : false;
        }

        if (board.AutoMove)
        {
            return true;
        }

        var said = await Say(card, board, primary, cancellationToken).ConfigureAwait(false);
        return said.IsError ? said.Error : false;
    }

    // the answer for the primary pull request when it merged and no other of the card's is open; null otherwise
    private async ValueTask<Result<BoardPrClosed?>> Merge(IReadOnlyList<BoardCardHistoryRow> history, string primary, Tick tick, CancellationToken cancellationToken)
    {
        BoardPrClosed? merged = null;
        foreach (var pr in Linked(history, primary))
        {
            var ended = await Ended(pr, tick, cancellationToken).ConfigureAwait(false);
            if (ended.IsError || ended.Value is not { } answer)
            {
                return ended;
            }

            if (string.Equals(pr, primary, StringComparison.Ordinal))
            {
                merged = answer is { Merged: true } ? answer : null;
            }
        }

        return merged;
    }

    // the card's pull requests: the primary one and every other link it still holds
    private static IEnumerable<string> Linked(IReadOnlyList<BoardCardHistoryRow> history, string primary)
    {
        var replaced = history.Select(static l => l.Replaced).OfType<string>().Select(BoardSessionScope.NormalPr).ToHashSet(StringComparer.Ordinal);
        // why: a line that holds names its target
        return history
            .Where(static l => l.IsHold())
            .Select(static l => l.Target!)
            .Where(static t => string.Equals(BoardCardTarget.Kind(t), "pr", StringComparison.Ordinal))
            .Select(static t => BoardSessionScope.NormalPr(BoardCardTarget.Reference(t)))
            .Where(pr => !replaced.Contains(pr))
            .Append(primary)
            .Distinct(StringComparer.Ordinal);
    }

    // why any move: a person who put the card somewhere after the merge has decided; a card already sent to Done once is not sent again
    private static bool MovedSince(IReadOnlyList<BoardCardHistoryRow> history, BoardRow board, DateTimeOffset since) =>
        history.Any(l => l.At >= since
            && (l.Change == BoardCardChange.Reopened
                || (l.Change == BoardCardChange.Moved && (BoardAutoChain.IsPerson(l.Actor) || string.Equals(l.Column, BoardDoneColumn.Of(board.Columns), StringComparison.OrdinalIgnoreCase)))));

    // how a pull request ended; null while it is open or unknown
    private async ValueTask<Result<BoardPrClosed?>> Ended(string pr, Tick tick, CancellationToken cancellationToken)
    {
        var none = Results.Success<BoardPrClosed?>(value: null);
        if (!BoardPr.TryParse(pr, out var slug, out var number))
        {
            return none;
        }

        var listed = await finder.Listed(slug, tick.Read, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || listed.Value is not { } repo)
        {
            return listed.IsError ? listed.Error : none;
        }

        var kept = await Kept(pr, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var (answer, round) = kept.Value;
        if (repo.Heads.Any(h => h.Number == number))
        {
            return await Reopened(pr, answer, round, cancellationToken).ConfigureAwait(false);
        }

        return answer is not null || repo.CutOff || tick.Reads >= ReadsPerTick
            ? Results.Success(answer)
            : await ReadOne(new Gone(pr, repo, number, round), tick, cancellationToken).ConfigureAwait(false);
    }

    // why: a closed one that is open again has to be read once more when it leaves the list
    private async ValueTask<Result<BoardPrClosed?>> Reopened(string pr, BoardPrClosed? answer, int round, CancellationToken cancellationToken)
    {
        var kept = answer is { Merged: false }
            ? await Keep(new BoardPrClosed(pr, Merged: null, BoardPrCloseReason.Binding, []), Key(pr, "reopened", round), cancellationToken).ConfigureAwait(false)
            : Results.Success(Unit.Value);
        return kept.IsError ? kept.Error : Results.Success<BoardPrClosed?>(value: null);
    }

    // one pull request that left the list, asked once; the answer is kept
    private async ValueTask<Result<BoardPrClosed?>> ReadOne(Gone gone, Tick tick, CancellationToken cancellationToken)
    {
        var (pr, repo, number, round) = gone;
        tick.Reads++;
        var link = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://{repo.Host}/{repo.Repo}/pull/{number}");
        var read = await pulls.Ending(link, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value.State == PullState.Open)
        {
            return read.IsError ? read.Error : Results.Success<BoardPrClosed?>(value: null);
        }

        var found = new BoardPrClosed(pr, read.Value.State == PullState.Merged, BoardPrCloseReason.Binding, []) { At = read.Value.At };
        var kept = await Keep(found, Key(pr, "ended", round), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : found;
    }

    // the answer kept for the pull request, and its round: a closed one that was reopened starts the next round
    private async ValueTask<Result<(BoardPrClosed? Answer, int Round)>> Kept(string pr, CancellationToken cancellationToken)
    {
        for (var round = 0; ; round++)
        {
            var ended = await store.Ledger.ByKey(Key(pr, "ended", round), cancellationToken).ConfigureAwait(false);
            if (ended.IsError || ended.Value is not { } line)
            {
                BoardPrClosed? none = null;
                return ended.IsError ? ended.Error : (none, round);
            }

            var answer = store.Events.Payload<BoardPrClosed>(line);
            if (answer.IsError)
            {
                return answer.Error;
            }

            var reopened = await store.Ledger.ByKey(Key(pr, "reopened", round), cancellationToken).ConfigureAwait(false);
            if (reopened.IsError || reopened.Value is null)
            {
                return reopened.IsError ? reopened.Error : (answer.Value, round);
            }
        }
    }

    private static string Key(string pr, string what, int round) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{EventTypes.BoardPrClosed}:{pr}:{what}:{round}");

    private async ValueTask<Result<Unit>> Keep(BoardPrClosed answer, string key, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var appended = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardPrClosed, answer, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private async ValueTask<Result<Unit>> Say(BoardCardRow card, BoardRow board, string pr, CancellationToken cancellationToken)
    {
        if (BoardDoneColumn.Of(board.Columns) is not { } column)
        {
            return Unit.Value;
        }

        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var said = new BoardBindingSettled(card.Id, Moved: false, BoardAutoMoveReasons.PullRequestMerged, column);
        var appended = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, said, $"board.pull.merged:{pr}:{card.Id.Value}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private sealed record Gone(string Pr, RepoHeads Repo, int Number, int Round);

    // what one tick read and how many single pull requests it has read
    private sealed class Tick(Dictionary<string, Result<RepoHeads?>> read)
    {
        public Dictionary<string, Result<RepoHeads?>> Read { get; } = read;

        public int Reads { get; set; }
    }
}
