using System.Text;

namespace Aw.Meta.Core.Coordination;

/// <summary>
/// Turns a pane capture with its styles (tmux capture-pane -e) into the plain text tmux prints without them, less one thing: what Claude only
/// suggests in an empty input box. It draws a suggested prompt and its placeholder there in dim text, which nobody typed (#5440).
/// When Claude draws the cursor itself, the first letter is under that cursor: in reverse video, and not dim.
/// </summary>
public static class StyledCapture
{
    private const char Esc = '\u001b';
    private const char Bel = '\u0007';

    // How a character looks: one letter for each character of a row that is text. The prompt mark and spaces are not.
    private const char DimLook = 'd';
    private const char ReverseLook = 'r';
    private const char PlainLook = 'p';

    private sealed record Row(string Text, string Looks);

    // The two settings that tell a suggestion from typed text.
    private readonly record struct Style(bool Dim, bool Reverse)
    {
        public char Look => Dim ? DimLook : Reverse ? ReverseLook : PlainLook;
    }

    /// <summary>The plain text of a styled capture. In the input box (the prompt row between two rules) a suggestion is left out: text that is all dim, or all dim after one first character in reverse video. A box with any other text stays whole.</summary>
    /// <param name="capture">What tmux printed, escape sequences included.</param>
    /// <returns>The text without any escape sequence.</returns>
    public static string Plain(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var rows = Rows(capture);
        string[] lines = [.. rows.Select(static r => r.Text)];
        var start = PromptRow.Find(lines);
        if (start > 0 && lines[start - 1].StartsWith('─'))
        {
            var rule = Array.FindIndex(lines, start, static l => l.StartsWith('─'));
            if (rule > 0 && IsSuggestion(string.Concat(rows[start..rule].Select(static r => r.Looks))))
            {
                Empty(lines, start, rule);
            }
        }

        return string.Join('\n', lines);
    }

    // An empty box passes too. One character in reverse video with no dim text after it is a typed one under the cursor.
    private static bool IsSuggestion(string looks) =>
        looks.AsSpan(looks.Length > 1 && looks[0] == ReverseLook ? 1 : 0).IndexOfAnyExcept(DimLook) < 0;

    // Keeps the prompt mark and the space after it, and the number of rows.
    private static void Empty(string[] lines, int start, int rule)
    {
        var text = lines[start][1..].TrimStart();
        lines[start] = lines[start][..^text.Length];
        Array.Fill(lines, string.Empty, start + 1, rule - start - 1);
    }

    private static List<Row> Rows(string capture)
    {
        var rows = new List<Row>();
        var text = new StringBuilder();
        var looks = new StringBuilder();
        var style = default(Style);
        var at = 0;
        while (at < capture.Length)
        {
            var next = capture[at] == Esc ? End(capture, at + 1) : at + 1;
            if (capture[at] == Esc)
            {
                style = Styled(capture[at..next], style);
            }
            else if (capture[at] == '\n')
            {
                rows.Add(Ended(text, looks));
            }
            else if (!IsShift(capture[at]))
            {
                _ = IsText(capture[at], text.Length) ? looks.Append(style.Look) : looks;
                _ = text.Append(capture[at]);
            }

            at = next;
        }

        rows.Add(Ended(text, looks));
        return rows;
    }

    // With the styles tmux can keep the spaces at the end of a row; without them it drops them.
    private static Row Ended(StringBuilder text, StringBuilder looks)
    {
        var row = new Row(text.ToString().TrimEnd(' '), looks.ToString());
        _ = text.Clear();
        _ = looks.Clear();
        return row;
    }

    // The second half of a surrogate pair is not a character of its own.
    private static bool IsText(char c, int column) => !char.IsWhiteSpace(c) && !char.IsLowSurrogate(c) && !(column == 0 && c == '❯');

    // Shift out and shift in: tmux puts them around line-drawing characters.
    private static bool IsShift(char c) => c is '\u000e' or '\u000f';

    // Where the escape sequence ends whose ESC stands right before the index.
    private static int End(string text, int at) => at >= text.Length ? at : text[at] switch
    {
        '[' => Past(text, at + 1, lastParameter: '?', firstFinal: '@'),
        ']' or 'P' or 'X' or '^' or '_' => PastString(text, at + 1),
        _ => Past(text, at, lastParameter: '/', firstFinal: '0'),
    };

    // Past the parameters and the final character. A cut or broken sequence ends where it stops making sense.
    private static int Past(string text, int at, char lastParameter, char firstFinal)
    {
        while (at < text.Length && text[at] >= ' ' && text[at] <= lastParameter)
        {
            at++;
        }

        return at < text.Length && text[at] >= firstFinal && text[at] <= '~' ? at + 1 : at;
    }

    // Past an OSC or another string sequence, as a link has: up to BEL or ESC \. One that never ends stops at the end of its row.
    private static int PastString(string text, int at)
    {
        while (at < text.Length && text[at] is not ('\n' or Bel or Esc))
        {
            at++;
        }

        if (at < text.Length && text[at] == Bel)
        {
            return at + 1;
        }

        return at + 1 < text.Length && text[at] == Esc && text[at + 1] == '\\' ? at + 2 : at;
    }

    // The style after the sequence. Only SGR (ESC [ ... m) changes it: 2 starts dim and 22 ends it, 7 starts reverse video and 27 ends it, and
    // 0 (or nothing) ends both.
    private static Style Styled(string sequence, Style style)
    {
        if (!IsSgr(sequence))
        {
            return style;
        }

        var codes = sequence[2..^1].Split(';');
        for (var at = 0; at < codes.Length; at += Width(codes, at))
        {
            style = codes[at].TrimStart('0') switch
            {
                "" => default,
                "2" => style with { Dim = true },
                "22" => style with { Dim = false },
                "7" => style with { Reverse = true },
                "27" => style with { Reverse = false },
                _ => style,
            };
        }

        return style;
    }

    // Some sequences end in m too but start with a sign, such as ESC [ > 4 ; 2 m for the keyboard.
    private static bool IsSgr(string sequence) =>
        sequence.StartsWith("\u001b[", StringComparison.Ordinal) && sequence.EndsWith('m') && sequence[2..^1].All(static c => char.IsAsciiDigit(c) || c is ';' or ':');

    // How many codes one setting takes: a colour brings its own numbers (38;5;n or 38;2;r;g;b), and a 2 or a 7 among them is not a style.
    private static int Width(string[] codes, int at) => codes[at] is not ("38" or "48" or "58") || at + 1 >= codes.Length ? 1 : codes[at + 1] switch
    {
        "5" => 3,
        "2" => 5,
        _ => 1,
    };
}
