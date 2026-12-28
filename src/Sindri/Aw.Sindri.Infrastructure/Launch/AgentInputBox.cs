using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Reads the input box off a captured Claude Code or Codex screen: the last prompt-mark row right under a rule, down to the next rule.</summary>
internal static partial class AgentInputBox
{
    private const int ProbeLength = 30;
    private const int MaxFooterRows = 3;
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

        return Has(Squeeze(string.Concat(rows.Skip(start).TakeWhile(static row => !row.StartsWith(Rule)))[1..]), line);
    }

    /// <summary>Like <see cref="Holds"/>, also for a box without a rule.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="line">The text that was typed.</param>
    /// <returns>Null when no box can be read.</returns>
    internal static bool? Shows(string screen, string line) =>
        Holds(screen, line) ?? (Unframed(screen) is { } box ? Has(box.Text, line) : null);

    /// <summary>Like <see cref="AsksToPick(string)"/> for the screen that waits for the Enter of <paramref name="typed"/>.</summary>
    /// <param name="screen">The captured pane text.</param>
    /// <param name="before">The screen before the text was typed, when it could be read.</param>
    /// <param name="typed">The line that was typed; a box without a rule that shows exactly it, over the footer it had before, is no list.</param>
    /// <returns>True when Enter could pick an option.</returns>
    internal static bool AsksToPick(string screen, string? before, string typed) =>
        AsksToPick(screen)
        && !(before is not null && Unframed(screen) is { } now && Unframed(before) is { } then
            && string.Equals(now.Text, Squeeze(typed), StringComparison.Ordinal)
            && string.Equals(now.Footer, then.Footer, StringComparison.Ordinal));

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

    // why: what was already said has the same mark; a box has only its own wrapped rows and a short footer below it, all indented
    private static (string Text, string Footer)? Unframed(string screen)
    {
        var rows = screen.Split('\n');
        var start = Array.FindLastIndex(rows, IsPrompt);
        if (start < 0)
        {
            return null;
        }

        var below = rows[(start + 1)..];
        var wrapped = below.TakeWhile(static row => !string.IsNullOrWhiteSpace(row)).Count();
        var footer = below.Skip(wrapped).Where(static row => !string.IsNullOrWhiteSpace(row)).Select(static row => row.TrimEnd()).ToArray();
        if (footer.Length > MaxFooterRows || below.Any(static row => !string.IsNullOrWhiteSpace(row) && !row.StartsWith(' ')))
        {
            return null;
        }

        return (Squeeze(rows[start][1..] + string.Concat(below.Take(wrapped))), string.Join('\n', footer));
    }

    // why: an agent folds a long paste into a "[Pasted ...]" stand-in, which is still unsent text
    private static bool Has(string box, string line)
    {
        var probe = Squeeze(line);
        return box.Contains("[Pasted", StringComparison.Ordinal) || box.Contains(probe[..Math.Min(ProbeLength, probe.Length)], StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^[ \u2502]*[\u276F\u203A] [0-9]+\. ", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MarkedOption { get; }

    // Claude Code draws '❯', Codex '›'.
    private static bool IsPrompt(string row) => row.StartsWith('❯') || row.StartsWith('›');

    private static string Squeeze(string text) => new([.. text.Where(static c => !char.IsWhiteSpace(c))]);
}
