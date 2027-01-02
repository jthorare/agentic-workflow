using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Reads the input box off a captured Claude Code, Codex or Antigravity screen: the last prompt-mark row right under a rule, or the rows under a scrolled `↑ N more` rule, down to the next rule.</summary>
internal static partial class AgentInputBox
{
    private const int ProbeLength = 30;
    private const char Rule = '─';
    private const char Command = '!';

    // Both agents leave the box and shortcut hint on screen while working. Codex shows the interrupt hint
    // above it, and Antigravity can put running subagents between the box and its footer.
    internal static bool IdlePrompt(string styled, string provider)
    {
        var screen = PromptScreen.Read(styled);
        var rows = screen.Text.Split('\n');
        if (Find(rows) is not { } box || box.End >= rows.Length || !MarksBox(screen.Text)
            || rows.Any(Working))
        {
            return false;
        }

        var footer = rows.Skip(box.End + 1).Where(static row => !string.IsNullOrWhiteSpace(row)).ToArray();
        if (footer.Length == 0 || !footer[^1].Contains("? for shortcuts", StringComparison.Ordinal))
        {
            return false;
        }

        return EmptyPrompt(styled, provider, screen, rows[box.Start], footer);
    }

    // A reply can mention the shortcut. The running status puts it inside the timer or on its own line.
    private static bool Working(string row) =>
        row.Contains("• esc to interrupt", StringComparison.OrdinalIgnoreCase) || row.Contains("(esc to interrupt)", StringComparison.OrdinalIgnoreCase)
        || row.Contains("(esc to cancel)", StringComparison.OrdinalIgnoreCase) || row.Contains("• esc to cancel", StringComparison.OrdinalIgnoreCase)
        || string.Equals(row.Trim(), "esc to interrupt", StringComparison.OrdinalIgnoreCase)
        || string.Equals(row.Trim(), "esc to cancel", StringComparison.OrdinalIgnoreCase);

    private static bool EmptyPrompt(string styled, string provider, PromptScreen screen, string mark, string[] footer) =>
        provider switch
        {
            "codex" => mark.StartsWith(CodexMark) && !HoldsCodexDraft(screen.Text, PromptScreen.Undimmed(styled)),
            "antigravity" => IsAntigravityPrompt(mark) && screen is { Typed.Length: 0, Mode: not PromptMode.Visual }
                && footer.Length == 1 && !footer[0].Contains("/agents", StringComparison.Ordinal),
            _ => false,
        };

    /// <summary>Whether the box still holds <paramref name="line"/>.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>Null when no box can be read.</returns>
    internal static bool? Holds(string screen, string line)
    {
        var rows = screen.Split('\n');
        var command = line.StartsWith(Command);
        return Find(rows, command) is { } found ? HoldsBox(rows, found, line, command) : null;
    }

    /// <summary>The rows of the input box: the last prompt-mark row right under a rule, or the rows under a scrolled `↑ N more` rule, down to the next rule.</summary>
    /// <param name="rows">The screen's rows.</param>
    /// <param name="command">Whether the mark can be an exclamation mark too: Claude Code draws it for a line that starts with one, in place of its arrow.</param>
    /// <returns>The first row and the row behind the last one, or null when no box shows.</returns>
    internal static (int Start, int End)? Find(string[] rows, bool command = false)
    {
        for (var start = rows.Length - 1; start > 0; start--)
        {
            if (IsBoxStart(rows, start, command))
            {
                var end = Array.FindIndex(rows, start, static row => row.StartsWith(Rule));
                if (!IsScrolledRule(rows[start - 1]) && IsAntigravityPrompt(rows[start]) && HasPromptBelow(rows, end))
                {
                    continue;
                }

                return (start, end < 0 ? rows.Length : end);
            }
        }

        return null;
    }

    /// <summary>Whether a rule row shows Claude Code's scrolled-input marker (`↑ N more`), with or without the session's name behind it.</summary>
    /// <param name="row">A single screen row.</param>
    /// <returns>True when the rule starts a scrolled input box.</returns>
    internal static bool IsScrolledRule(string row) => ScrolledRule.IsMatch(row);

