using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Removes a card from its board or restores it, with the card's lock held (<see cref="ICardAutomationGate.Owner"/>), so no start or automated move on the card happens in between.
/// A card with a queued, running or waiting run is not removed. A restore of a card whose issue is closed, or can't be read, also turns hands-off on, so the closed-issue
/// cleanup doesn't take the card straight back off. A restore starts nothing: no binding reads this event.
/// </summary>
/// <param name="cards">The card writer.</param>
/// <param name="gate">The card's lock.</param>
/// <param name="runs">The card's runs in flight.</param>
/// <param name="views">The card and its board.</param>
/// <param name="issues">Which tracker issues are closed.</param>
/// <param name="callers">The caller.</param>
internal sealed class ArchiveBoardCardService(IBoardCards cards, ICardAutomationGate gate, ICardRuns runs, IViewReader views, IClosedIssueIndex issues, ICallerContextAccessor callers)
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
            var active = await runs.Active(card, cancellationToken).ConfigureAwait(false);
            if (active.IsError)
            {
                return active.Error;
            }

            if (active.Value.Count > 0)
            {
                var named = string.Join(", ", active.Value.Select(static r => r.Id.Value));
                return SindriErrors.CardConflict.With(string.Create(CultureInfo.InvariantCulture, $"The card {card.Value} has an active run ({named}). Wait for it or cancel it (sindri wf cancel <run>), then remove the card."));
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
        return BoardCardCalls.Answer(caller, written);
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

        var closed = await issues.Closed([new BoardIssueRef(key.Trim(), board.Value?.Repo)], cancellationToken).ConfigureAwait(false);
        return closed.IsError ? "Hands-off: the issue's state could not be read, so automatic cleanup is held"
            : closed.Value.Contains(key.Trim()) ? "Hands-off: the issue is closed, so automatic cleanup would remove the card again"
            : Results.Success<string?>(value: null);
    }
}
