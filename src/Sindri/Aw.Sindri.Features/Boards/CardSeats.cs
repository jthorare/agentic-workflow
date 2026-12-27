using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The seat of a card as the wake call would find it (issue 6030). 'wake' is the route only where a wake works: a running agent that takes a line.
/// Everything that is not built yet reads 'none' with SND-WAKE-099, so no screen offers a box that leads nowhere.
/// </summary>
internal sealed class CardSeats(CardReplyTargets targets, ICardWakes wakes, IViewReader views, ILaunchFiles files, CardAgentResume resume, CardFirstLook? first = null, CardResumeGate? gate = null) : ICardSeats
{
    private const string None = "none";
    private const string Step = "step";
    private const string Mate = "mate";
    private const string Wake = "wake";
    private const string Ended = "ended";
    private const string Starting = "starting";

    public async ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var open = await wakes.Open(card.Card.Id, cancellationToken).ConfigureAwait(false);
        var seat = open.IsError ? open.Error : await Occupant(card, cancellationToken).ConfigureAwait(false);
        if (seat.IsError)
        {
            return seat.Error;
        }

        var read = await Held(card, open.Value, Known(seat.Value), cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var waiting = read.Value;
        var session = seat.Value.Launch is { } at ? CardSessionLinks.RefOf(LaunchId.From(at)) : null;
        var listed = seat.Value with { Queued = waiting.Count, Waiting = waiting, Session = session };

        // why: a wake behind an uncertain message is refused (SND-WAKE-008), so the seat says so before anybody types
        return listed.Refusal is null && open.Value.FirstOrDefault(static w => w.State == CardWakeState.Uncertain) is { } lost
            ? listed with { Route = None, Refusal = Refused(SindriErrors.WakeUncertainEarlier, "An earlier message to this card may not have arrived.", $"Look at the agent's terminal, then release it: sindri board card reply {card.Card.Id.Value} --release {lost.Request}") }
            : listed;
    }

    private async ValueTask<Result<IReadOnlyList<CardWaitingMessage>>> Held(BoardCardDetail card, IReadOnlyList<CardWake> open, string? live, CancellationToken cancellationToken)
    {
        var trust = await resume.AtTrust(card, cancellationToken).ConfigureAwait(false);
        if (trust.IsError)
        {
            return trust.Error;
        }

        var why = open.Any(static w => w.Payload.Length > 0) ? await Why(card, live, cancellationToken).ConfigureAwait(false) : Results.Success<string?>(value: null);
        if (why.IsError)
        {
            return why.Error;
        }

        var waiting = new List<CardWaitingMessage>();
        foreach (var wake in open.Where(static w => w.State is CardWakeState.Waiting or CardWakeState.Dispatched))
        {
            var stays = await Stays(wake, live, cancellationToken).ConfigureAwait(false);
            if (stays.IsError)
            {
                return stays.Error;
            }

            // why: a start or a resume with no text says nothing, so it is no message that waits
            if (wake.Payload.Length == 0)
            {
                continue;
            }

            waiting.Add(new CardWaitingMessage(wake.Request, wake.Payload, wake.Source, wake.At ?? DateTimeOffset.UnixEpoch) { Note = Note(why.Value, trust.Value > 0 ? CardWakeSentences.AtTrust : null, stays.Value) });
        }

        return Results.Success<IReadOnlyList<CardWaitingMessage>>(waiting);
    }

    // why: what holds the resume back comes first; a message written for another agent says so before 'no turn yet'
    private static string? Note(string? why, string? trust, string? stays) =>
        string.Equals(why, CardWakeSentences.NoTurn, StringComparison.Ordinal) ? trust ?? stays ?? why : why ?? trust ?? stays;

    // why it is not typed or brought back: with an agent, that it has had no turn yet; with none, what holds the resume back
    private async ValueTask<Result<string?>> Why(BoardCardDetail card, string? live, CancellationToken cancellationToken)
    {
        // why: the seat of an ended agent names its launch too
        var silent = live is null ? Results.Success(value: false) : await resume.NoTurnYet(live, cancellationToken).ConfigureAwait(false);
        if (silent.IsError || silent.Value)
        {
            return silent.IsError ? silent.Error : CardWakeSentences.NoTurn;
        }

        var found = gate is null ? Results.Success<CardConversation?>(value: null) : await resume.Find(card, cancellationToken).ConfigureAwait(false);
        return found.IsError || found.Value?.Gone is not { } gone ? Unheld(found.IsError ? found.Error : null) : await Holding(gone, cancellationToken).ConfigureAwait(false);
    }

