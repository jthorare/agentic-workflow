using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Decides who works on a red pull request (issue 5979), under the lock of its card (<see cref="ICardAutomationGate"/>), so hands-off lands before all of it or after it. A pull request without a card,
/// a hands-off card and a card off its board wake nobody. Then the runs are read (<see cref="BoardWakeRuns"/>), then the card's own agent gets the message (<see cref="BoardWakeMessenger"/>).
/// Only a card with no open run and no agent to go on gets a new one. A run can ask for hours, so the forge is read first: a commit that is no longer the red head of an open pull request wakes nobody.
/// </summary>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="pulls">Reads the pull request.</param>
/// <param name="lookup">Finds the card of a pull request.</param>
/// <param name="runs">What the run rows say.</param>
/// <param name="messenger">Tells the card's agent.</param>
internal sealed class BoardCardWaker(ICardAutomationGate gate, IPullRequests pulls, BoardSettleLookup lookup, BoardWakeRuns runs, BoardWakeMessenger messenger) : IBoardWakePort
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
            return new BoardWoken(BoardWakeBranch.Skip, Card: null, "no card on a board holds this pull request");
        }

        // why: before the card's lock, which must not wait for the forge
        if (await MovedOn(ask, cancellationToken).ConfigureAwait(false))
        {
            return new BoardWoken(BoardWakeBranch.Skip, card.Id, "the commit is no longer the red head of an open pull request");
        }

        var woken = await gate.Automated(card.Id, (row, ct) => Held(ask, row, ct), cancellationToken).ConfigureAwait(false);
        return woken.IsError && string.Equals(woken.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
            ? new BoardWoken(BoardWakeBranch.Skip, card.Id, "the card is hands-off")
            : woken;
    }

    // why: a pull request that can't be read counts as red, because its event said so
    private async ValueTask<bool> MovedOn(BoardWakeAsk ask, CancellationToken cancellationToken) =>
        await pulls.Get(PrWaitBlock.LinkOf(ask.Pr), cancellationToken).ConfigureAwait(false) is { IsSuccess: true } read
        && (read.Value.State != PullState.Open
            || !read.Value.HeadSha.StartsWith(ask.HeadSha, StringComparison.OrdinalIgnoreCase)
            || (read.Value.Checks.State == PullChecksState.Passing && string.Equals(read.Value.Checks.Sha, read.Value.HeadSha, StringComparison.OrdinalIgnoreCase)));

    private async ValueTask<Result<BoardWoken>> Held(BoardWakeAsk ask, BoardCardRow card, CancellationToken cancellationToken)
    {
        var read = await runs.Read(ask, card.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value.Busy is { } busy)
        {
            return new BoardWoken(BoardWakeBranch.Skip, card.Id, busy.Reason) { AskAgain = busy.AskAgain };
        }

        var told = await messenger.Tell(ask, card.Id, cancellationToken).ConfigureAwait(false);
        if (told.IsError)
        {
            return told.Error;
        }

        if (told.Value is { } answer)
        {
            return answer;
        }

        return read.Value.CardRun
            ? new BoardWoken(BoardWakeBranch.Skip, card.Id, "the card's run is between two agents and goes on by itself") { AskAgain = true }
            : await Start(ask, card.Id, cancellationToken).ConfigureAwait(false);
    }

    // why: a line kept while nobody could take it goes back first, so the new agent is not told a second time by a later one
    private async ValueTask<Result<BoardWoken>> Start(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var dropped = await messenger.Drop(ask, card, cancellationToken).ConfigureAwait(false);
        return dropped.IsError ? dropped.Error : new BoardWoken(BoardWakeBranch.Start, card, "no agent of the card is running");
    }
}
