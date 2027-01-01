using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>
/// Reaches the agent that runs for a card (issue 6030; docs/teams/linux/seams.md section 1), under the card's lock: the same request id answers what became
/// of its message and sends nothing, and a message is kept before it is typed. What comes later answers SND-WAKE-099: a card with no running agent, 'now' and
/// 'interrupt', the card of a pull request.
/// </summary>
internal sealed class WakeCardAgentService(IBoardCards cards, ICardAutomationGate gate, ICardWakes wakes, WakeRights rights, ICardLiveAgent live)
    : IService<WakeCardAgentRequest, WakeCardAgentResponse>
{
    public async ValueTask<Result<WakeCardAgentResponse>> Handle(WakeCardAgentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var speaker = rights.Speaker(request);
        if (speaker.IsError)
        {
            return speaker.Error;
        }

        var ask = WakeAsk.From(request, speaker.Value);
        if (ask.IsError)
        {
            return ask.Error;
        }

        // why: the id is looked up before the card's state, so a request that comes again gets its answer when the card is hands-off or off its board
        var known = await wakes.Find(ask.Value.Request, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return known.Error;
        }

        return known.Value is { } first
            ? await Repeat(first, ask.Value, speaker.Value, cancellationToken).ConfigureAwait(false)
            : WakeKept.Marked(await gate.Automated(ask.Value.Card, (_, held) => Held(ask.Value, speaker.Value, held), cancellationToken).ConfigureAwait(false), hasText: ask.Value.Line.Length > 0);
    }

    // the same request id answers what became of its message and sends nothing; the caller's right is checked against the card that holds it
    private async ValueTask<Result<WakeCardAgentResponse>> Again(CardWake first, WakeAsk ask, WakeSpeaker speaker, CancellationToken cancellationToken)
    {
        var read = await cards.Get(first.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {first.Card.Value}");
        }

        var own = await rights.Own(speaker.Caller, detail, cancellationToken).ConfigureAwait(false);
        // why: a session that started a card's first agent reads its own answer again, though the card was not its own
        if (own.IsError && !string.Equals(first.Actor, speaker.Caller.Actor, StringComparison.Ordinal))
        {
            return own.Error;
        }

        if (first.Card != ask.Card || !string.Equals(first.Hash, ask.Hash, StringComparison.Ordinal))
        {
            return WakeKept.On(SindriErrors.WakeRequestIdReused.With("That request id was used for another request; nothing was sent (fix: send it under a new id)"), kept: true);
        }

        var told = await live.Told(first, cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : Answer(ask, told.Value);
    }

    // why: a start that reached nobody is not an answer: the same call, checked again under the card's lock, asks for the next one
    private async ValueTask<Result<WakeCardAgentResponse>> Repeat(CardWake first, WakeAsk ask, WakeSpeaker speaker, CancellationToken cancellationToken) =>
        first.Card == ask.Card && string.Equals(first.Hash, ask.Hash, StringComparison.Ordinal) && await StartsAgain(first, speaker, cancellationToken).ConfigureAwait(false)
            ? await gate.Automated(first.Card, (_, held) => Held(ask, speaker, held), cancellationToken).ConfigureAwait(false)
            : await Again(first, ask, speaker, cancellationToken).ConfigureAwait(false);

    private async ValueTask<bool> StartsAgain(CardWake first, WakeSpeaker speaker, CancellationToken cancellationToken) =>
        speaker.MayStart && await live.Unstarted(first, cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: true };

    // why: two calls with one id at the same moment both miss the read before the card's lock; the second answers what the first did
    private async ValueTask<Result<WakeCardAgentResponse>?> Already(WakeAsk ask, WakeSpeaker speaker, CancellationToken cancellationToken)
    {
        var found = await wakes.Find(ask.Request, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } kept || kept.Card != ask.Card || !string.Equals(kept.Hash, ask.Hash, StringComparison.Ordinal)
            || await StartsAgain(kept, speaker, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return await Again(kept, ask, speaker, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<WakeCardAgentResponse>> Held(WakeAsk ask, WakeSpeaker speaker, CancellationToken cancellationToken)
    {
        var read = await cards.Get(ask.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card.Archived: false } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardHandsOff.With($"The card {ask.Card.Value} is off its board; nothing was sent (fix: sindri board card restore {ask.Card.Value})");
        }

        var again = await Already(ask, speaker, cancellationToken).ConfigureAwait(false);
        if (again is { } answered)
        {
            return answered;
        }

        var own = await rights.Own(speaker.Caller, detail, cancellationToken).ConfigureAwait(false);
        if (own.IsError && !await MayStart(speaker, detail, cancellationToken).ConfigureAwait(false))
        {
            return own.Error;
        }

        var wake = new NewCardWake(ask.Card, ask.Request, ask.Hash, ask.Line, ask.Source, ask.EventKey) { Actor = speaker.Caller.Actor, Agent = ask.Agent, Repo = ask.Repo, MayStart = speaker.MayStart };
        var told = await live.Tell(detail, wake, cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : Answer(ask, told.Value);
    }

    private async ValueTask<bool> MayStart(WakeSpeaker speaker, BoardCardDetail detail, CancellationToken cancellationToken) =>
        speaker.MayStart && await live.Never(detail, cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: true };

    // why: no seat row is written before the card's Mate is built, so the seat's number stays 0
    private static WakeCardAgentResponse Answer(WakeAsk ask, CardAgentTold told)
    {
        var note = ask.Joined ? string.Join(' ', new[] { told.Note, WakeAsk.OneLine }.Where(static n => n is not null)) : told.Note;
        var session = told.Launch is { } launch ? "claude-code/" + LaunchSessionName.For(LaunchId.From(launch)) : null;
        return new(ask.Request, told.Wake.Card, told.Started ? "started" : told.Resumed ? "resumed" : Outcome(told.Wake.State), Generation: 0, told.Run is { Length: > 0 } ? "step" : "mate", told.Launch, told.Run, told.Node, told.Started ? "new" : "same", note)
        {
            Session = session,
            Text = (told.Started || told.Resumed) && told.Wake.Payload.Length > 0 ? Outcome(told.Wake.State) : null,
        };
    }

    private static string Outcome(CardWakeState state) => state switch
    {
        CardWakeState.Delivered => "delivered",
        CardWakeState.Uncertain or CardWakeState.Released => "uncertain",
        CardWakeState.Cancelled => "cancelled",
        CardWakeState.Waiting or CardWakeState.Dispatched => "queued",
        _ => throw new System.Diagnostics.UnreachableException(),
    };
}