    /// <summary>Whether the agent shows a numbered list with its mark on an option, so that Enter would pick it.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <returns>False also for a list in the transcript above the input box.</returns>
    internal static bool AsksToPick(string screen)
    {
        var rows = screen.Split('\n');
        for (var i = rows.Length - 1; i >= 0; i--)
        {
            if (i > 0 && IsBoxStart(rows, i, command: false))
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
        if (Find(rows, line.StartsWith(Command)) is { } box && box.Start > at)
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
        return Find(rows) is { } box && !IsScrolledRule(rows[box.Start - 1]) && LowestMark(rows) <= box.Start;
    }

    private static bool HoldsBox(string[] rows, (int Start, int End) found, string line, bool command)
    {
        var scrolled = IsScrolledRule(rows[found.Start - 1]);
        var raw = string.Concat(rows[found.Start..found.End]);
        var box = Squeeze(scrolled ? raw : raw[1..]);
        var stripCommand = command && (scrolled || rows[found.Start].StartsWith(Command));
        var probe = Squeeze(stripCommand ? line[1..] : line);
        var tail = probe[^Math.Min(ProbeLength, probe.Length)..];
        return scrolled ? HoldsTail(box, tail) : HoldsMarked(box, probe, tail);
    }

    private static bool HoldsTail(string box, string tail) => tail.Length > 0 && box.EndsWith(tail, StringComparison.Ordinal);

    // why: an agent folds a long paste into a "[Pasted ...]" stand-in, which is still unsent text
    private static bool HoldsMarked(string box, string probe, string tail) =>
        box.Contains("[Pasted", StringComparison.Ordinal) || box.Contains(probe[..Math.Min(ProbeLength, probe.Length)], StringComparison.Ordinal)
        || box.EndsWith(tail, StringComparison.Ordinal);   // why: a box shows the end of a line that is too long for it

    private static bool IsBoxStart(string[] rows, int start, bool command)
    {
        var row = rows[start];
        var above = rows[start - 1];
        if (IsScrolledRule(above))
        {
            return !row.StartsWith(Rule);
        }

        return above.StartsWith(Rule) && (IsPrompt(row) || (IsAntigravityPrompt(row) && HasRuleBelow(rows, start)) || (command && row.StartsWith(Command)));
    }

    private static bool HasRuleBelow(string[] rows, int start) =>
        Array.FindIndex(rows, start, static row => row.StartsWith(Rule)) >= 0;

    private static bool HasPromptBelow(string[] rows, int end) =>
        Array.FindIndex(rows, end + 1, static row => IsPrompt(row.TrimStart(' ', '\u2502'))) >= 0;

    private static int LowestMark(string[] rows) => Array.FindLastIndex(rows, static row => IsPrompt(row.TrimStart(' ', '\u2502')));

    // The rows from the mark on hold the whole text and nothing else, and no numbered row stands right above it or anywhere below it.
    private static bool IsTyped(string[] rows, int at, string typed)
    {
        var shown = Unframed(rows[at])[1..];
        var next = at + 1;
        while (next < rows.Length && shown.Length < typed.Length)
        {
            shown += Unframed(rows[next++]);
        }

        return string.Equals(shown, typed, StringComparison.Ordinal) && !(at > 0 && NumberedRow.IsMatch(rows[at - 1])) && !rows.Skip(next).Any(NumberedRow.IsMatch);
    }

    private static string Unframed(string text) => Squeeze(text).Replace("\u2502", string.Empty, StringComparison.Ordinal);

    // why: the same rule ends with the session's name, which every launch of Sindri has; a narrow pane shortens the name and leaves out the line before it
    [GeneratedRegex(@"^\u2500+\s+\u2191\s+[0-9]+\s+more(?:\s+\u2500+|(?:\s+\u2500+\s|\s{2}).*\s\u2500+)?\s*$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScrolledRule { get; }

    [GeneratedRegex(@"^[ \u2502]*[0-9]+\. ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NumberedRow { get; }

    [GeneratedRegex(@"^[ \u2502]*[\u276F\u203A] [0-9]+\. ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MarkedOption { get; }

    // Claude Code draws '❯', Codex '›'.
    private static bool IsPrompt(string row) => row.StartsWith('❯') || row.StartsWith('›');

    // Antigravity draws '>' (bare when trailing space is stripped, or followed by a space) inside horizontal rules.
    internal static bool IsAntigravityPrompt(string row) => row.StartsWith('>') && (row.Length == 1 || row[1] is ' ' or '\u00a0');

    private static string Squeeze(string text) => new([.. text.Where(static c => !char.IsWhiteSpace(c))]);
}
