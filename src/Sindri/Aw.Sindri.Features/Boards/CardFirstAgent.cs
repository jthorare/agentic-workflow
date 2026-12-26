using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Starts the first agent of a card (issue 6086), under the card's lock: an open of a work item in a worktree of its own, with the card's text as its
/// first message. It is the card's Mate of docs/teams/linux/seams.md section 3.
/// </summary>
internal sealed class CardFirstAgent(CardFirstLook look, CardFirstPlace places, CardFirstReadiness readiness, CardFirstRequest requests, IBoardCards cards, ICardWakes wakes)
{
    private const string Fresh = "The earlier conversation of the card's agent can't be continued, so a new agent started.";

    /// <summary>What became of the message; null when the card gets no agent of its own here.</summary>
    /// <param name="card">The card.</param>
    /// <param name="message">The message.</param>
    /// <param name="scrub">Redacts.</param>
    /// <param name="lost">True when a resume found that the old conversation can't go on.</param>
    /// <param name="cancellationToken">Cancels the reads and writes.</param>
    internal async ValueTask<Result<CardAgentTold?>> Tell(BoardCardDetail card, NewCardWake message, Func<string, string> scrub, bool lost, CancellationToken cancellationToken)
    {
        var found = await look.Look(card, lost, cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is not { } first)
        {
            return found.IsError ? found.Error : Results.Success<CardAgentTold?>(value: null);
        }

        return first.Asked
            ? await Beside(card, message, first.Launch, cancellationToken).ConfigureAwait(false)
            : await Start(card, message with { Launch = first.Launch.Value }, scrub, first, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether the card never had an agent and none starts: an agent session may start one then, on a card that is not its own.</summary>
    internal async ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var found = await look.Look(card, lost: false, cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : found.Value is { Asked: false, After: null };
    }

    /// <summary>What a kept message did to the card's agent.</summary>
    internal ValueTask<Result<(bool Started, bool Resumed)>> Began(CardWake wake, CancellationToken cancellationToken) => look.Began(wake, cancellationToken);

    /// <summary>The answer for an agent that starts or runs when there is nothing to tell it.</summary>
    internal static CardAgentTold Same(NewCardWake message, string launch) =>
        new(new CardWake(message.Card, message.Request, message.Hash, string.Empty, CardWakeState.Delivered) { Launch = launch }, launch, Run: null, Node: null, Note: null);

    private async ValueTask<Result<CardAgentTold?>> Beside(BoardCardDetail card, NewCardWake message, LaunchId launch, CancellationToken cancellationToken)
    {
        if (message.Payload.Length == 0)
        {
            return Same(message, launch.Value) with { Started = true };
        }

        var linked = await Link(card.Card.Id, launch, cancellationToken).ConfigureAwait(false);
        var kept = linked.IsError ? linked.Error : await wakes.Add(message with { Launch = launch.Value }, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, launch.Value, Run: null, Node: null, CardWakeSentences.Waiting);
    }

    // why: what can refuse is asked before anything is written, and the message is kept before the session, so no session starts for a message the queue refuses
    private async ValueTask<Result<CardAgentTold?>> Start(BoardCardDetail card, NewCardWake message, Func<string, string> scrub, FirstStart first, CancellationToken cancellationToken)
    {
        var place = await places.Find(card, first.Tried, message.Repo, cancellationToken).ConfigureAwait(false);
        var brief = place.IsError ? place.Error : await readiness.Instructions(card, message, cancellationToken).ConfigureAwait(false);
        if (brief.IsError)
        {
            return brief.Error;
        }

        // why: a slash command must be the whole first message, so a column's line goes alone and the card's text goes beside it, as a file
        var alone = string.Equals(message.Source, CardColumnLines.Source, StringComparison.Ordinal);
        var say = alone ? message.Payload : scrub(CardOpening.Of(card.Card, message.Payload, CardWakeSentences.IsPerson(message.Source), first.After));
        var data = alone ? scrub(CardOpening.Of(card.Card, string.Empty, person: false, first.After)) : null;
        var kept = await wakes.Add(message with { Payload = say }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var linked = await Link(card.Card.Id, first.Launch, cancellationToken).ConfigureAwait(false);
        var sent = linked.IsError ? linked.Error : await requests.Send(card, (place.Value, first.Launch), (say, brief.Value, message.Request, data), scrub, cancellationToken).ConfigureAwait(false);
        if (sent.IsError)
        {
            return sent.Error;
        }

        // why: the message is the session's first one, so it is never typed into it again
        var taken = await wakes.Sent(card.Card.Id, message.Request).ConfigureAwait(false);
        return taken.IsError
            ? taken.Error
            : new CardAgentTold(kept.Value.Wake with { State = CardWakeState.Delivered }, first.Launch.Value, Run: null, Node: null, first.After is null ? null : Fresh) { Started = true };
    }

    private async ValueTask<Result<Unit>> Link(BoardCardId card, LaunchId launch, CancellationToken cancellationToken)
    {
        var linked = await cards.Link(new BoardCardLinking(card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(launch)), cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : Unit.Value;
    }
}
