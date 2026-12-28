namespace Aw.Sindri.Infrastructure.Launch;

// What stands in a box without a frame, when nothing proves that it is one (issue 7127).
internal static partial class AgentInputBox
{
    /// <summary>Whether the lowest mark holds exactly the typed text, in what is a box or a question.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>False also for a box with a frame, and for a list that shows another option.</returns>
    internal static bool StandsUnframed(string screen, string line) =>
        Holds(screen, line) is null && !MarksAnother(screen, line) && BoxWithoutRule(screen) is { } box
        && (string.Equals(box.Text, Squeeze(line), StringComparison.Ordinal) || box.Text.Contains("[Pasted", StringComparison.Ordinal));

    /// <summary>Whether an input box can be read, whatever stands in it.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <returns>True for a box with or without a frame.</returns>
    internal static bool ShowsBox(string screen) => Shows(screen, before: null, "x", codex: true) is not null;

    /// <summary>Whether Codex's input box shows and nobody's text stands in it.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="undimmed">The same text with every dim character blanked.</param>
    /// <returns>False also when no box can be read.</returns>
    internal static bool ShowsEmptyCodex(string screen, string undimmed)
    {
        var rows = screen.Split('\n');
        var at = LowestMark(rows);
        return at >= 0 && rows[at][0] == CodexMark && !AsksToPick(screen) && ShowsBox(screen) && !HoldsCodexDraft(screen, undimmed);
    }
}
