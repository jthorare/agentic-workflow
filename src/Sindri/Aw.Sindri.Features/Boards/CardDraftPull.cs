using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The card side of 'open_draft_pr' (issue 6750): after the push and the open, the card holds the pull request as its main link. A card left of 'Drafts' moves there when Auto-move is on, and
/// says why it stays when it is off. A run that a column binding started only links: the binding's own rule decides where its card goes (issue 5567).
/// </summary>
/// <param name="pulls">Pushes and opens.</param>
/// <param name="store">The board views and the ledger.</param>
/// <param name="runs">Reads what started the run.</param>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="cards">The card writer.</param>
/// <param name="time">Paces the retry of a write the views were not ready for.</param>
/// <param name="log">Says what a card did not get.</param>
internal sealed partial class CardDraftPull(IDraftPullPort pulls, BoardBindings store, IWorkflowRunStore runs, ICardAutomationGate gate, IBoardCards cards, TimeProvider time, ILogger<CardDraftPull> log) : IDraftPullPort
{
    public async ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var made = await pulls.Publish(ask, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made;
        }

        // why best effort: the pull request is open already, so a card that refuses (hands-off, removed, held by other work) is no reason to fail the step
        try
        {
            var shown = await gate.Automated(ask.Card, (card, ct) => Show(ask, card, NameOf(made.Value), ct), cancellationToken).ConfigureAwait(false);
            if (shown.IsError)
            {
                Refused(log, ask.Card.Value, made.Value.Link, shown.Error.Code);
            }
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)   // boundary: as above
        {
            Failed(log, e, ask.Card.Value, made.Value.Link);
        }

        return made;
    }

    // 'https://host/owner/name/pull/7' is 'owner/name#7'
    private static string NameOf(DraftPullMade made)
    {
        var path = new Uri(made.Link).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return BoardPr.Format(path[0] + "/" + path[1], made.Number);
    }

    private async ValueTask<Result<Unit>> Show(DraftPullAsk ask, BoardCardRow card, string pr, CancellationToken cancellationToken)
    {
        var link = new BoardCardLinking(card.Id, BoardCardLinkKind.Pr, pr, Primary: true, From: "run " + ask.Run.Value);
        var linked = await CardWrites.WhenViewsAreReady(ct => cards.Link(link, ct), time, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        var run = await runs.Get(ask.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        var bound = run.Value is { } started && BoardRunTrigger.Parse(started.Trigger) is not null;
        return bound ? Unit.Value : await Arrive(ask, card, linked.Value.Card.Version, cancellationToken).ConfigureAwait(false);
    }

    // the card goes to 'Drafts', or says why it doesn't; one that is there or further right stays
    private async ValueTask<Result<Unit>> Arrive(DraftPullAsk ask, BoardCardRow card, long version, CancellationToken cancellationToken)
    {
        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        if (board.Value is not { } found || BoardCardRules.Column(found.Columns, BoardPrOnlyCard.Drafts) is not { } drafts || !LeftOf(found.Columns, card.Column, drafts))
        {
            return Unit.Value;
        }

        if (!found.AutoMove)
        {
            return await Say(ask, card, drafts, cancellationToken).ConfigureAwait(false);
        }

        var move = new BoardCardMoving(card.Id, drafts, version, Automated: true) { Run = ask.Run };
        var moved = await CardWrites.WhenViewsAreReady(ct => cards.Move(move, ct), time, cancellationToken).ConfigureAwait(false);
        return moved.IsError ? moved.Error : Unit.Value;
    }

    private static bool LeftOf(IReadOnlyList<string> columns, string column, string other) =>
        columns.TakeWhile(c => !string.Equals(c, other, StringComparison.Ordinal)).Contains(column, StringComparer.OrdinalIgnoreCase);

    private async ValueTask<Result<Unit>> Say(DraftPullAsk ask, BoardCardRow card, string drafts, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var said = new BoardBindingSettled(card.Id, Moved: false, BoardAutoMoveReasons.PullRequestOpen, drafts, ask.Run);
        var entry = store.Events.Entry(EventTypes.BoardBindingSettled, said, $"board.pull.shown:{ask.Run.Value}:{card.Id.Value}");
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The card {Card} did not get the pull request {Link} ({Code})")]
    private static partial void Refused(ILogger logger, string card, string link, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Showing the pull request {Link} on the card {Card} failed")]
    private static partial void Failed(ILogger logger, Exception error, string card, string link);
}
