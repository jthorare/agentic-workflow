using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Starts the first agent of a card (issue 6086), under the card's lock: an open of a work item in a worktree of its own, with the card's text as its
/// first message. It is the card's Mate of docs/teams/linux/seams.md section 3.
/// </summary>
internal sealed class CardFirstAgent(CardFirstLook look, CardFirstPlace places, CardFirstReadiness readiness, CardFirstRequest requests, IBoardCards cards, ICardWakes wakes, CardOldSession old)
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
        var found = await look.Look(card, lost, cancellationToken, CardWakeSentences.IsPress(message), message.Agent).ConfigureAwait(false);
        if (found.IsError || found.Value is not { } first)
        {
            return found.IsError ? found.Error : Results.Success<CardAgentTold?>(value: null);
        }

        return first.Asked
            ? await Beside(card, message, first, cancellationToken).ConfigureAwait(false)
            : await Start(card, message with { Launch = first.Launch.Value }, scrub, first, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Refuses a chosen agent, model or effort where another one holds the card (issue 6916), so no choice is dropped without a word.</summary>
    internal ValueTask<Result<Unit>> Choosable(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken, bool pressed = false) =>
        look.Choosable(card, message, cancellationToken, pressed);

    /// <summary>The effort recorded for <paramref name="launch"/>, or null when none was chosen.</summary>
    internal ValueTask<Result<string?>> EffortOf(LaunchId launch, CancellationToken cancellationToken) => look.EffortOf(launch, cancellationToken);

    /// <summary>Whether the card never had an agent and none starts: an agent session may start one then, on a card that is not its own.</summary>
    internal async ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var found = await look.Look(card, lost: false, cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : found.Value is { Asked: false, After: null };
    }

    /// <summary>What a kept message did to the card's agent.</summary>
    internal async ValueTask<Result<(bool Started, bool Resumed, string? Launch, string? Provider)>> Began(CardWake wake, CancellationToken cancellationToken)
    {
        var tie = await look.Tie(wake, cancellationToken).ConfigureAwait(false);
        if (tie.IsError)
        {
            return tie.Error;
        }

        if (tie.Value is { Carried: true } carried)
        {
            return (true, false, carried.Launch.Value, carried.Provider);
        }

        // why: a wake with no text is kept only to answer a repeat of it; a resumed wake with text still reads its provider before projection
        var continues = wake.Launch is not { } launch ? Results.Success<(bool Resumed, string? Provider)>((false, null)) : await look.Continues(launch, cancellationToken).ConfigureAwait(false);
        return continues.IsError ? continues.Error : (false, wake.Payload.Length == 0 && continues.Value.Resumed, null, continues.Value.Provider ?? tie.Value?.Provider);
    }

    /// <summary>Whether a start was ever asked for this message.</summary>
    internal async ValueTask<Result<bool>> Requested(CardWake wake, CancellationToken cancellationToken)
    {
        var tie = await look.Tie(wake, cancellationToken).ConfigureAwait(false);
        return tie.IsError ? tie.Error : tie.Value is not null;
    }

    /// <summary>Whether the start a waiting message asked for failed or was never asked.</summary>
    internal ValueTask<Result<bool>> Unstarted(CardWake wake, CancellationToken cancellationToken) =>
        Waiting(wake, static tie => tie.Unstarted, cancellationToken);

    /// <summary>Whether a waiting message is in the first message of a launch that has not failed.</summary>
    internal ValueTask<Result<bool>> Carried(CardWake wake, CancellationToken cancellationToken) =>
        Waiting(wake, static tie => tie is { Carried: true, Unstarted: false }, cancellationToken);

    private async ValueTask<Result<bool>> Waiting(CardWake wake, Func<FirstTie, bool> holds, CancellationToken cancellationToken)
    {
        if (wake.State != CardWakeState.Waiting)
        {
            return false;
        }

        var tie = await look.Tie(wake, cancellationToken).ConfigureAwait(false);
        return tie.IsError ? tie.Error : tie.Value is { } tied && holds(tied);
    }

    /// <summary>The answer for an agent that starts or runs when there is nothing to tell it.</summary>
    internal static CardAgentTold Same(NewCardWake message, string launch, string? provider = null) =>
        new(new CardWake(message.Card, message.Request, message.Hash, string.Empty, CardWakeState.Delivered) { Launch = launch }, launch, Run: null, Node: null, Note: null) { Provider = provider };

    private async ValueTask<Result<CardAgentTold?>> Beside(BoardCardDetail card, NewCardWake message, FirstStart first, CancellationToken cancellationToken)
    {
        var resolved = first.Provider is { } known
            ? Results.Success(known)
            : await look.DefaultOf(card.Card, cancellationToken, forRead: true).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        var provider = resolved.Value;
        if (message.Payload.Length == 0)
        {
            return Same(message, first.Launch.Value, provider) with { Started = true };
        }

        var linked = await Link(card.Card.Id, first.Launch, provider, cancellationToken).ConfigureAwait(false);
        var kept = linked.IsError ? linked.Error : await wakes.Add(message with { Launch = first.Launch.Value }, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, first.Launch.Value, Run: null, Node: null, CardWakeSentences.Waiting) { Provider = provider };
    }

    // why: what can refuse is asked before anything is written, and the message is kept before the session, so no session starts for a message the queue refuses
    private async ValueTask<Result<CardAgentTold?>> Start(BoardCardDetail card, NewCardWake message, Func<string, string> scrub, FirstStart first, CancellationToken cancellationToken)
    {
        var place = await places.Find(card, first.Tried, message.Repo, cancellationToken).ConfigureAwait(false);
        var brief = place.IsError ? place.Error : await readiness.Instructions(card, message, cancellationToken).ConfigureAwait(false);
        var open = brief.IsError ? brief.Error : await Ready(card, message, brief.Value.Agent, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var kept = await wakes.Add(message, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        // why: after the message is kept, so a refusal keeps it; before the link and the request, so no second agent starts beside an idle one
        var cleared = await Clear(first.Idle, cancellationToken).ConfigureAwait(false);
        if (cleared.IsError)
        {
            return cleared.Error;
        }

        // why: a message of a start that reached nobody goes into this one, and it is delivered only when the launch has started
        var (say, data, held) = Words(card, message, open.Value, first, scrub);
        var (agent, instructions, why) = brief.Value;
        var linked = await Link(card.Card.Id, first.Launch, agent, cancellationToken).ConfigureAwait(false);
        var sent = linked.IsError ? linked.Error : await requests.Send(card, (place.Value, first.Launch, agent, Chosen(card, message, agent), From: null, message.Model, message.Effort), (say, Brief(card, instructions, data), message.Request, held, data, message.Hash), scrub, cancellationToken).ConfigureAwait(false);
        return sent.IsError
            ? sent.Error
            : new CardAgentTold(kept.Value.Wake, first.Launch.Value, Run: null, Node: null, Note(first, why)) { Started = held.Contains(message.Request, StringComparer.Ordinal), Provider = agent };
    }

    /// <summary>All that a switch needs (issue 5696), or why the card can't have the chosen agent. It writes nothing.</summary>
    internal async ValueTask<Result<CardSwitchPlan>> Plan(BoardCardDetail card, NewCardWake message, LaunchRow old, CancellationToken cancellationToken)
    {
        var brief = await readiness.Successor(card, message, old, cancellationToken).ConfigureAwait(false);
        var place = brief.IsError ? brief.Error : await places.After(card, old, cancellationToken).ConfigureAwait(false);
        var found = place.IsError ? place.Error : await look.After(card, old, brief.Value.Agent, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is { Asked: false } next
            ? new CardSwitchPlan(old, next, place.Value, brief.Value.Agent, brief.Value.Brief, Handoff: string.Empty)
            : SindriErrors.WakeAgentUnreachable.With("The card links another session that Sindri can't prove is gone, so nothing was switched (fix: end that session)");
    }

    /// <summary>Asks for the new agent of a switch, after the old one has stopped (issue 5696).</summary>
    internal async ValueTask<Result<CardAgentTold>> Switch(BoardCardDetail card, NewCardWake message, CardSwitchPlan plan, Func<string, string> scrub, CancellationToken cancellationToken)
    {
        var first = plan.First;
        var open = await Ready(card, message, plan.Agent, cancellationToken).ConfigureAwait(false);
        var kept = open.IsError ? open.Error : await wakes.Add(message with { Launch = first.Launch.Value }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var cleared = await Clear(first.Idle, cancellationToken).ConfigureAwait(false);
        var linked = cleared.IsError ? cleared.Error : await Link(card.Card.Id, first.Launch, plan.Agent, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        var held = CardOpeningWords.Of(open.Value, message, first.Ids, CardSessionLinks.Of(card));
        var say = scrub(CardOpening.Switched(card, held.Typed, plan.Handoff));
        var model = message.Model ?? (string.Equals(plan.Agent, plan.Old.Target.Value, StringComparison.Ordinal) ? plan.Old.Model : null);
        var sent = await requests.Send(card, (plan.Place, first.Launch, plan.Agent, Chosen(card, message, plan.Agent), plan.Old.Id, model, message.Effort), (say, plan.Brief, message.Request, held.Requests, null, message.Hash), scrub, cancellationToken).ConfigureAwait(false);
        return sent.IsError ? sent.Error : new CardAgentTold(kept.Value.Wake, first.Launch.Value, Run: null, Node: null, Note: null) { Started = true, Provider = plan.Agent };
    }

    private static bool Chosen(BoardCardDetail card, NewCardWake message, string agent) =>
        message.Agent is not null && !string.Equals(agent, card.Card.Agent, StringComparison.Ordinal);

    // why: the choice is on the card before the message is kept, so a later pass of a start that stopped takes the same agent
    private async ValueTask<Result<IReadOnlyList<CardWake>>> Ready(BoardCardDetail card, NewCardWake message, string agent, CancellationToken cancellationToken)
    {
        var stored = await requests.Keep(card, agent, Chosen(card, message, agent), message.Request, cancellationToken).ConfigureAwait(false);
        return stored.IsError ? stored.Error : await wakes.Open(card.Card.Id, cancellationToken).ConfigureAwait(false);
    }

    private const string CheckoutFirst = " Before anything else, check out in this worktree the pull request or the branch that the card's file names. If another worktree has it checked out, leave it there, work on a new branch that starts from it, and say so.";

    private static string Brief(BoardCardDetail card, string brief, string? data) => data is not null && CardOpening.OwnWork(card) ? brief + CheckoutFirst : brief;

    // why: a slash command must be the whole first message, so a column's line goes alone and the card's text goes beside it, as a file
    // why the conversation is new, then why the agent is not the first of the order
    private static string? Note(FirstStart first, string? why) =>
        first.After is null ? why : why is null ? Fresh : $"{Fresh} {why}";

    // why the conversation is new, then why the agent is not the first of the order
    private static string? Note(FirstStart first, string? why) =>
        first.After is null ? why : why is null ? Fresh : $"{Fresh} {why}";

    private static (string Say, string? Data, IReadOnlyList<string> Requests) Words(BoardCardDetail card, NewCardWake message, IReadOnlyList<CardWake> open, FirstStart first, Func<string, string> scrub)
    {
        var line = string.Equals(message.Source, CardColumnLines.Source, StringComparison.Ordinal);
        if (line && !CardOpeningWords.Earlier(open, message.Request, first.Ids, CardSessionLinks.Of(card)))
        {
            return (message.Payload, scrub(CardOpening.Of(card, string.Empty, first.Worked)), [message.Request]);
        }

        // why: an earlier start's words are never lost, so they go first and a column's line waits for the end of that turn
        var others = line ? [.. open.Where(w => !string.Equals(w.Request, message.Request, StringComparison.Ordinal))] : open;
        // why: a message of a start that reached nobody goes into this one, and it is delivered only when the launch has started
        var held = CardOpeningWords.Of(others, line ? message with { Payload = string.Empty } : message, first.Ids, CardSessionLinks.Of(card));
        return (scrub(CardOpening.Of(card, held.Typed, first.Worked)), null, [.. held.Requests.Where(r => !line || !string.Equals(r, message.Request, StringComparison.Ordinal))]);
    }

    private async ValueTask<Result<Unit>> Clear(IReadOnlyList<LaunchRow> idle, CancellationToken cancellationToken)
    {
        foreach (var session in idle)
        {
            var ended = await old.End(session, cancellationToken).ConfigureAwait(false);
            if (ended.IsError)
            {
                return ended.Error;
            }
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> Link(BoardCardId card, LaunchId launch, string provider, CancellationToken cancellationToken)
    {
        var linked = await cards.Link(new BoardCardLinking(card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(provider, launch)), cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : Unit.Value;
    }
}
