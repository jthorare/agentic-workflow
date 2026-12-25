using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words of a card's page about the card's own agent. A code picks each sentence, never Sindri's wording (docs/teams/linux/seams.md sections 1, 2 and 4).</summary>
internal static class CardMateWords
{
    /// <summary>The contract is there and the engine is not: Sindri wakes nobody yet.</summary>
    internal const string NotBuilt = "SND-WAKE-099";

    /// <summary>Sindri has no room to start the agent now and keeps the message.</summary>
    internal const string NoRoom = "SND-LAUNCH-020";

    internal const string UnknownState = "This app doesn't know what the card's agent does now, so it sends nothing. Update the app.";

    internal const string Kept = "The computer is short of memory or disk space. Sindri keeps your message and starts the agent when there is room.";

    internal const string Resumed = "Sindri woke the card's agent. It goes on with its conversation and has your text.";

    internal const string Started = "Sindri started a new agent for this card. It has your text.";

    internal const string Answered = "Your text answered the agent's question.";

    private const string Reconnecting = "Reconnecting to the agent.";

    private const string Continuing = "Continuing where it stopped.";

    private const string Waits = " What you send waits for it.";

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

    /// <summary>Whether a refusal can come although an earlier try of the same request arrived. Sindri looks at these before it looks at the request's id.</summary>
    /// <param name="code">The refusal's code.</param>
    /// <returns>True when the request keeps its id.</returns>
    internal static bool MayHaveLanded(string code) => code switch
    {
        "SND-BOARD-003" or "SND-API-010" or "SND-API-011" => true,
        _ => false,
    };

    /// <summary>Why a text wasn't sent.</summary>
    /// <param name="code">The refusal's code.</param>
    /// <param name="detail">Sindri's words, cleaned: only for a code this app doesn't know.</param>
    /// <returns>A sentence.</returns>
    internal static string NotSent(string code, string detail) => code switch
    {
        "SND-WAKE-001" => "Nothing was sent, because " + Unreachable,
        "SND-WAKE-004" => "Nothing was sent, because another agent took over on this card. Check your text and send it again.",
        "SND-WAKE-005" => CardLabels.TakenId,
        "SND-WAKE-006" => "Nothing was sent, because too many messages already wait for this card's agent. Send yours when they went in.",
        "SND-WAKE-008" => "Nothing was sent, because Sindri can't tell whether an earlier message reached the agent. Look at the agent's terminal on the computer first.",
        "SND-WAKE-009" => "Nothing was sent, because the card's agent is not installed or not signed in on the computer.",
        "SND-WAKE-010" => "Nothing was sent, because the card's agent is out of usage.",
        "SND-WAKE-011" => "Nothing was sent, because three tries on this card failed. Look at the card on the computer.",
        "SND-WAKE-012" => "Nothing was sent, because Sindri doesn't take this phone as the owner's. Pair it again.",
        NotBuilt => "Nothing was sent, because the Sindri on this computer can't wake a card's agent yet.",
        "SND-BOARD-003" => "Nothing was sent, because the card is hands-off or was removed.",
        "SND-API-010" or "SND-API-011" => "Nothing was sent, because Sindri is catching up. Try again in a moment.",
        _ => "Nothing was sent: " + detail,
    };

    /// <summary>Why a seat takes no text.</summary>
    /// <param name="refusal">What Sindri says, or null.</param>
    /// <returns>A sentence.</returns>
    internal static string Closed(CardSeatRefusalView? refusal) => refusal switch
    {
        null or { Code: "" } => "The card's agent takes no text now.",
        { Code: "SND-WAKE-001" } => Unreachable,
        { Code: "SND-BOARD-003" } => "This card is hands-off or was removed, so its agent takes no text.",
        _ => BoardText.Clean($"{refusal.Detail} {refusal.Fix}".Trim()),
    };

    /// <summary>The shared words of a recovery after a restart of Sindri, which every screen uses.</summary>
    /// <param name="recovery">The seat's recovery, or null.</param>
    /// <returns>A sentence, or null when nothing recovers or this app doesn't know the state.</returns>
    internal static string? Recovery(CardSeatRecoveryView? recovery) => recovery switch
    {
        { State: "reconnecting" } => Reconnecting + Waits,
        { State: "continuing", Conversation: "new" } => "Continuing with a new agent. The old conversation could not be opened." + Waits,
        { State: "continuing" } => Continuing + Waits,
        { State: "waiting-owner" } => "Waiting for your answer. The agent starts again when you answer.",
        { State: "needs-check" } => "Sindri stopped in the middle of this step. Did it happen?",
        { State: "failed" } => "Tried twice. Needs you.",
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
