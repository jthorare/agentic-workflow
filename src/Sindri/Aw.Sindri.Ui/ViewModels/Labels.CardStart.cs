using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a card's Start (issue 6086).</summary>
internal static partial class Labels
{
    /// <summary>What the agent is told.</summary>
    internal const string CardStartText = "Start on this card.";

    /// <summary>Sindri has no way yet to start the first agent of a card (SND-WAKE-099).</summary>
    internal const string CardStartNotBuilt = "Couldn't start an agent: Sindri can't start one from this button yet. Start the card's workflow instead.";

    /// <summary>A Resume that got no answer.</summary>
    internal const string CardResumeNoAnswer = "No answer came from Sindri. The agent may be back. Press Resume again to ask with the same request.";

    /// <summary>The request went out and no answer came back.</summary>
    internal const string CardStartNoAnswer = "No answer came from Sindri. The agent may have started. Press Start again to ask with the same request.";

    /// <summary>The message of this Start was taken back before it reached an agent.</summary>
    internal const string CardStartCancelled = "That start was taken back. Press Start to ask again.";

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

        return BoardActionFailed(resumes ? "resume the agent" : "start an agent", error);
    }

    // SND-UI-001 is not one of them: with no Sindri running, nothing was sent
    private static bool IsStartUnanswered(Error error) =>
        string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriUiErrors.BadAnswer.Code, StringComparison.Ordinal);

    /// <summary>What became of a Start that Sindri took.</summary>
    /// <param name="outcome">The wake call's outcome.</param>
    /// <returns>The words.</returns>
    internal static string CardStartOutcome(string outcome) => outcome switch
    {
        "started" or "resumed" or "answered" => "Agent started.",
        "delivered" => "An agent already runs on this card. It got your message.",
        "queued" => "Your message waits for the card's agent.",
        "cancelled" => string.Empty,
        _ => "Sindri can't tell if the agent got your message. Look at the agent's terminal.",
    };
}