    private static Result<string?> Unheld(Error? error) => error is { } failed ? failed : Results.Success<string?>(value: null);

    // a resume that is asked for already is held by nothing
    private async ValueTask<Result<string?>> Holding(LaunchRow gone, CancellationToken cancellationToken)
    {
        var next = await resume.Next(gone, cancellationToken).ConfigureAwait(false);
        if (next.IsError || next.Value.Asked)
        {
            return Unheld(next.IsError && !CardAgentStarts.Lost(next.Error) ? next.Error : null);
        }

        var hold = gate is null ? Results.Success<CardResumeHold?>(value: null) : await gate.Blocks(gone, cancellationToken).ConfigureAwait(false);
        return hold.IsError ? hold.Error : hold.Value?.Note;
    }

    // why: a launch that is asked for has no session yet, so nothing can be said about what it continues
    private static string? Known(CardAgentSeat seat) => string.Equals(seat.State, Starting, StringComparison.Ordinal) ? null : seat.Launch;

    // a person's message goes only to the agent that person saw, or to one that continues its conversation (CardWakeDelivery.Ready), so the card says why it stays
    private async ValueTask<Result<string?>> Stays(CardWake wake, string? live, CancellationToken cancellationToken)
    {
        if (wake.Launch is not { } meant || live is null || !IsPerson(wake.Source))
        {
            return Results.Success<string?>(value: null);
        }

        var same = await targets.Conversation(meant, cancellationToken).ConfigureAwait(false);
        return same.IsError ? same.Error : same.Value.Contains(live) ? null : "Written for an agent that no longer runs, so it is not sent to this one. Take it back, or send it again.";
    }

    private static bool IsPerson(string source) => string.Equals(source, "owner", StringComparison.Ordinal) || string.Equals(source, "phone", StringComparison.Ordinal);

    private async ValueTask<Result<CardAgentSeat>> Occupant(BoardCardDetail card, CancellationToken cancellationToken)
    {
        if (card.Card.HandsOff || card.Card.Archived)
        {
            return Empty(None, Refused(SindriErrors.CardHandsOff, card.Card.HandsOff ? "The card is hands-off." : "The card is off its board.", "Take hands-off away, or restore the card."));
        }

        var target = await targets.Resolve(card, automatic: false, cancellationToken).ConfigureAwait(false);   // the seat a person writes to
        if (target.IsError)
        {
            return await Nobody(card, target.Error, cancellationToken).ConfigureAwait(false);
        }

        return target.Value.Terminal is { } launch ? await Live(launch, cancellationToken).ConfigureAwait(false) : Asking(target.Value);
    }

