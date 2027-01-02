using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Decides who works on a red pull request (issue 5979), under the lock of its card (<see cref="ICardAutomationGate"/>), so hands-off lands before all of it or after it. A pull request without a card,
/// a hands-off card, a card off its board and a card in its board's last column wake nobody. Then the runs are read (<see cref="BoardWakeRuns"/>), then the card's own agent gets the message (<see cref="BoardWakeMessenger"/>).
/// Only a card with no open run and no agent to go on gets a new one. A comment never starts one: a new agent would not be told whose comments to act on, nor to mark its replies. A run can ask for hours, so the forge is read first: a commit that is no longer the red head of an open pull request wakes nobody.
/// </summary>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="pulls">Reads the pull request.</param>
/// <param name="lookup">Finds the card of a pull request.</param>
/// <param name="runs">What the run rows say.</param>
/// <param name="messenger">Tells the card's agent.</param>
/// <param name="mainRed">Says whether the base branch fails the same checks.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardCardWaker(ICardAutomationGate gate, IPullRequests pulls, BoardSettleLookup lookup, BoardWakeRuns runs, BoardWakeMessenger messenger, BoardMainRed mainRed) : IBoardWakePort
{
    public async ValueTask<Result<BoardWoken>> Wake(BoardWakeAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var found = await lookup.FindByPr(ask.Pr, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { Archived: false } card)
        {
            return new BoardWoken(BoardWakeBranch.Skip, Card: null, ask.Comment ? "no card holds this pull request, and a comment starts no agent" : "no card on a board holds this pull request") { EventKey = ask.EventKey };
        }

        // why: before the card's lock, which must not wait for the forge
        var (told, skip, there) = await Read(ask, card.Id, cancellationToken).ConfigureAwait(false);
        if (skip is not null)
        {
            return skip with { EventKey = told.EventKey };
        }

        var woken = await gate.Automated(card.Id, (row, ct) => Held((told, there), row, ct), cancellationToken).ConfigureAwait(false);
        if (woken.IsError)
        {
            return string.Equals(woken.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
                ? new BoardWoken(BoardWakeBranch.Skip, card.Id, "the card is hands-off")
                : woken.Error;
        }

        return woken.Value with { EventKey = told.EventKey };
    }

    // the ask with what the forge says now, and why nobody is woken when the pull request moved on
    private async ValueTask<(BoardWakeAsk Ask, BoardWoken? Skip, BaseRed There)> Read(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var link = PrWaitBlock.LinkOf(ask.Pr);
        var read = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            // why: a conflict is told once per head and base, and only the forge says the base; a red commit was said by its event
            return (ask, ask.Conflict ? new BoardWoken(BoardWakeBranch.Skip, card, "the pull request can't be read now") { AskAgain = true } : null, default);
        }

        if (ask.Comment)
        {
            return Commented(ask, card, read.Value);
        }

        var now = ask with { HeadSeen = true };

        if (MovedOn(ask, read.Value))
        {
            if (!ask.Conflict)
            {
                // why: a line that still waits for this commit would tell the agent later that CI is red; a failed take back leaves it as it was
                _ = await messenger.Drop(ask, card, cancellationToken).ConfigureAwait(false);
            }

            return (now, new BoardWoken(BoardWakeBranch.Skip, card, WhyOver(ask)), default);
        }

        if (ask.Conflict)
        {
            if (await ReadBaseHead(link, read.Value.Base, cancellationToken).ConfigureAwait(false) is not { } head)
            {
                return (now, new BoardWoken(BoardWakeBranch.Skip, card, "the pull request's base branch can't be read now") { AskAgain = true }, default);
            }

            now = now with { BaseSha = head };
        }

        // why: read here, before the card's lock
        return (now, null, ask.RedChecks ? await mainRed.FailsToo(link, read.Value, cancellationToken).ConfigureAwait(false) : default);
    }

    private static string WhyOver(BoardWakeAsk ask) =>
        ask.Conflict ? "the pull request no longer conflicts at this commit"
        : ask.ProofFailed ? "the commit is no longer the head of an open pull request"
        : "the commit is no longer the red head of an open pull request";

    // why: a comment asks for work whatever the head and the checks say. It brings no head, so the forge's says whether the card waits for the base branch
    private static (BoardWakeAsk Ask, BoardWoken? Skip, BaseRed There) Commented(BoardWakeAsk ask, BoardCardId card, PullView pull) =>
        (ask with { HeadSha = pull.HeadSha }, pull.State == PullState.Open ? null : new BoardWoken(BoardWakeBranch.Skip, card, "the pull request is not open"), default);

    private async ValueTask<string?> ReadBaseHead(string link, string branch, CancellationToken cancellationToken)
    {
        if (RepoOf(link) is not { } repo)
        {
            return null;
        }

        var head = await pulls.BranchHead(repo, branch, cancellationToken).ConfigureAwait(false);
        return head.IsError ? null : head.Value;
    }

    private static PullRepo? RepoOf(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length >= 2 ? new PullRepo(uri.Host, segments[0], segments[1]) : null;
    }

    // why: a forge that still computes whether the pull request merges leaves it a conflict, because its event said so
    private static bool MovedOn(BoardWakeAsk ask, PullView pull) =>
        pull.State != PullState.Open
        || !pull.HeadSha.StartsWith(ask.HeadSha, StringComparison.OrdinalIgnoreCase)
        || (ask.Conflict ? pull.Mergeable == true : ask.RedChecks && NothingFailed(pull.Checks, pull.HeadSha));

    // why: a cancelled check ran nothing to the end, so the card names it as cancelled and not as CI failing (#6883). There is nothing for the agent to fix
    private static bool NothingFailed(PullChecks checks, string head) =>
        string.Equals(checks.Sha, head, StringComparison.Ordinal) && (checks.State == PullChecksState.Passing || CheckConclusions.OnlyCancelled(checks.Runs ?? []));

    private async ValueTask<Result<BoardWoken>> Held((BoardWakeAsk Ask, BaseRed There) at, BoardCardRow card, CancellationToken cancellationToken)
    {
        var (ask, there) = at;
        // why: finished work stays finished: only a person writes to the agent of a card in the last column
        var last = await lookup.LastColumn(card, cancellationToken).ConfigureAwait(false);
        if (last.IsError)
        {
            return last.Error;
        }

        if (string.Equals(card.Column, last.Value, StringComparison.Ordinal))
        {
            return new BoardWoken(BoardWakeBranch.Skip, card.Id, "the card is in the last column");
        }

        var read = await ReadRuns(ask, card.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value.Busy is { } busy)
        {
            return new BoardWoken(BoardWakeBranch.Skip, card.Id, busy.Reason) { AskAgain = busy.AskAgain };
        }

        var waits = ask.RedChecks ? await mainRed.Say(ask, card, there, cancellationToken).ConfigureAwait(false) : Results.Success(value: false);
        if (waits.IsError || waits.Value)
        {
            return waits.IsError ? waits.Error : await WaitForBase(ask, card.Id, cancellationToken).ConfigureAwait(false);
        }

        return await TellOrStart(ask, card, read.Value.CardRun, cancellationToken).ConfigureAwait(false);
    }

    // why: the agent is not told now, so a line of an older head that still waits would reach it first
    private async ValueTask<Result<BoardWoken>> WaitForBase(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var older = await messenger.DropOlder(ask, card, cancellationToken).ConfigureAwait(false);
        return older.IsError ? older.Error : new BoardWoken(BoardWakeBranch.Skip, card, "the base branch fails the same check") { AskAgain = true };
    }

    // why a failed proof always steps aside: its run is a run of the card, so an event run that only waits would wait for it in turn
    // why: a conflict or a comment does not wait behind a red-check run that only waits for the base branch
    private async ValueTask<Result<(BoardWakeBusy? Busy, bool CardRun)>> ReadRuns(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var aside = ask.ProofFailed || ask.RedChecks
            ? Results.Success(value: ask.ProofFailed)
            : await mainRed.Waits(ask.Pr, ask.HeadSha, card, cancellationToken).ConfigureAwait(false);
        return aside.IsError ? aside.Error : await runs.Read(ask, card, aside.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardWoken>> TellOrStart(BoardWakeAsk ask, BoardCardRow card, bool cardRun, CancellationToken cancellationToken)
    {
        var told = await messenger.Tell(ask, card.Id, cancellationToken).ConfigureAwait(false);
        if (told.IsError)
        {
            return told.Error;
        }

        if (told.Value is { } answer)
        {
            return answer;
        }

        if (cardRun)
        {
            return new BoardWoken(BoardWakeBranch.Skip, card.Id, "the card's run is between two agents and goes on by itself") { AskAgain = true };
        }

        return ask.Comment
            ? new BoardWoken(BoardWakeBranch.Skip, card.Id, "no agent of the card to go on with, and a comment starts none")
            : await Start(ask, card.Id, cancellationToken).ConfigureAwait(false);
    }

    // why: a line kept while nobody could take it goes back first, so the new agent is not told a second time by a later one
    private async ValueTask<Result<BoardWoken>> Start(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var dropped = await messenger.Drop(ask, card, cancellationToken).ConfigureAwait(false);
        return dropped.IsError ? dropped.Error : new BoardWoken(BoardWakeBranch.Start, card, "no agent of the card is running");
    }
}
