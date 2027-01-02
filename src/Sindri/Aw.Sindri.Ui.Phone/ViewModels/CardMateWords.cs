using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words of a card's page about the card's own agent. A code picks each sentence. Only a not-built refusal and a
/// code the app doesn't know add Sindri's wording (docs/teams/linux/seams.md sections 1, 2 and 4).</summary>
internal static class CardMateWords
{
    /// <summary>The contract is there and the engine is not: Sindri wakes nobody yet.</summary>
    internal const string NotBuilt = "SND-WAKE-099";

    /// <summary>Sindri has no room to start the agent now and keeps the message.</summary>
    internal const string NoRoom = "SND-LAUNCH-020";

    internal const string UnknownState = "This app doesn't know what the card's agent does now, so it sends nothing. Update the app.";

    internal const string Resumed = "Sindri woke the card's agent. It goes on with its conversation and has your text.";

    internal const string Started = "Sindri started a new agent for this card. It has your text.";

    internal const string Answered = "Your text answered the agent's question.";

    // why: Sindri's own fix is a field of the call, and only the computer offers the choice
    private const string NoRepository = "because no repository on this computer is named for this card. On the computer, press Start on the card and choose one.";

    private const string Reconnecting = "Reconnecting to the agent.";

    private const string Continuing = "Continuing where it stopped.";

    private const string Waits = " What you send waits for it.";

    // why: Sindri's own fix line is a command, which a phone can't run
    private const string Unsettled = "Sindri can't tell whether an earlier message reached the agent. Look at the agent's terminal on the computer first.";

    private const string Unreachable = "Sindri can't type into the agent that works on this card. Look at its terminal on the computer.";

    /// <summary>What a taken text became.</summary>
    /// <param name="woke">Sindri's answer, with an outcome that started or reached an agent.</param>
    /// <returns>A sentence, with Sindri's own note and warning after it.</returns>
    internal static string Taken(CardWakeResult woke)
    {
        var first = woke.Outcome switch
        {
            "resumed" => Resumed,
            "started" => Started,
            _ => Answered,
        };
        foreach (var more in (string?[])[woke.Note, woke.Warning])
        {
            first += BoardText.Clean(more) is { Length: > 0 } said ? " " + said : string.Empty;
        }

        return first;
    }

    /// <summary>Why a text wasn't sent, when that is certain: Sindri never took it.</summary>
    /// <param name="code">The refusal's code.</param>
    /// <param name="detail">Sindri's words, cleaned: only for "not built", whose reason differs from case to case, and for a code this app doesn't know.</param>
    /// <returns>A sentence.</returns>
    internal static string NotSent(string code, string detail) => string.Equals(code, "SND-WAKE-005", StringComparison.Ordinal) ? CardLabels.TakenId : "Nothing was sent" + Reason(code, detail);

    /// <summary>What a refusal means for a text whose earlier try had no answer, when Sindri couldn't look whether it has the message.</summary>
    /// <param name="code">The refusal's code.</param>
    /// <param name="detail">Sindri's words, cleaned.</param>
    /// <returns>A sentence that claims nothing about the earlier try.</returns>
    internal static string Unsure(string code, string detail) =>
        Ended("Sindri refused this try" + Reason(code, detail)) + " An earlier try may have arrived, so your text is still here. Sending it again never delivers it twice.";

    /// <summary>Why Sindri holds a message instead of giving it to the agent now.</summary>
    /// <param name="code">The refusal's code.</param>
    /// <param name="detail">Sindri's words, cleaned.</param>
    /// <returns>A sentence.</returns>
    internal static string Held(string code, string detail) => string.Equals(code, "SND-WAKE-001", StringComparison.Ordinal)
        ? "Sindri can't type into the agent that works on this card now. It keeps your message for the agent. Look at its terminal on the computer."
        : Ended("Sindri keeps your message" + Reason(code, detail));

    private static string Ended(string sentence) => sentence.EndsWith('.') ? sentence : sentence + ".";

    // why: Sindri's "(fix: ...)" names a command, which a phone can't run
    private static string ForAPerson(string detail) => detail.IndexOf(" (fix:", StringComparison.Ordinal) is var hint and >= 0 ? detail[..hint] : detail;

