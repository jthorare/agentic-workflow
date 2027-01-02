using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>A message for a card where no agent runs (issues 6030 and 6086): the ended conversation goes on, or the card's first agent starts.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class CardAgentStarts(CardAgentResume resume, ICardWakes wakes, ITextScrubber scrubber, CardFirstAgent? first = null, CardResumeGate? gate = null, CardStartPlaces? places = null, CardAgentSwitch? swap = null)
{
    private const string NotBack = "No agent of this card runs, and bringing this one back is not built yet; nothing was sent or started";
    private const string StepLost = "The conversation of this step's agent can't go on, and can't come back. Your message is kept. Press Start to give it to a new agent.";
    private const string Closing = "The card's run is still open. Your message goes in after the run ends.";

    /// <summary>What a message does while a workflow step's agent is on its way to the card: it waits for that agent; null when none is.</summary>
    internal async ValueTask<Result<CardAgentTold?>> Coming(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        // why: a chosen agent, model or effort takes the place of the card's own one, or is refused, before anything is kept
        if (await Choose(card, message, cancellationToken).ConfigureAwait(false) is { } decided)
        {
            return decided;
        }

        var coming = places?.Seat is not { } seat ? Results.Success<LaunchId?>(value: null) : await seat.Coming(card.Card.Id, cancellationToken).ConfigureAwait(false);
        if (coming.IsError || coming.Value is not { } launch)
        {
            return coming.IsError ? coming.Error : Results.Success<CardAgentTold?>(value: null);
        }

        var provider = await ProviderOf(launch, cancellationToken).ConfigureAwait(false);

        // why: with no text there is nothing to keep, and no agent starts beside the one that comes
        if (message.Payload.Length == 0)
        {
            return CardFirstAgent.Same(message, launch.Value, provider) with { Started = true };
        }

        var kept = await wakes.Add(message with { Launch = launch.Value }, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, launch.Value, Run: null, Node: null, CardWakeSentences.Waiting) { Provider = provider };
    }

    private async ValueTask<string?> ProviderOf(LaunchId launch, CancellationToken cancellationToken) =>
        await resume.Row(launch.Value, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } row ? row.Value?.Target.Value : null;

    /// <summary>Resumes, starts, or keeps the message for an agent that is not proven gone.</summary>
    internal async ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        // why: while the new agent of a switch is on its way, the old conversation could still be resumed beside it
        if (swap is not null && await swap.Arriving(card, message, cancellationToken).ConfigureAwait(false) is { } waits)
        {
            return waits;
        }

        var found = string.Equals(message.Source, CardColumnLines.Source, StringComparison.Ordinal)
            ? await resume.FindOwn(card, cancellationToken).ConfigureAwait(false)
            : await resume.Find(card, besideForeign: string.Equals(message.Source, BoardWakeMessenger.Source, StringComparison.Ordinal), cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } conversation)
        {
            return await NoneToBringBack(card, message, cancellationToken).ConfigureAwait(false);
        }

        // why: a person's message is for the agent they saw, so it is aimed at it: only a launch that continues that conversation takes it
        var aimed = message with { Launch = conversation.Seen };
        if (conversation.Closing)
        {
            return await Held(aimed, conversation.Provider, cancellationToken).ConfigureAwait(false);
        }

        return conversation.Gone is { } last
            ? await Resume(card, last, aimed, cancellationToken).ConfigureAwait(false)
            : await Unproven(aimed, conversation.Seen, cancellationToken).ConfigureAwait(false);
    }

    // why: no conversation of the card's to go on with: a first agent, but never in place of a step's agent that can't come back
    private async ValueTask<Result<CardAgentTold>> NoneToBringBack(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var stuck = await resume.NoWayBack(card, cancellationToken).ConfigureAwait(false);
        return stuck.IsError ? stuck.Error
            : stuck.Value is { } at && !CardWakeSentences.IsPress(message) ? await Stays(message with { Launch = at.Launch }, SindriErrors.WakeAgentUnreachable.With(at.Why), at.Why, at.Provider, cancellationToken).ConfigureAwait(false)   // why: aimed at the card's linked session, so a later Start takes it along
            : await Start(card, message, lost: false, SindriErrors.WakeNotBuilt.With(NotBack), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What a kept message did to the card's agent, and the launch that got it with its first message.</summary>
    internal async ValueTask<Result<(bool Started, bool Resumed, string? Launch, string? Provider)>> Began(CardWake wake, CancellationToken cancellationToken) =>
        first is null ? (false, false, null, null) : await first.Began(wake, cancellationToken).ConfigureAwait(false);

    /// <summary>Whether a first start was ever asked for this message.</summary>
    internal async ValueTask<Result<bool>> Requested(CardWake wake, CancellationToken cancellationToken) =>
        first is null ? false : await first.Requested(wake, cancellationToken).ConfigureAwait(false);

    /// <summary>Whether the start a message asked for failed or was never asked, so the same call may start the next one.</summary>
    internal async ValueTask<Result<bool>> Unstarted(CardWake wake, CancellationToken cancellationToken)
    {
        var own = first is null ? Results.Success(value: false) : await first.Unstarted(wake, cancellationToken).ConfigureAwait(false);
        return own.IsError || own.Value || wake.State != CardWakeState.Waiting || wake.Launch is not { } launch
            ? own
            : await resume.Unasked(LaunchId.From(launch), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether a waiting message is in the first message of a launch that has not failed.</summary>
    internal async ValueTask<Result<bool>> Carried(CardWake wake, CancellationToken cancellationToken) =>
        first is null ? false : await first.Carried(wake, cancellationToken).ConfigureAwait(false);

    /// <summary>Whether the card never had an agent and none starts.</summary>
    internal async ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken) =>
        first is null ? false : await first.Never(card, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="CardAgentResume.Spent"/>
    internal ValueTask<Result<(int Starts, bool Stalled)>> Spent(string launch, DateTimeOffset since, CancellationToken cancellationToken) =>
        resume.Spent(launch, since, cancellationToken);

    /// <summary>Whether the ended agent of the launch can be said to come back by itself.</summary>
    internal async ValueTask<Result<bool>> Promised(LaunchId launch, CancellationToken cancellationToken)
    {
        var written = await resume.Written(launch.Value, cancellationToken).ConfigureAwait(false);
        if (written.IsError || !written.Value || gate is null)
        {
            return written;
        }

        var row = await resume.Row(launch.Value, cancellationToken).ConfigureAwait(false);
        var hold = row.IsError || row.Value is null ? Results.Success<CardResumeHold?>(value: null) : await gate.Blocks(row.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError || hold.IsError ? row.IsError ? row.Error : hold.Error : hold.Value is null && ComesByItself(row.Value);
    }

    // why: an unknown launch is left to what holds it
    private static bool ComesByItself(LaunchRow? ended) => ended is null || CardAgents.ComesBackUnasked(ended.Target.Value);

    /// <inheritdoc cref="CardAgentResume.Row"/>
    internal ValueTask<Result<LaunchRow?>> Row(string launch, CancellationToken cancellationToken) => resume.Row(launch, cancellationToken);

    /// <inheritdoc cref="CardAgentResume.Coming"/>
    internal ValueTask<Result<int>> AtTrust(BoardCardDetail card, CancellationToken cancellationToken) => resume.AtTrust(card, cancellationToken);

    internal ValueTask<Result<bool>> Coming(string launch, CancellationToken cancellationToken) => resume.Coming(launch, cancellationToken);

    /// <summary>
    /// A new agent in place of an ended one that can never go on. The message and the ones that still wait for the card go into its first message,
    /// in the order they were sent. <paramref name="why"/> when the card gets none.
    /// </summary>
    internal ValueTask<Result<CardAgentTold>> Replace(BoardCardDetail card, NewCardWake message, Error why, CancellationToken cancellationToken) =>
        Start(card, message with { Launch = null }, lost: true, why, cancellationToken);

    /// <summary>The first agent, when the card gets one; else <paramref name="otherwise"/>.</summary>
    internal async ValueTask<Result<CardAgentTold>> Start(BoardCardDetail card, NewCardWake message, bool lost, Error otherwise, CancellationToken cancellationToken)
    {
        var started = first is null || !message.MayStart
            ? Results.Success<CardAgentTold?>(value: null)
            : await first.Tell(card, message, scrubber.Scrub, lost, cancellationToken).ConfigureAwait(false);
        return started.IsError ? started.Error : started.Value is { } told ? told : otherwise;
    }

    // why: the run has only not closed yet, so the message is kept and the delivery pass brings the agent back (issue 6752)
    private async ValueTask<Result<CardAgentTold>> Held(NewCardWake message, string? provider, CancellationToken cancellationToken)
    {
        var kept = await wakes.Add(message, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, message.Launch, Run: null, Node: null, Closing) { Provider = provider };
    }

    private async ValueTask<Result<CardAgentTold>> Unproven(NewCardWake message, string seen, CancellationToken cancellationToken)
    {
        if (message.Payload.Length == 0)
        {
            return SindriErrors.WakeAgentUnreachable.With($"The card's agent is not proven gone, so nothing starts beside it (fix: look at {seen})");
        }

        var held = await wakes.Add(message, cancellationToken).ConfigureAwait(false);
        return held.IsError ? held.Error : SindriErrors.WakeAgentUnreachable.With($"The card's agent is not proven gone, so nothing starts beside it. Your message is kept (fix: look at {seen}, or take the message back)");
    }

    // why: the old conversation is lost, so the card gets a new agent rather than none (issue 6774). Never in place of a step's agent
    private async ValueTask<Result<CardAgentTold>> Gone(BoardCardDetail card, LaunchRow last, NewCardWake message, Error why, CancellationToken cancellationToken)
    {
        var step = await resume.OfAStep(last, cancellationToken).ConfigureAwait(false);
        return step.IsError ? step.Error
            : step.Value && !CardWakeSentences.IsPress(message) ? await Stays(message, why, StepLost, last.Target.Value, cancellationToken).ConfigureAwait(false)
            : await Replace(card, message, why, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<CardAgentTold>> Stays(NewCardWake message, Error why, string note, string? provider, CancellationToken cancellationToken)
    {
        if (message.Payload.Length == 0)
        {
            return why;
        }

        var kept = await wakes.Add(message, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, message.Launch, Run: null, Node: null, note) { Held = true, Provider = provider };
    }

    // why: the message is kept first, so a session never starts for a message the queue refuses; what would fail the start is asked before that
    private async ValueTask<Result<CardAgentTold>> Resume(BoardCardDetail card, LaunchRow last, NewCardWake message, CancellationToken cancellationToken)
    {
        var next = await resume.Next(last, cancellationToken).ConfigureAwait(false);
        if (next.IsError && Lost(next.Error))
        {
            return await Gone(card, last, message, next.Error, cancellationToken).ConfigureAwait(false);
        }

        if (await Blocked(card, last, message, next, cancellationToken).ConfigureAwait(false) is { } blocked)
        {
            return blocked;
        }

        var kept = next.IsError ? next.Error : await Keep(last, message, next.Value, cancellationToken).ConfigureAwait(false);
        if (kept.IsError || (kept.Value.Known && kept.Value.Wake.State != CardWakeState.Waiting))
        {
            return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, kept.Value.Wake.Launch, Run: null, Node: null, Note: null) { Provider = last.Target.Value };
        }

        var started = await Ask(card, last, (next.Value.Launch, next.Value.Asked), message, cancellationToken).ConfigureAwait(false);
        return started.IsError ? started.Error : await Resumed(card.Card.Id, kept.Value.Wake, (next.Value.Launch.Value, next.Value.Asked, last.Target.Value)).ConfigureAwait(false);
    }

    // why: what holds a resume back can change, so the message is kept and the delivery pass asks again; no resume is asked for until then
    private async ValueTask<Result<CardAgentTold>?> Blocked(BoardCardDetail card, LaunchRow last, NewCardWake message, Result<(LaunchId Launch, bool Asked)> next, CancellationToken cancellationToken)
    {
        // why: a resume that is asked for already is held by nothing
        if (next.IsError || next.Value.Asked)
        {
            return null;
        }

        var hold = await Hold(last, message, cancellationToken).ConfigureAwait(false);
        if (hold.IsError)
        {
            return hold.Error;
        }

        if (hold.Value is not { } held)
        {
            return null;
        }

        if (message.Payload.Length == 0)
        {
            return held.ForGood && CardWakeSentences.IsPress(message) ? await Replace(card, message, held.Error, cancellationToken).ConfigureAwait(false) : held.Error;
        }

        var kept = await wakes.Add(message, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardAgentTold(kept.Value.Wake, message.Launch, Run: null, Node: null, held.Note) { Held = true, Provider = last.Target.Value };
    }

    // what holds a resume back; the agents of the one button also take a place, so they come back a few at a time
    private async ValueTask<Result<CardResumeHold?>> Hold(LaunchRow last, NewCardWake message, CancellationToken cancellationToken)
    {
        var hold = await CardResumeGate.Holds(gate, last, CardWakeSentences.IsPress(message), cancellationToken).ConfigureAwait(false);
        if (hold.IsError || hold.Value is not null || places?.Pace is not { } pace || !TogetherPace.Holds(message.Source))
        {
            return hold;
        }

        return Results.Success(await pace.Take(cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<Result<Unit>> Ask(BoardCardDetail card, LaunchRow last, (LaunchId Launch, bool Asked) next, NewCardWake message, CancellationToken cancellationToken)
    {
        var hasText = message.Payload.Length > 0;
        var started = next.Asked ? Unit.Value : await resume.Start(card.Card.Id, last, (next.Launch, hasText, ForMessage: hasText || !CardWakeSentences.IsPerson(message.Source)), cancellationToken).ConfigureAwait(false);

        // why: from here on the message is for the session asked for it, over a restart too; the idle sweep keeps that one
        return started.IsError || !hasText ? started : await wakes.Aim(message.Request, next.Launch.Value, CancellationToken.None).ConfigureAwait(false);
    }

    // why: with no text nothing is stored for a resume that is refused; a message with text is kept, and the refusal says so
    private async ValueTask<Result<CardWakeAdded>> Keep(LaunchRow last, NewCardWake message, (LaunchId Launch, bool Asked) next, CancellationToken cancellationToken)
    {
        var free = next.Asked || message.Payload.Length > 0 ? Results.Success(Unit.Value) : await resume.Free(last, hasText: false, cancellationToken).ConfigureAwait(false);
        return free.IsError ? free.Error : await wakes.Add(Aimed(message, next.Launch), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether the error says that the old conversation can't go on.</summary>
    internal static bool Lost(Error error) => string.Equals(error.Code, SindriErrors.LaunchNoSession.Code, StringComparison.Ordinal);

    // why: a wake with no text is typed nowhere, so it names the session it asked for and a repeat answers 'resumed' again
    private static NewCardWake Aimed(NewCardWake message, LaunchId next) => message.Payload.Length == 0 ? message with { Launch = next.Value } : message;

    // why: a wake with no text has nothing to type, so it is settled at once and never presses Enter in the new session
    private async ValueTask<Result<CardAgentTold>> Resumed(BoardCardId card, CardWake wake, (string Launch, bool Asked, string Provider) next)
    {
        if (wake.Payload.Length > 0)
        {
            return new CardAgentTold(wake, next.Launch, Run: null, Node: null, CardWakeSentences.Waiting) { Resumed = !next.Asked, Provider = next.Provider };
        }

        var sent = await wakes.Sent(card, wake.Request).ConfigureAwait(false);
        return sent.IsError ? sent.Error : new CardAgentTold(wake with { State = CardWakeState.Delivered }, next.Launch, Run: null, Node: null, Note: null) { Resumed = true, Provider = next.Provider };
    }
}
