using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Which cards go to Done because their pull request merged (issue 6811). The forge says so: a pull request in the repo's list of open ones costs nothing more, one that left it is read
/// once, and a merge is kept in the ledger. A card with another open pull request or an agent at work stays, and so does one taken out of Done again (<see cref="SentToDone"/>).
/// </summary>
/// <param name="store">The board views and the ledger.</param>
/// <param name="finder">The repo's open pull requests.</param>
/// <param name="pulls">The forge.</param>
/// <param name="sessions">The agent sessions of the collector's latest pass.</param>
/// <param name="clock">Says whether that pass is fresh.</param>
/// <param name="memory">The pull requests lately read as closed without a merge.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MergedCards(BoardBindings store, BranchPulls finder, IPullRequests pulls, ISessionSnapshot sessions, TimeProvider clock, ClosedPullMemory memory)
{
    /// <summary>How many pull requests one tick reads, so that a full board doesn't burst.</summary>
    internal const int ReadsPerTick = 10;

    /// <summary>
    /// What the cards' pull requests say: which cards go to Done for a merge, and which stay whatever their issue says (a pull request still open, an agent at work, a person's move
    /// since the merge). A card whose board has Auto-move off says why it stays instead of moving, unless its closed issue moves it anyway.
    /// </summary>
    /// <param name="cards">Cards that nothing holds: not hands-off, no run at work.</param>
    /// <param name="closed">The cards whose issue is closed.</param>
    /// <param name="local">The session links.</param>
    /// <param name="read">The repos' open pull requests read so far this tick.</param>
    /// <param name="cancellationToken">Cancels the reads and writes.</param>
    /// <returns>The verdict, with the first card's error beside what the others gave; or the error of a board read.</returns>
    public async ValueTask<Result<MergedVerdict>> Judge(
        IReadOnlyList<(BoardCardRow Card, BoardRow Board)> cards, IReadOnlySet<BoardCardId> closed, LocalWork local, Dictionary<string, Result<RepoHeads?>> read,
        CancellationToken cancellationToken)
    {
        var tick = new Tick(read, local, BoardWorkingSessions.Fresh(sessions.Current, clock.GetUtcNow()), closed);
        var done = new HashSet<BoardCardId>();
        var held = new HashSet<BoardCardId>();
        Error? failed = null;
        var waiting = cards
            .Where(c => (c.Card.PrimaryPr is not null || closed.Contains(c.Card.Id)) && !BoardDoneColumn.Finished(c.Card.Column, c.Board.Columns))
            .OrderBy(static c => c.Card.UpdatedAt);
        foreach (var (card, board) in waiting)
        {
            // why the next card after an error: one pull request that can't be read must not keep every other card where it is
            var one = await One(card, board, tick, cancellationToken).ConfigureAwait(false);
            failed ??= one.IsError ? one.Error : null;
            if (one.IsError || one.Value == Say.Stays)
            {
                _ = held.Add(card.Id);
            }
            else if (one.Value == Say.Goes)
            {
                _ = done.Add(card.Id);
            }
        }

        return new MergedVerdict(done, held, failed);
    }

    private async ValueTask<Result<Say>> One(BoardCardRow card, BoardRow board, Tick tick, CancellationToken cancellationToken)
    {
        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        string[] linked = [.. Linked(history.Value, card.PrimaryPr)];
        var open = await AnyOpen(linked, tick, cancellationToken).ConfigureAwait(false);
        if (open.IsError || open.Value || Busy(card, tick))
        {
            return open.IsError ? open.Error : Say.Stays;
        }

        return card.PrimaryPr is { } primary
            ? await ForMerge(new Standing(card, board, history.Value), new Links(BoardSessionScope.NormalPr(primary), linked), tick, cancellationToken).ConfigureAwait(false)
            : Say.Nothing;
    }

    private static bool Busy(BoardCardRow card, Tick tick) =>
        tick.Scan is { } scan && BoardWorkingSessions.On(card, tick.Local, scan).Any(static s => s.State != SessionState.Idle);

    private async ValueTask<Result<bool>> AnyOpen(string[] linked, Tick tick, CancellationToken cancellationToken)
    {
        foreach (var pr in linked)
        {
            if (!BoardPr.TryParse(pr, out var slug, out var number))
            {
                continue;
            }

            var listed = await finder.Listed(slug, tick.Read, cancellationToken).ConfigureAwait(false);
            if (listed.IsError)
            {
                return listed.Error;
            }

            if (listed.Value is { } repo && repo.Heads.Any(h => h.Number == number))
            {
                memory.Open(pr);
                return true;
            }
        }

        return false;
    }

    private async ValueTask<Result<Say>> ForMerge(Standing standing, Links links, Tick tick, CancellationToken cancellationToken)
    {
        var merge = await PrimaryEnd(links, tick, cancellationToken).ConfigureAwait(false);
        if (merge.IsError || merge.Value is not { Merged: true } merged)
        {
            return merge.IsError ? merge.Error : Say.Nothing;
        }

        var (card, board, history) = standing;
        if (MovedSince(history, merged.At ?? DateTimeOffset.MinValue) || SentToDone.AndTakenOut(history, board.Columns))
        {
            return Say.Stays;
        }

        // why: without a fresh pass nobody can say which cards an agent works on
        if (tick.Scan is null)
        {
            return Say.Nothing;
        }

        return board.AutoMove ? Say.Goes : await StaysOff(card, board, links.Primary, tick, cancellationToken).ConfigureAwait(false);
    }

    // Auto-move off: the card says it, unless its closed issue moves it anyway
    private async ValueTask<Result<Say>> StaysOff(BoardCardRow card, BoardRow board, string primary, Tick tick, CancellationToken cancellationToken)
    {
        var said = tick.Closed.Contains(card.Id) ? Results.Success(Unit.Value) : await SayWhy(card, board, primary, cancellationToken).ConfigureAwait(false);
        return said.IsError ? said.Error : Say.Nothing;
    }

    // every pull request of the card left the open list: how the primary one ended, or null while nobody can say that of all of them
    private async ValueTask<Result<BoardPrClosed?>> PrimaryEnd(Links links, Tick tick, CancellationToken cancellationToken)
    {
        var primary = Results.Success<BoardPrClosed?>(value: null);
        foreach (var pr in links.All)
        {
            var ended = await Left(pr, tick, cancellationToken).ConfigureAwait(false);
            if (ended.IsError || ended.Value is null)
            {
                return ended;
            }

            if (string.Equals(pr, links.Primary, StringComparison.Ordinal))
            {
                primary = ended;
            }
        }

        return primary;
    }

    // why any move: a person who put the card somewhere after the merge has decided
    private static bool MovedSince(IReadOnlyList<BoardCardHistoryRow> history, DateTimeOffset since) =>
        history.Any(l => l.At >= since && (l.Change == BoardCardChange.Reopened || (l.Change == BoardCardChange.Moved && BoardAutoChain.IsPerson(l.Actor))));

    // the card's pull requests: the primary one and every other link it still holds
    internal static IEnumerable<string> Linked(IReadOnlyList<BoardCardHistoryRow> history, string? primary)
    {
        var replaced = history.Select(static l => l.Replaced).OfType<string>().Select(BoardSessionScope.NormalPr).ToHashSet(StringComparer.Ordinal);
        // why: a line that holds names its target
        return history
            .Where(static l => l.IsHold())
            .Select(static l => l.Target!)
            .Where(static t => string.Equals(BoardCardTarget.Kind(t), "pr", StringComparison.Ordinal))
            .Select(static t => BoardSessionScope.NormalPr(BoardCardTarget.Reference(t)))
            .Where(pr => !replaced.Contains(pr))
            .Concat(primary is null ? [] : [BoardSessionScope.NormalPr(primary)])
            .Distinct(StringComparer.Ordinal);
    }

    // how a pull request that is not in the open list ended: written down, remembered, or read now; null when nobody can say yet. Only a merge is final, so only a merge is written down
    private async ValueTask<Result<BoardPrClosed?>> Left(string pr, Tick tick, CancellationToken cancellationToken)
    {
        var none = Results.Success<BoardPrClosed?>(value: null);
        var kept = await Kept(pr, cancellationToken).ConfigureAwait(false);
        if (kept.IsError || kept.Value is not null)
        {
            return kept;
        }

        if (!BoardPr.TryParse(pr, out var slug, out var number) || memory.Holds(pr, clock.GetUtcNow()) || tick.Reads >= ReadsPerTick)
        {
            return none;
        }

        var listed = await finder.Listed(slug, tick.Read, cancellationToken).ConfigureAwait(false);
        return listed is { IsSuccess: true, Value: { CutOff: false } repo } ? await ReadOne(pr, repo, number, tick, cancellationToken).ConfigureAwait(false) : none;
    }

    // one pull request that left the list
    private async ValueTask<Result<BoardPrClosed?>> ReadOne(string pr, RepoHeads repo, int number, Tick tick, CancellationToken cancellationToken)
    {
        tick.Reads++;
        var link = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://{repo.Host}/{repo.Repo}/pull/{number}");
        var read = await pulls.Ending(link, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value.State != PullState.Merged)
        {
            // why an error too: a pull request that can't be read would take one of the tick's reads every time
            memory.Closed(pr, clock.GetUtcNow());
            return read.IsError ? read.Error : Results.Success<BoardPrClosed?>(value: null);
        }

        var found = new BoardPrClosed(pr, Merged: true, BoardPrCloseReason.Binding, []) { At = read.Value.At };
        var kept = await Keep(found, Key(pr), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : found;
    }

    // the merge written down for the pull request, or null
    private async ValueTask<Result<BoardPrClosed?>> Kept(string pr, CancellationToken cancellationToken)
    {
        var line = await store.Ledger.ByKey(Key(pr), cancellationToken).ConfigureAwait(false);
        if (line.IsError || line.Value is not { } found)
        {
            return line.IsError ? line.Error : Results.Success<BoardPrClosed?>(value: null);
        }

        var answer = store.Events.Payload<BoardPrClosed>(found);
        return answer.IsError ? answer.Error : answer.Value;
    }

    internal static string Key(string pr) => $"{EventTypes.BoardPrClosed}:{pr}:merged";

    private async ValueTask<Result<Unit>> Keep(BoardPrClosed answer, string key, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var appended = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardPrClosed, answer, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private async ValueTask<Result<Unit>> SayWhy(BoardCardRow card, BoardRow board, string pr, CancellationToken cancellationToken)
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

    private enum Say
    {
        Nothing,
        Goes,
        Stays,
    }

    private sealed record Standing(BoardCardRow Card, BoardRow Board, IReadOnlyList<BoardCardHistoryRow> History);

    private sealed record Links(string Primary, string[] All);

    // what one tick read, knows and how many single pull requests it has read
    private sealed class Tick(Dictionary<string, Result<RepoHeads?>> read, LocalWork local, SessionSnapshot? scan, IReadOnlySet<BoardCardId> closed)
    {
        public Dictionary<string, Result<RepoHeads?>> Read { get; } = read;

        public LocalWork Local { get; } = local;

        public SessionSnapshot? Scan { get; } = scan;

        public IReadOnlySet<BoardCardId> Closed { get; } = closed;

        public int Reads { get; set; }
    }
}
