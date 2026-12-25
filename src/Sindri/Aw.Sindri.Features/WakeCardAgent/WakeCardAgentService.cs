using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>
/// Reaches the agent that runs for a card (issue 6030; docs/teams/linux/seams.md section 1), under the card's lock: the same request id answers the same
/// and sends nothing, and a message is kept before it is typed. What comes later answers SND-WAKE-099: a card with no running agent, 'now' and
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
        return ask.IsError
            ? ask.Error
            : await gate.Automated(ask.Value.Card, (_, held) => Held(ask.Value, speaker.Value, held), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<WakeCardAgentResponse>> Held(WakeAsk ask, WakeSpeaker speaker, CancellationToken cancellationToken)
    {
        var read = await cards.Get(ask.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card.Archived: false } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardHandsOff.With($"The card {ask.Card.Value} is off its board; nothing was sent (fix: sindri board card restore {ask.Card.Value})");
        }

        var own = await rights.Own(speaker.Caller, detail, cancellationToken).ConfigureAwait(false);
        return own.IsError ? own.Error : await Once(detail, ask, speaker.Caller.Actor, cancellationToken).ConfigureAwait(false);
    }

    // the same request id answers what became of its message and sends nothing
    private async ValueTask<Result<WakeCardAgentResponse>> Once(BoardCardDetail detail, WakeAsk ask, string actor, CancellationToken cancellationToken)
    {
        var known = await wakes.Find(ask.Request, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return known.Error;
        }

        if (known.Value is { } first && (first.Card != ask.Card || !string.Equals(first.Hash, ask.Hash, StringComparison.Ordinal)))
        {
            return SindriErrors.WakeRequestIdReused.With("That request id was used for another request; nothing was sent (fix: send it under a new id)");
        }

        var told = known.Value is { } before
            ? await live.Told(before, cancellationToken).ConfigureAwait(false)
            : await live.Tell(detail, new NewCardWake(ask.Card, ask.Request, ask.Hash, ask.Line, ask.Source, ask.EventKey) { Actor = actor }, cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : Answer(ask, told.Value);
    }

    // why: no seat row is written before the card's Mate is built, so the seat's number stays 0
    private static WakeCardAgentResponse Answer(WakeAsk ask, CardAgentTold told)
    {
        var note = ask.Joined ? string.Join(' ', new[] { told.Note, WakeAsk.OneLine }.Where(static n => n is not null)) : told.Note;
        return new(ask.Request, told.Wake.Card, told.Resumed ? "resumed" : Outcome(told.Wake.State), Generation: 0, "step", told.Launch, told.Run, told.Node, "same", note);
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
