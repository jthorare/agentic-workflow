using System.Text;

namespace Aw.Meta.Core.Coordination;

/// <summary>
/// Turns a pane capture with its styles (tmux capture-pane -e) into the plain text tmux prints without them, less one thing: what Claude only
/// suggests in an empty input box. It draws a suggested prompt and its placeholder there in dim text, which nobody typed (#5440).
/// </summary>
public static class StyledCapture
{
    private const char Esc = '\u001b';
    private const char Bel = '\u0007';

    // A row's text, and whether it holds text that is not dim. The prompt mark does not count.
    private sealed record Row(string Text, bool Typed);

    /// <summary>The plain text of a styled capture. In the input box (the prompt row between two rules) text that is all dim is left out; a box with any other text stays whole.</summary>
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
            if (rule > 0 && !rows[start..rule].Exists(static r => r.Typed))
            {
                Empty(lines, start, rule);
            }
        }

        return string.Join('\n', lines);
    }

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
        var (dim, typed) = (false, false);
        var at = 0;
        while (at < capture.Length)
        {
            var next = capture[at] == Esc ? End(capture, at + 1) : at + 1;
            if (capture[at] == Esc)
            {
                dim = Dim(capture[at..next], dim);
            }
            else if (capture[at] == '\n')
            {
                rows.Add(Ended(text, typed));
                typed = false;
            }
            else if (!IsShift(capture[at]))
            {
                typed |= !dim && IsText(capture[at], text.Length);
                _ = text.Append(capture[at]);
            }

            at = next;
        }

        rows.Add(Ended(text, typed));
        return rows;
    }

    // With the styles tmux can keep the spaces at the end of a row; without them it drops them.
    private static Row Ended(StringBuilder text, bool typed)
    {
        var row = new Row(text.ToString().TrimEnd(' '), typed);
        _ = text.Clear();
        return row;
    }

    private static bool IsText(char c, int column) => !char.IsWhiteSpace(c) && !(column == 0 && c == '❯');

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

    // Whether text is dim after the sequence. Only SGR (ESC [ ... m) changes it: 2 starts dim, 22 and 0 (or nothing) end it.
    private static bool Dim(string sequence, bool dim)
    {
        if (!IsSgr(sequence))
        {
            return dim;
        }

        var codes = sequence[2..^1].Split(';');
        for (var at = 0; at < codes.Length; at += Width(codes, at))
        {
            dim = codes[at].TrimStart('0') switch
            {
                "2" => true,
                "" or "22" => false,
                _ => dim,
            };
        }

        return dim;
    }

    // Some sequences end in m too but start with a sign, such as ESC [ > 4 ; 2 m for the keyboard.
    private static bool IsSgr(string sequence) =>
        sequence.StartsWith("\u001b[", StringComparison.Ordinal) && sequence.EndsWith('m') && sequence[2..^1].All(static c => char.IsAsciiDigit(c) || c is ';' or ':');

    // How many codes one setting takes: a colour brings its own numbers (38;5;n or 38;2;r;g;b), and a 2 among them is not dim.
    private static int Width(string[] codes, int at) => codes[at] is not ("38" or "48" or "58") || at + 1 >= codes.Length ? 1 : codes[at + 1] switch
    {
        "5" => 3,
        "2" => 5,
        _ => 1,
    };
}
