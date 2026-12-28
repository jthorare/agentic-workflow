using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Reads the input box off a captured Claude Code or Codex screen: the last prompt-mark row right under a rule, down to the next rule.</summary>
internal static partial class AgentInputBox
{
    private const int ProbeLength = 30;
    private const char Rule = '─';
    private const char Corner = '╰';
    private const char Command = '!';

    /// <summary>Whether the box still holds <paramref name="line"/>.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>Null when no box can be read.</returns>
    internal static bool? Holds(string screen, string line)
    {
        var rows = screen.Split('\n');
        var command = line.StartsWith(Command);
        if (Find(rows, command) is not { } found)
        {
            return null;
        }

        var box = Squeeze(string.Concat(rows[found.Start..found.End])[1..]);
        var probe = Squeeze(rows[found.Start][0] == Command ? line[1..] : line);

        // why: an agent folds a long paste into a "[Pasted ...]" stand-in, which is still unsent text
        return box.Contains("[Pasted", StringComparison.Ordinal) || box.Contains(probe[..Math.Min(ProbeLength, probe.Length)], StringComparison.Ordinal)
            || box.EndsWith(probe[^Math.Min(ProbeLength, probe.Length)..], StringComparison.Ordinal);   // why: a box shows the end of a line that is too long for it
    }

    /// <summary>The rows of the input box: the last prompt-mark row right under a rule, down to the next rule.</summary>
    /// <param name="rows">The screen's rows.</param>
    /// <param name="command">Whether the mark can be an exclamation mark too: Claude Code draws it for a line that starts with one, in place of its arrow.</param>
    /// <returns>The first row and the row behind the last one, or null when no box shows.</returns>
    internal static (int Start, int End)? Find(string[] rows, bool command = false)
    {
        for (var start = rows.Length - 1; start > 0; start--)
        {
            if ((IsPrompt(rows[start]) || (command && rows[start].StartsWith(Command))) && rows[start - 1].StartsWith(Rule))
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

    /// <summary>Whether the lowest mark stands on a numbered row that is not <paramref name="line"/>.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>False when the row is the typed text, which can start with a number too.</returns>
    internal static bool MarksAnother(string screen, string line)
    {
        var rows = screen.Split('\n');
        var at = LowestMark(rows);
        if (line.StartsWith(Command) && Find(rows, command: true) is { } box && box.Start > at)
        {
            return false;
        }

        return at >= 0 && MarkedOption.IsMatch(rows[at]) && !IsTyped(rows, at, Unframed(line));
    }

    /// <summary>Whether the lowest mark is the input box's own.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <returns>False also when no box shows.</returns>
    internal static bool MarksBox(string screen)
    {
        var rows = screen.Split('\n');
        return Find(rows) is { } box && box.Start == LowestMark(rows);
    }

    private static int LowestMark(string[] rows) => Array.FindLastIndex(rows, static row => IsPrompt(row.TrimStart(' ', '\u2502')));

    // The rows from the mark on hold the whole text and nothing else, no numbered row stands right above it or anywhere below it, and the box ends below it.
    private static bool IsTyped(string[] rows, int at, string typed)
    {
        var shown = Unframed(rows[at])[1..];
        var next = at + 1;
        while (next < rows.Length && shown.Length < typed.Length)
        {
            shown += Unframed(rows[next++]);
        }

        return string.Equals(shown, typed, StringComparison.Ordinal) && !(at > 0 && NumberedRow.IsMatch(rows[at - 1])) && !rows.Skip(next).Any(NumberedRow.IsMatch) && BoxEnds(rows[next..]);
    }

    // why: a list whose other options are off the screen has nothing below its mark, or the rest of the option. A box has its frame there, or a blank row and a footer.
    // What the footer says is not asked: Codex changes it while text stands in the box (issue 7127).
    private static bool BoxEnds(string[] below) =>
        below.Length > 0 && (below[0].TrimStart() is [Rule or Corner, ..] || (string.IsNullOrWhiteSpace(below[0]) && below.Any(static row => !string.IsNullOrWhiteSpace(row))));

    private static string Unframed(string text) => Squeeze(text).Replace("\u2502", string.Empty, StringComparison.Ordinal);

    [GeneratedRegex(@"^[ \u2502]*[0-9]+\. ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumberedRow { get; }

    [GeneratedRegex(@"^[ \u2502]*[\u276F\u203A] [0-9]+\. ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MarkedOption { get; }

    // Claude Code draws '❯', Codex '›'.
    private static bool IsPrompt(string row) => row.StartsWith('❯') || row.StartsWith('›');

    private static string Squeeze(string text) => new([.. text.Where(static c => !char.IsWhiteSpace(c))]);
}