    private static string Reason(string code, string detail) => code switch
    {
        // why: one code covers many cases, and only Sindri's words tell this one; its sentence says "wake" and repeats itself
        NotBuilt when detail.StartsWith("The card's run asks a question", StringComparison.Ordinal) =>
            ": the card's run asks a question. Answer it in Needs You.",
        NotBuilt => Ended(": " + ForAPerson(detail)),
        "SND-WAKE-001" => ", because " + Unreachable,
        "SND-WAKE-004" => ", because another agent took over on this card. Check your text and send it again.",
        "SND-WAKE-006" => ", because too many messages already wait for this card's agent. Send yours when they went in.",
        "SND-WAKE-008" => ", because " + Unsettled,
        "SND-WAKE-009" => ", because the card's agent is not installed or not signed in on the computer.",
        "SND-WAKE-010" => ", because the card's agent is out of usage.",
        "SND-WAKE-011" => ", because three tries on this card failed. Look at the card on the computer.",
        "SND-WAKE-012" => ", because Sindri doesn't take this phone as the owner's. Pair it again.",
        NoRoom => ", because the computer is short of memory or disk space.",
        "SND-BOARD-003" => ", because the card is hands-off or was removed.",
        "SND-WAKE-017" => ", " + NoRepository,
        "SND-API-010" or "SND-API-011" => ", because Sindri is catching up. Try again in a moment.",
        _ => ": " + detail,
    };

    /// <summary>Why a seat takes no text.</summary>
    /// <param name="refusal">What Sindri says, or null.</param>
    /// <returns>A sentence.</returns>
    internal static string Closed(CardSeatRefusalView? refusal) => refusal switch
    {
        null or { Code: "" } => "The card's agent takes no text now.",
        { Code: "SND-WAKE-001" } => Unreachable,
        { Code: "SND-WAKE-008" } => Unsettled,
        { Code: "SND-WAKE-017" } => "This card can't have an agent, " + NoRepository,
        { Code: "SND-BOARD-003" } => "This card is hands-off or was removed, so its agent takes no text.",
        _ => BoardText.Clean($"{refusal.Detail} {refusal.Fix}".Trim()),
    };

    /// <summary>
    /// What the card says while Sindri brings its agent back after it lost the agent's session. The first three are the shared words of every screen. The last
    /// two say what happened and where to go, for a person who sees only the card: both are rows in Needs You.
    /// </summary>
    /// <param name="recovery">The seat's recovery, or null.</param>
    /// <param name="wakes">Whether Sindri takes a typed text for the card's agent now. Only then a sentence says so.</param>
    /// <returns>A sentence, or null when nothing recovers or this app doesn't know the state.</returns>
    internal static string? Recovery(CardSeatRecoveryView? recovery, bool wakes) => recovery switch
    {
        { State: "reconnecting" } => Reconnecting + (wakes ? Waits : string.Empty),
        { State: "continuing", Conversation: "new" } => "Continuing with a new agent. The old conversation could not be opened." + (wakes ? Waits : string.Empty),
        { State: "continuing" } => Continuing + (wakes ? Waits : string.Empty),
        { State: "waiting-owner" } => "Waiting for your answer. The agent starts again when you answer.",
        { State: "needs-check" } => "Sindri stopped in the middle of a step of this card and can't tell whether the step was done. Look in Needs You.",
        { State: "failed" } => "Sindri tried twice to go on with this card and stopped." + (wakes ? " Write to the card's agent here, or look in Needs You." : " Look in Needs You."),
        _ => null,
    };

    /// <summary>Where a typed text goes when Sindri wakes the card's agent with it.</summary>
    /// <param name="seat">The seat, with a state this app knows.</param>
    /// <returns>A sentence.</returns>
    internal static string Wakes(CardAgentSeatView seat) => seat switch
    {
        { Question: not null } => "A question is open. Answer it in Needs You. What you send here goes to the card's agent, and the question stays open.",
        { State: "starting" } => "The card's agent starts." + Waits,
        { State: "working" } => "The card's agent works. What you send goes in at the end of its turn.",
        { State: "reconnecting" } => Reconnecting + Waits,
        { State: "continuing" } => Continuing + Waits,
        { State: "paused" } => "The card's agent is paused." + Waits,
        { State: "none" or "ended", Resumable: true } or { Occupant: "none", Resumable: true } => "No agent is running. Sindri wakes the card's agent with what you send.",
        { State: "none" or "ended" } or { Occupant: "none" } => "No agent is running. Sindri starts the card's agent with what you send.",
        _ => "Goes to the card's agent.",
    };
}
