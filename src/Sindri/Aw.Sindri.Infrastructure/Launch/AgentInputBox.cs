using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Reads the input box off a captured Claude Code or Codex screen: the last prompt-mark row right under a rule, down to the next rule.</summary>
internal static partial class AgentInputBox
{
    private const int ProbeLength = 30;
    private const char Rule = '─';

    /// <summary>Whether the box still holds <paramref name="line"/>.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>Null when no box can be read.</returns>
    internal static bool? Holds(string screen, string line)
    {
        var rows = screen.Split('\n');
        var start = rows.Length - 1;
        while (start > 0 && !(IsPrompt(rows[start]) && rows[start - 1].StartsWith(Rule)))
        {
            start--;
        }

        if (start <= 0)
        {
            return null;
        }

        var box = Squeeze(string.Concat(rows.Skip(start).TakeWhile(static row => !row.StartsWith(Rule)))[1..]);
        var probe = Squeeze(line);

        // why: an agent folds a long paste into a "[Pasted ...]" stand-in, which is still unsent text
        return box.Contains("[Pasted", StringComparison.Ordinal) || box.Contains(probe[..Math.Min(ProbeLength, probe.Length)], StringComparison.Ordinal);
    }

    /// <summary>Whether the agent shows a numbered list with its mark on an option, so that Enter would pick it.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <returns>False also for a list in the transcript above the input box.</returns>
    internal static bool AsksToPick(string screen)
    {
        var rows = screen.Split('\n');
        for (var i = rows.Length - 1; i >= 0; i--)
        {
            if (i > 0 && IsPrompt(rows[i]) && rows[i - 1].StartsWith(Rule))
            {
                return false;
            }

            // why: the lowest mark decides; a list above an input prompt, framed or not, is something already said
            if (IsPrompt(rows[i].TrimStart(' ', '\u2502')))
            {
                return MarkedOption.IsMatch(rows[i]);
            }
        }

        return false;
    }

    [GeneratedRegex(@"^[ \u2502]*[\u276F\u203A] [0-9]+\. ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MarkedOption { get; }

    // Claude Code draws '❯', Codex '›'.
    private static bool IsPrompt(string row) => row.StartsWith('❯') || row.StartsWith('›');

    private static string Squeeze(string text) => new([.. text.Where(static c => !char.IsWhiteSpace(c))]);
}
