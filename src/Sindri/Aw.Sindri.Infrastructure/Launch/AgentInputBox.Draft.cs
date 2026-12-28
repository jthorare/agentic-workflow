namespace Aw.Sindri.Infrastructure.Launch;

// A draft in Codex's box. Claude Code's is read by PromptScreen (issue 7040).
internal static partial class AgentInputBox
{
    private const char CodexMark = '\u203A';

    /// <summary>Whether somebody's text stands in Codex's input box, framed or not. Dim text is the suggestion Codex draws there.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="undimmed">The same text with every dim character blanked.</param>
    /// <returns>False also when the lowest prompt mark isn't Codex's.</returns>
    internal static bool HoldsCodexDraft(string screen, string undimmed)
    {
        var rows = screen.Split('\n');
        var start = Array.FindLastIndex(rows, IsPrompt);
        if (start < 0 || rows[start][0] != CodexMark)
        {
            return false;
        }

        var rule = Array.FindIndex(rows, start, static row => row.StartsWith(Rule));
        var framed = start > 0 && rows[start - 1].StartsWith(Rule) && rule >= 0;
        var end = framed ? rule : start + rows.Skip(start).TakeWhile(static row => !string.IsNullOrWhiteSpace(row)).Count();
        var typed = undimmed.Split('\n')[start..end];
        return Squeeze(typed[0][1..] + string.Concat(typed.Skip(1))).Length > 0;
    }
}
