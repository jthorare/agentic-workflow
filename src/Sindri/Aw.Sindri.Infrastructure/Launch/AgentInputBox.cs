namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Reads the input box off a captured Claude Code or Codex screen: the last prompt-mark row right under a rule, down to the next rule.</summary>
internal static class AgentInputBox
{
    private const int ProbeLength = 30;
    private const char Rule = '─';

    /// <summary>True when the screen shows the box and the box no longer holds <paramref name="line"/>.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>False also when no box can be read.</returns>
    internal static bool LetGoOf(string screen, string line)
    {
        var rows = screen.Split('\n');
        var start = rows.Length - 1;
        while (start > 0 && !(IsPrompt(rows[start]) && rows[start - 1].StartsWith(Rule)))
        {
            start--;
        }

        if (start <= 0)
        {
            return false;
        }

        var box = Squeeze(string.Concat(rows.Skip(start).TakeWhile(static row => !row.StartsWith(Rule)))[1..]);
        var probe = Squeeze(line);

        // why: an agent folds a long paste into a "[Pasted ...]" stand-in, which is still unsent text
        return !box.Contains("[Pasted", StringComparison.Ordinal) && !box.Contains(probe[..Math.Min(ProbeLength, probe.Length)], StringComparison.Ordinal);
    }

    // Claude Code draws '❯', Codex '›'.
    private static bool IsPrompt(string row) => row.StartsWith('❯') || row.StartsWith('›');

    private static string Squeeze(string text) => new([.. text.Where(static c => !char.IsWhiteSpace(c))]);
}
