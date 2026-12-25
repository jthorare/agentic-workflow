using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of a card's Start (issue 6086).</summary>
internal static partial class Labels
{
    /// <summary>What the agent is told when nothing was typed.</summary>
    internal const string CardStartText = "Start on this card.";

    /// <summary>Sindri has no way yet to start the first agent of a card (SND-WAKE-099).</summary>
    internal const string CardStartNotBuilt = "Couldn't start an agent: Sindri can't start one from this button yet. Start the card's workflow instead.";

    /// <summary>True for the refusal of a Sindri that can't start a card's first agent yet.</summary>
    /// <param name="error">The refusal.</param>
    /// <returns>Whether it is SND-WAKE-099.</returns>
    internal static bool IsStartNotBuilt(Error error) => string.Equals(error.Code, "SND-WAKE-099", StringComparison.Ordinal);

    /// <summary>Why no agent started.</summary>
    /// <param name="error">The refusal.</param>
    /// <returns>The words.</returns>
    internal static string CardStartFailed(Error error) => IsStartNotBuilt(error) ? CardStartNotBuilt : BoardActionFailed("start an agent", error);

    /// <summary>What to do for a card that has no repository.</summary>
    /// <param name="hasIssue">Whether the card has an issue already, so the panel offers no box for one.</param>
    /// <returns>The words.</returns>
    internal static string CardStartNeedsRepo(bool hasIssue) => hasIssue
        ? "Neither this card nor its board has a repository: choose one, then press Start again."
        : "Neither this card nor its board has a repository: paste a GitHub issue link under Details, then press Start again.";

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
