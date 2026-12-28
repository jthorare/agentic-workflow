using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a card's Start (issue 6086).</summary>
internal static partial class Labels
{
    /// <summary>Sindri has no way yet to start the first agent of a card (SND-WAKE-099).</summary>
    internal const string CardStartNotBuilt = "Couldn't start an agent: Sindri can't start one from this button yet. Start the card's workflow instead.";

    /// <summary>A Resume that got no answer.</summary>
    internal const string CardResumeNoAnswer = "No answer came from Sindri. The agent may be back. Press Resume again to ask with the same request.";

    /// <summary>The request went out and no answer came back.</summary>
    internal const string CardStartNoAnswer = "No answer came from Sindri. The agent may have started. Press Start again to ask with the same request.";

    /// <summary>The message of this Start was taken back before it reached an agent.</summary>
    internal const string CardStartCancelled = "That start was taken back. Press Start to ask again.";

    /// <summary>Nothing failed: the card names no repository yet (SND-WAKE-017). The list is under the line.</summary>
    internal const string CardChooseRepo = "Choose a repository, and the agent starts there.";

    /// <summary>The same, on a computer that has none to choose.</summary>
    internal const string CardAddRepo = "Add a repository in Settings, and the agent can start there.";

    /// <summary>The app's own code for <see cref="CardAddRepo"/>; Sindri never answers it.</summary>
    internal const string NoRepoToChooseCode = "SND-UI-NO-REPOSITORY";

    /// <summary>True for a line about Start that asks for something and reports no failure.</summary>
    /// <param name="note">The card's line.</param>
    /// <returns>Whether it is calm.</returns>
    internal static bool IsStartAsk(string note) => string.Equals(note, CardChooseRepo, StringComparison.Ordinal) || string.Equals(note, CardAddRepo, StringComparison.Ordinal);

    /// <summary>True for the refusal of a Sindri that can't start a card's first agent yet.</summary>
    /// <param name="error">The refusal.</param>
    /// <returns>Whether it is SND-WAKE-099.</returns>
    internal static bool IsStartNotBuilt(Error error) => string.Equals(error.Code, "SND-WAKE-099", StringComparison.Ordinal);

    /// <summary>Why no agent started or came back.</summary>
    /// <param name="error">The refusal.</param>
    /// <param name="resumes">Whether Resume was pressed.</param>
    /// <returns>The words.</returns>
    internal static string CardStartFailed(Error error, bool resumes)
    {
        if (IsStartNotBuilt(error) && !resumes)
        {
            return CardStartNotBuilt;
        }

        if (IsStartUnanswered(error))
        {
            return resumes ? CardResumeNoAnswer : CardStartNoAnswer;
        }

        if (CardWakeRefused(error.Code) is { } plain)
        {
            return plain;
        }

        return BoardActionFailed(resumes ? "resume the agent" : "start an agent", error);
    }

    // why: Sindri's sentences for these name card ids and API arguments, which the CLI and MCP need and a person at the card does not
    private static string? CardWakeRefused(string code) => code switch
    {
        NoRepoToChooseCode => CardAddRepo,
        "SND-WAKE-017" => CardChooseRepo,
        "SND-WAKE-001" => "This card already has an agent that Sindri can't type into. Look at it before you start another.",
        "SND-WAKE-004" or "SND-WAKE-005" => "The card changed meanwhile. Press the button again.",
        "SND-WAKE-006" => "Too many messages wait for this card. Try again when the agent has taken one.",
        "SND-WAKE-008" => "An earlier message to this card may not have arrived. Check the agent's terminal, then release it.",
        "SND-WAKE-009" => "The agent's app isn't installed or signed in on this computer. Sign in to it, then try again.",
        "SND-WAKE-010" => "The agent is out of usage. Try again when it resets.",
        "SND-WAKE-011" => "Three tries on this card failed. Look at its last agent before you try again.",
        "SND-WAKE-012" => "Only you, or your paired phone, can do that.",
        "SND-WAKE-013" => "That was sent already.",
        "SND-WAKE-015" => "The chosen model doesn't offer that effort. Pick another, then try again.",
        "SND-WAKE-018" => "A skill this needs isn't installed for the card's agent. Install it, then try again.",
        "SND-WAKE-019" => "The card has no usable value for a skill, such as a ticket or a pull request. Add or correct it, then try again.",
        "SND-WAKE-020" => "The text stands in the agent's input box and was not sent. Open the agent's terminal and press Enter yourself.",
        "SND-WAKE-099" => "Sindri can't bring this agent back yet.",
        _ => code.StartsWith("SND-WAKE-", StringComparison.Ordinal) ? "Sindri refused that. Look at the card's agent, then try again." : null,
    };

    // SND-UI-001 is not one of them: with no Sindri running, nothing was sent
    private static bool IsStartUnanswered(Error error) =>
        string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriUiErrors.BadAnswer.Code, StringComparison.Ordinal);

    /// <summary>The server's note about a text that waits (CardWakeSentences.Waiting).</summary>
    internal const string CardWaitingSentence = "Your message is waiting and goes in when the agent takes it.";

    /// <summary>What became of a Start that Sindri took. None of these speaks of a message: a text that went with a Start is listed under the terminal.</summary>
    /// <param name="outcome">The wake call's outcome.</param>
    /// <returns>The words.</returns>
    internal static string CardStartOutcome(string outcome) => outcome switch
    {
        "started" or "resumed" or "answered" => "Agent started.",
        "delivered" => "An agent already runs on this card. Its terminal is open.",
        "queued" => "Waiting for the card's agent.",
        "cancelled" => string.Empty,
        _ => "Sindri can't tell if an agent started. Look at the agent's terminal.",
    };
}
