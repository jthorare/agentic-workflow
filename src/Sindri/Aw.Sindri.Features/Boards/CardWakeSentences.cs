using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the card's queue says to a person, in one place for the reply's answer and the card's read.</summary>
internal static class CardWakeSentences
{
    internal const string Waiting = "Your message is waiting and goes in when the agent takes it.";
    internal const string NoAgent = "Waiting, no agent runs. You can take the message back.";
    internal const string ComesBack = "The agent has ended. It comes back with your message once Sindri has recorded the end.";
    internal const string EndedKept = "The agent has ended and your message is kept. The card says how to go on.";
    internal const string AtTrust = "The agent ended before its first turn, perhaps at Claude Code's question whether to trust the folder. Send a message or press Resume to start it again. Your message waits.";
    internal const string NotHeard = "Sindri has not heard from this agent yet, so it types nothing into it. You can type in its terminal.";

    internal const string NoTurn = "The agent has had no turn yet. If it asks something, such as whether to trust the folder, answer it in the terminal. Your message waits.";

    internal const string TerminalOnly = "This agent can't report the end of its turn, so Sindri types nothing into it. Write it in its terminal, or take the message back.";

    internal const string Stranded = "Another agent works on this card now, so this isn't sent to it. You can take it back.";

    internal const string GivenUp = "Not sent after 5 tries: the agent's terminal took no input. Look there for a question or a draft, then take the message back and send it again.";

    internal const string NotReady = "Open the terminal, the agent isn't ready. Your message waits.";
    internal const string Removed = "Not sent, removed in the terminal.";
    internal const string Twice = "Sent twice, and Sindri saw it arrive neither time.";

    private const string Earlier = "An earlier message to this card may not have arrived.";

    /// <summary>What is known about an uncertain message, or null when nobody knows more than that.</summary>
    internal static string? Known(CardWakeTyped? typed) => typed switch
    {
        { Removed: true } => Removed,
        { Twice: true } => Twice,
        _ => null,
    };

    /// <summary>Why nothing more goes to the card while an earlier message may not have arrived (SND-WAKE-008), or null. The opened card and the column both read it.</summary>
    internal static CardSeatRefusal? Held(BoardCardId card, IReadOnlyList<CardWake> open, CardWakeTurns? turns = null) =>
        open.FirstOrDefault(static w => w.State == CardWakeState.Uncertain) is { } lost
            ? new CardSeatRefusal(SindriErrors.WakeUncertainEarlier.Code, Known(turns?.Typed(lost.Request)) ?? Earlier,
                (Known(turns?.Typed(lost.Request)) is null ? "Look at the agent's terminal, then release it" : "Release it to drop it, or release it and send it again")
                + $": sindri board card reply {card.Value} --release {lost.Request}")
            : null;

    /// <summary>Whether a person sent it: their words go only to the agent they saw.</summary>
    // why: a press of Start sends no words, and a message without words is never kept, so no later pass repeats it
    internal static bool IsPress(NewCardWake message) => message.Payload.Length == 0 && IsPerson(message.Source);

    internal static bool IsPerson(string source) => string.Equals(source, "owner", StringComparison.Ordinal) || string.Equals(source, "phone", StringComparison.Ordinal);

    /// <summary>The reply state with the card's queue in it.</summary>
    internal static CardReplyState Add(CardReplyState state, IReadOnlyList<CardWake> open, bool agentRuns = true, IReadOnlySet<string>? stranded = null)
    {
        var waiting = open.Where(static w => w.State is CardWakeState.Waiting or CardWakeState.Dispatched && w.Payload.Length > 0 && Id(w, out _))
            .Select(w => new CardReplyWaiting(BoardReplyId.From(w.Request), stranded?.Contains(w.Request) == true ? Stranded : Note(w, agentRuns), Start(w.Payload), w.Source) { At = w.At ?? DateTimeOffset.UnixEpoch, GivenUp = w.Failed }).ToList();
        var named = waiting.Count == 0 ? state : state with { Waiting = waiting };
        var uncertain = open.FirstOrDefault(static w => w.State == CardWakeState.Uncertain);

        // A reply that is itself outstanding is named first: it is released by the same route.
        return uncertain is not null && named.PendingReplyId is null && Id(uncertain, out var pending)
            ? new CardReplyState("uncertain", PendingReplyId: pending, Reason: "A message may not have arrived. Check the agent's terminal, then release it.") { Waiting = named.Waiting }
            : named;
    }

    /// <summary>The reply state in which a message that waits with no agent gives the seat's reason, when the seat has one.</summary>
    // why: the seat knows what keeps the agent away, such as a missing folder, and a person must read it before a press (issue 7026);
    // while a reply is outstanding or the card refuses more, that repair alone brings no agent back, so the row promises nothing
    internal static CardReplyState WithReasons(CardReplyState state, CardAgentSeat? seat) =>
        state.PendingReplyId is { } pending && seat?.Refusal is { } known && IsKnown(known.Detail) && known.Fix.EndsWith(pending.Value, StringComparison.Ordinal)
            ? state with { Reason = known.Detail + " Release it to drop it, or release it and send it again." }
            : WithNotes(state, seat);

    private static bool IsKnown(string detail) => string.Equals(detail, Removed, StringComparison.Ordinal) || string.Equals(detail, Twice, StringComparison.Ordinal);

    private static CardReplyState WithNotes(CardReplyState state, CardAgentSeat? seat) =>
        state is { Waiting: { } waiting, PendingReplyId: null } && seat is { Refusal: null } ? state with { Waiting = [.. waiting.Select(row => row with { Note = Reason(row, seat) })] } : state;

    private static string Reason(CardReplyWaiting row, CardAgentSeat seat) =>
        seat.Waiting.FirstOrDefault(w => string.Equals(w.Request, row.ReplyId.Value, StringComparison.Ordinal))?.Note is { } note
            && (string.Equals(row.Note, NoAgent, StringComparison.Ordinal) || string.Equals(note, NotReady, StringComparison.Ordinal))
            ? note
            : row.Note;

    // the start of a message, never half of a surrogate pair
    private static string Start(string text) => text.Length <= 80 ? text : text[..(char.IsHighSurrogate(text[79]) ? 79 : 80)];

    private static string Note(CardWake wake, bool agentRuns)
    {
        if (wake.Failed)
        {
            return GivenUp;
        }

        return agentRuns ? Waiting : NoAgent;
    }

    private static bool Id(CardWake wake, out BoardReplyId id) => BoardReplyId.TryFrom(wake.Request, out id);
}
