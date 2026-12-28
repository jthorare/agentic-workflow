using System.Text;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// Puts the @mentions of a prefilled comment in backticks, so a model's words notify nobody and the person sees what goes out. A mention already in code
/// stays as it is.
/// </summary>
internal static class ReviewMentions
{
    private const string Tildes = "~~~";

    /// <summary>The text with every mention outside code quoted.</summary>
    internal static string Quoted(string text)
    {
        var mentions = new List<Range>();
        var stray = 0;
        for (var at = 0; at < text.Length;)
        {
            at = text[at] switch
            {
                '~' => AfterFence(text, at),
                '`' => AfterTicks(text, at, ref stray),
                '@' => AfterMention(text, at, mentions),
                _ => at + 1,
            };
        }

        // why: a backtick with no partner could pair with ours and leave the mention outside; a longer run of them can't
        return Marked(text, mentions, new string('`', stray + 1));
    }

    private static string Marked(string text, List<Range> mentions, string mark)
    {
        var quoted = new StringBuilder(text.Length);
        var copied = 0;
        foreach (var mention in mentions)
        {
            var (start, end) = (mention.Start.Value, mention.End.Value);
            var before = start > 0 && text[start - 1] == '`' ? " " : string.Empty;
            var after = end < text.Length && text[end] == '`' ? " " : string.Empty;
            _ = quoted.Append(text, copied, start - copied).Append(before).Append(mark).Append(text, start, end - start).Append(mark).Append(after);
            copied = end;
        }

        return quoted.Append(text, copied, text.Length - copied).ToString();
    }

    // What "~~~" opens ends at the next "~~~"; with none it is plain text.
    private static int AfterFence(string text, int at)
    {
        if (string.CompareOrdinal(text, at, Tildes, 0, Tildes.Length) != 0)
        {
            return at + 1;
        }

        var close = text.IndexOf(Tildes, at + Tildes.Length, StringComparison.Ordinal);
        return close < 0 ? at + 1 : close + Tildes.Length;
    }

    // A code span or a fence is skipped whole; a run with no partner is remembered by its length.
    private static int AfterTicks(string text, int at, ref int stray)
    {
        var run = RunAt(text, at);
        var close = Partner(text, at + run, run);
        if (close >= 0)
        {
            return close + run;
        }

        stray = Math.Max(stray, run);
        return at + run;
    }

    private static int RunAt(string text, int at)
    {
        var end = at;
        while (end < text.Length && text[end] == '`')
        {
            end++;
        }

        return end - at;
    }

    // Where a run of exactly as many backticks starts, else -1. One or two end with their paragraph, as on GitHub; three or more are a fence.
    private static int Partner(string text, int from, int run)
    {
        for (var at = from; at < text.Length;)
        {
            if (text[at] == '`')
            {
                var found = RunAt(text, at);
                if (found == run)
                {
                    return at;
                }

                at += found;
            }
            else if (run < 3 && StartsBlankLine(text, at))
            {
                return -1;
            }
            else
            {
                at++;
            }
        }

        return -1;
    }

    // A line break, spaces or tabs, and a second line break.
    private static bool StartsBlankLine(string text, int at)
    {
        var second = AfterBreak(text, at);
        if (second < 0)
        {
            return false;
        }

        while (second < text.Length && text[second] is ' ' or '\t')
        {
            second++;
        }

        return AfterBreak(text, second) >= 0;
    }

    // Past the "\n" or "\r\n" that starts here, else -1.
    private static int AfterBreak(string text, int at)
    {
        var feed = at < text.Length && text[at] == '\r' ? at + 1 : at;
        return feed < text.Length && text[feed] == '\n' ? feed + 1 : -1;
    }

    // "@name" or "@org/team", not after a letter, a digit, "." or "/" (an address or a path).
    private static int AfterMention(string text, int at, List<Range> mentions)
    {
        var glued = at > 0 && (char.IsAsciiLetterOrDigit(text[at - 1]) || text[at - 1] is '.' or '/');
        if (glued || at + 1 >= text.Length || !char.IsAsciiLetterOrDigit(text[at + 1]))
        {
            return at + 1;
        }

        var end = at + 2;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '-'))
        {
            end++;
        }

        end = AfterTeam(text, end);
        mentions.Add(at..end);
        return end;
    }

    // The "/team" part ends at its last character that isn't a "."; without one it is not part of the mention.
    private static int AfterTeam(string text, int slash)
    {
        if (slash >= text.Length || text[slash] != '/')
        {
            return slash;
        }

        var end = slash;
        for (var at = slash + 1; at < text.Length && (char.IsAsciiLetterOrDigit(text[at]) || text[at] is '.' or '_' or '-'); at++)
        {
            if (text[at] != '.')
            {
                end = at + 1;
            }
        }

        return end;
    }
}
