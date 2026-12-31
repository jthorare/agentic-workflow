using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Features.Boards;

/// <summary>Why a running agent's terminal takes no line: one cause, and what the person can do about it (issue 6827).</summary>
internal static class TerminalInputWords
{
    // why: no word of Resume, since it is refused until the end is recorded
    private const string Ended = "The agent has ended, but Sindri has not recorded that yet. Wait a moment, then look at the card again.";

    /// <summary>The sentence for a terminal that is not ready.</summary>
    /// <param name="input">What the terminal said.</param>
    /// <param name="attach">The launch's attach command, or null when none was recorded.</param>
    internal static string Of(TerminalInput input, IReadOnlyList<string>? attach) => input switch
    {
        TerminalInput.Ended => Ended,
        TerminalInput.Missing => InTmux(attach) ? Ended : "This agent runs in another app, so you can't type to it here. Write in that app.",
        // why: q leaves tmux's copy mode with both of its key sets; End and Escape do not
        TerminalInput.Scrolled => "The agent's terminal is scrolled up in another window. Press q in that window to go back to the live screen.",
        TerminalInput.Unknown or TerminalInput.Ready or _ => "Sindri can't read the agent's terminal now. Try again in a moment.",
    };

    // a T3 thread's command opens a link, or is empty
    private static bool InTmux(IReadOnlyList<string>? attach) => attach is null || attach.Contains("attach", StringComparer.Ordinal);
}
