using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Removes a card from its board or restores it, with the card's lock held (<see cref="ICardAutomationGate.Owner"/>), so no start or automated move on the card happens in between.
/// A card's own agent does not remove it (<see cref="CardOwnAgent"/>); every other caller may.
/// A card with a queued, running or waiting run is not removed. A restore of a card whose issue is closed, or can't be read, also turns hands-off on, so the closed-issue
/// cleanup doesn't take the card straight back off. A restore starts nothing: no binding reads this event.
/// A removed card made from an issue key also records the Linear issue Sindri knows by that key, so it stays removed when the issue changes teams (issue 6674).
/// </summary>
/// <param name="cards">The card writer.</param>
/// <param name="gate">The card's lock.</param>
/// <param name="runs">The card's runs in flight.</param>
/// <param name="views">The card and its board.</param>
/// <param name="issues">Which tracker issues are closed.</param>
/// <param name="callers">The caller.</param>
/// <param name="titles">The issues Sindri knows by their key, or null when none are read.</param>
[AwUngatedCommand]
internal sealed class ArchiveBoardCardService(IBoardCards cards, ICardAutomationGate gate, ICardRuns runs, IBoardViewReader views,
    IClosedIssueIndex issues, ICallerContextAccessor callers, IIssueTitleLookup? titles = null)
    : IService<ArchiveBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(ArchiveBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "ArchiveBoardCard");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        return card.IsError
            ? card.Error
            : await gate.Owner(card.Value, ct => Write(caller.Value, card.Value, request, ct), cancellationToken).ConfigureAwait(false);
    }

    // with the lock held: the checks, then the write
    private async ValueTask<Result<BoardCardResponse>> Write(CallerContext caller, BoardCardId card, ArchiveBoardCardRequest request, CancellationToken cancellationToken)
    {
        string? hold = null;
        if (request.Archived)
        {
            if (await OwnAgentRefusal(caller, card, cancellationToken).ConfigureAwait(false) is { } refused)
            {
                return refused;
            }

            if (await RunRefusal(caller, card, cancellationToken).ConfigureAwait(false) is { } running)
            {
                return running;
            }
        }
        else
        {
            var held = await Hold(card, cancellationToken).ConfigureAwait(false);
            if (held.IsError)
            {
                return held.Error;
            }

            hold = held.Value;
        }

        var written = await cards.SetRemoved(new BoardCardArchiving(card, request.Archived, request.Version, hold), cancellationToken).ConfigureAwait(false);
        if (request.Archived && written.IsSuccess)
        {
            await RecordIssue(written.Value.Card, cancellationToken).ConfigureAwait(false);
        }

        return BoardCardCalls.Answer(caller, written);
    }

    // drops the card's waiting run, then refuses the removal when another run is still there
    private async ValueTask<Error?> RunRefusal(CallerContext caller, BoardCardId card, CancellationToken cancellationToken)
    {
        // why: a run that only waits has started nothing, so it goes with the card as it does on a move
        var waiting = await runs.Active(card, cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        foreach (var run in waiting.Value.Where(static r => r.Status == WorkflowRunStatus.Queued && BoardRunOrigin.EnteredColumn(r.Trigger) is not null))
        {
            _ = await runs.CancelQueued(run.Id, caller.Actor, cancellationToken).ConfigureAwait(false);
        }

        var active = await runs.Active(card, cancellationToken).ConfigureAwait(false);
        if (active.IsError)
        {
            return active.Error;
        }

        if (active.Value.Count == 0)
        {
            return null;
        }

        var named = string.Join(", ", active.Value.Select(static r => r.Id.Value));
        return SindriErrors.CardConflict.With($"The card {card.Value} has an active run ({named}). Wait for it or cancel it (sindri wf cancel <run>), then remove the card.");
    }

    // why: an agent must not take its own work off the board; only a session Sindri launched says which agent it is
    private async ValueTask<Error?> OwnAgentRefusal(CallerContext caller, BoardCardId card, CancellationToken cancellationToken)
    {
        if (caller.Launch is not { } launch)
        {
            return null;
        }

        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : null;   // no card: the writer says so
        }

        var own = await CardOwnAgent.Is(views, detail, launch, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        return own.Value
            ? SindriErrors.AuthRefused.With($"Card {card.Value} is this session's own card, and a card's agent can't remove it (fix: move it one column back: sindri board card move {card.Value} --column <column>)")
            : null;
    }

    // why: the removal is written already, so an issue that can't be read or recorded leaves it standing; a sync that runs before the key changes records it too
    private async ValueTask RecordIssue(BoardCardRow card, CancellationToken cancellationToken)
    {
        if (titles is null || card.IssueKey?.Trim() is not { Length: > 0 } key || card.Source?.Same(BoardCardIds.OfIssueKey(key)) != true)
        {
            return;
        }

        if (await titles.Find(key, cancellationToken).ConfigureAwait(false) is not { Source: { Kind: BoardCardSource.Linear } source })
        {
            return;
        }

        // why: only when the upsert lands on this card: it is off its board then, so the upsert records the issue and changes nothing else
        var standing = await BoardCardStanding.Of(views, card.Board, source, key, cancellationToken).ConfigureAwait(false);
        if (standing.IsSuccess && standing.Value == card.Id)
        {
            _ = await cards.Upsert(new BoardCardUpsert(card.Board, source, card.Title, key, card.Column), cancellationToken).ConfigureAwait(false);
        }
    }

    // why hands-off must go on with a restore, or null: a card the writer will refuse or leave as it is needs none
    private async ValueTask<Result<string?>> Hold(BoardCardId card, CancellationToken cancellationToken)
    {
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        // why: the views can still show a card just removed as on its board; asking for a card that is on it only costs the read
        if (read.Value?.Card is not { HandsOff: false, IssueKey: { } key } row || string.IsNullOrWhiteSpace(key))
        {
            return Results.Success<string?>(value: null);
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, row.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        return Results.Success(await ClosedIssueHold.Reason(issues, key, board.Value?.Repo, cancellationToken).ConfigureAwait(false));
    }
}