    private async ValueTask<Result<CardAgentSeat>> Live(LaunchId launch, CancellationToken cancellationToken)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        var idle = files.ReportsTurnEnds(launch) && (files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch)) is not null;
        return Running(idle ? "idle" : "working", launch, row.Value);
    }

    private static CardAgentSeat Running(string state, LaunchId launch, LaunchRow? row) =>
        Empty(state, refusal: null) with
        {
            Occupant = string.IsNullOrEmpty(row?.Step.Run) ? Mate : Step,
            Route = Wake,
            Resumable = row?.Resumable ?? false,
            Provider = row?.Target.Value,
            Launch = launch.Value,
            Run = row?.Step.Run,
            Node = row?.Step.Node,
        };

    // the run asks: its buttons answer through 'reply'; typed text would go to the card's Mate, which is not built
    private static CardAgentSeat Asking(CardReplyTarget target) =>
        Empty("asking", refusal: null) with
        {
            Route = "reply",
            Occupant = target.AskedInTerminal ? Step : None,
            Question = new CardSeatQuestion(target.Token, target.Choices),
        };

    private async ValueTask<Result<CardAgentSeat>> Nobody(BoardCardDetail card, Error why, CancellationToken cancellationToken)
    {
        var runs = await targets.HasAgent(card, cancellationToken).ConfigureAwait(false);
        var stopped = runs.IsError ? runs.Error : await targets.Waitable(card, cancellationToken).ConfigureAwait(false);
        if (stopped.IsError)
        {
            return stopped.Error;
        }

        if (runs.Value)
        {
            // why: the reason already says what to do
            return Empty("paused", Refused(SindriErrors.WakeAgentUnreachable, why.Message, string.Empty)) with { Occupant = Step };
        }

        return await Absent(card, stopped.Value?.Launch.Value, cancellationToken).ConfigureAwait(false);
    }

    // nobody runs: the ended agent can go on, the card gets one of its own, or neither is built
    private async ValueTask<Result<CardAgentSeat>> Absent(BoardCardDetail card, string? stopped, CancellationToken cancellationToken)
    {
        var found = await resume.Find(card, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is { Closing: true } closing)
        {
            return Empty("ended", refusal: null) with { Route = "wake", Resumable = true, Launch = closing.Seen };
        }

        if (found.Value is { } conversation)
        {
            return conversation.Gone is { } gone
                ? await Gone(card, gone, cancellationToken).ConfigureAwait(false)
                : Empty("paused", Refused(SindriErrors.WakeAgentUnreachable, "The card's agent is not proven gone, so nothing starts beside it.", "Write in the agent's terminal.")) with { Launch = conversation.Seen };
        }

        var own = first is null ? Results.Success<FirstStart?>(value: null) : await first.Look(card, lost: false, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        if (own.Value is { } agent)
        {
            return Own(agent);
        }

        var refusal = NotBuilt("No agent of this card runs. Continuing a workflow step's agent or starting a new one is not built yet.", "Start the card's workflow.");
        return stopped is null ? Empty(None, refusal) : Empty(Ended, refusal) with { Resumable = true, Launch = stopped };
    }

    // the ended agent: its resume is asked for, or a wake asks for one, or its conversation is lost
    private async ValueTask<Result<CardAgentSeat>> Gone(BoardCardDetail card, LaunchRow gone, CancellationToken cancellationToken)
    {
        var next = await resume.Next(gone, cancellationToken).ConfigureAwait(false);
        var ended = Empty(Ended, refusal: null) with { Route = Wake, Resumable = true, Launch = gone.Id.Value, Provider = gone.Target.Value };
        if (next.IsSuccess)
        {
            return next.Value.Asked ? Coming(next.Value.Launch) : ended;
        }

        return CardAgentStarts.Lost(next.Error)
            ? await Replaced(card, ended with { Resumable = false }, cancellationToken).ConfigureAwait(false)
            : next.Error;
    }

    // why: a wake starts a new agent for a lost conversation where the card gets one, so the route says wake only there
    private async ValueTask<Result<CardAgentSeat>> Replaced(BoardCardDetail card, CardAgentSeat lost, CancellationToken cancellationToken)
    {
        var own = first is null ? Results.Success<FirstStart?>(value: null) : await first.Look(card, lost: true, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        if (own.Value is not { } agent)
        {
            return lost with { Route = None, Refusal = NotBuilt("The agent's conversation is lost, and starting a new one here is not built yet.", "Start the card's workflow.") };
        }

        return agent.Asked ? Coming(agent.Launch) : lost;
    }

    private static CardAgentSeat Coming(LaunchId launch) => Empty(Starting, refusal: null) with { Route = Wake, Occupant = Mate, Launch = launch.Value };

    // the card's own agent: it starts now, or a wake starts one
    private static CardAgentSeat Own(FirstStart agent)
    {
        if (agent.Asked)
        {
            return Coming(agent.Launch);
        }

        return agent.After is { } ended
            ? Empty(Ended, refusal: null) with { Route = Wake, Launch = ended.Value }
            : Empty(None, refusal: null) with { Route = Wake };
    }

    private static CardAgentSeat Empty(string state, CardSeatRefusal? refusal) =>
        new(Generation: 0, None, state, None, Resumable: false, Queued: 0, [], refusal);

    private static CardSeatRefusal NotBuilt(string detail, string fix) => Refused(SindriErrors.WakeNotBuilt, detail, fix);

    private static CardSeatRefusal Refused(ErrorDefinition code, string detail, string fix) => new(code.Code, detail, fix);
}
