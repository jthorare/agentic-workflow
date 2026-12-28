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
        if (Find(rows) is not { } found)
        {
            return null;
        }

        var box = Squeeze(string.Concat(rows[found.Start..found.End])[1..]);
        var probe = Squeeze(line);

        // why: an agent folds a long paste into a "[Pasted ...]" stand-in, which is still unsent text
        return box.Contains("[Pasted", StringComparison.Ordinal) || box.Contains(probe[..Math.Min(ProbeLength, probe.Length)], StringComparison.Ordinal)
            || box.EndsWith(probe[^Math.Min(ProbeLength, probe.Length)..], StringComparison.Ordinal);   // why: a box shows the end of a line that is too long for it
    }

    /// <summary>The rows of the input box: the last prompt-mark row right under a rule, down to the next rule.</summary>
    /// <param name="rows">The screen's rows.</param>
    /// <returns>The first row and the row behind the last one, or null when no box shows.</returns>
    internal static (int Start, int End)? Find(string[] rows)
    {
        for (var start = rows.Length - 1; start > 0; start--)
        {
            if (IsPrompt(rows[start]) && rows[start - 1].StartsWith(Rule))
            {
                var end = Array.FindIndex(rows, start, static row => row.StartsWith(Rule));
                return (start, end < 0 ? rows.Length : end);
            }
        }

        return null;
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
