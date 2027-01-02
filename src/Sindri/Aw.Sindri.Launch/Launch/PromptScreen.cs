using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What a screen captured with its styles shows of an agent's prompt.</summary>
/// <param name="Text">The screen without its styles.</param>
/// <param name="Typed">For Claude Code and Antigravity: what somebody typed in the input box, without white space and without the prompt suggested there in dim or muted text. Null when no such box shows.</param>
/// <param name="Mode">The mode of its vim keys, named under the box.</param>
internal sealed partial record PromptScreen(string Text, string? Typed, PromptMode Mode)
{
    private const char Normal = 'n';
    private const char Dim = 'd';
    private const char Reverse = 'r';
    private const string Placeholder = "Try\"";
    private const int MaxColumns = 1000;

    /// <summary>Reads a capture.</summary>
    /// <param name="styled">The captured text with its escape sequences.</param>
    /// <returns>What it shows.</returns>
    internal static PromptScreen Read(string styled)
    {
        var (text, styles) = Unstyle(styled);
        var rows = text.Split('\n');
        if (AgentInputBox.Find(rows) is not { } box)
        {
            return new PromptScreen(text, Typed: null, PromptMode.Unnamed);
        }

        var claude = rows[box.Start].StartsWith('❯');
        var marked = claude || AgentInputBox.IsAntigravityPrompt(rows[box.Start]);
        var scrolled = AgentInputBox.IsScrolledRule(rows[box.Start - 1]);
        if (!marked && !scrolled)
        {
            return new PromptScreen(text, Typed: null, PromptMode.Unnamed);
        }

        var skip = scrolled ? 0 : 1;   // behind the mark when the first row is still visible
        var from = rows.Take(box.Start).Sum(static r => r.Length + 1) + skip;
        var length = rows[box.Start..box.End].Sum(static r => r.Length + 1) - 1 - skip;
        var typed = ByHand(text.AsSpan(from, length), styles.AsSpan(from, length), claude);
        return new PromptScreen(text, scrolled && typed.Length == 0 ? "\u2191" : typed, Named(rows[box.End..]));
    }

    /// <summary>A capture's text with every dim character blanked.</summary>
    /// <param name="styled">The captured text with its escape sequences.</param>
    /// <returns>Row by row as long as <see cref="Text"/>.</returns>
    internal static string Undimmed(string styled)
    {
        var (text, styles) = Unstyle(styled);
        return new string([.. text.Select((c, i) => styles[i] == Dim && c != '\n' ? ' ' : c)]);
    }

    private static PromptMode Named(string[] below)
    {
        if (below.Any(static r => r.Contains("-- INSERT --", StringComparison.Ordinal)))
        {
            return PromptMode.Insert;
        }

        return below.Any(static r => r.Contains("-- VISUAL", StringComparison.Ordinal)) ? PromptMode.Visual : PromptMode.Unnamed;
    }

    private static string ByHand(ReadOnlySpan<char> text, ReadOnlySpan<char> styles, bool claude)
    {
        var typed = new StringBuilder();
        var last = Normal;
        var suggested = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                continue;
            }

            if (styles[i] == Dim)
            {
                suggested = true;
                continue;
            }

            last = styles[i];
            _ = typed.Append(text[i]);
        }

        // why: when Claude draws the cursor itself, the first letter of its suggestion is in reverse video and not dim (issue 5440)
        var cursor = suggested && typed.Length == 1 && last == Reverse;
        var words = typed.ToString();
        return claude && (cursor || words.StartsWith(Placeholder, StringComparison.Ordinal)) ? string.Empty : words;
    }

    // the text, and the style of each of its characters
    private static (string Text, string Styles) Unstyle(string styled)
    {
        var text = new StringBuilder(styled.Length);
        var styles = new StringBuilder(styled.Length);
        var (dim, muted, reverse, at) = (false, false, false, 0);
        foreach (Match escape in Escape.Matches(styled))
        {
            Add(styled.AsSpan(at, escape.Index - at));
            at = escape.Index + escape.Length;
            if (escape.Groups["sgr"] is { Success: true } sgr)
            {
                (dim, muted, reverse) = Style(sgr.Value.Split(';'), dim, muted, reverse);
            }
            else if (escape.Groups["right"] is { Success: true } right)
            {
                Add(new string(' ', Blanks(right.Value)));
            }
        }

        Add(styled.AsSpan(at));
        return (text.ToString(), styles.ToString());

        void Add(ReadOnlySpan<char> part)
        {
            foreach (var c in part)
            {
                if (c is '\n' or '\t' || !char.IsControl(c))
                {
                    _ = text.Append(c);
                    _ = styles.Append(StyleOf(dim || muted, reverse));
                }
            }
        }
    }

    private static char StyleOf(bool dim, bool reverse)
    {
        if (dim)
        {
            return Dim;
        }

        return reverse ? Reverse : Normal;
    }

    private static (bool Dim, bool Muted, bool Reverse) Style(string[] codes, bool dim, bool muted, bool reverse)
    {
        for (var i = 0; i < codes.Length; i++)
        {
            var colon = codes[i].IndexOf(':', StringComparison.Ordinal);
            var code = Number(colon >= 0 ? codes[i][..colon] : codes[i]);
            dim = Turned(dim, code, on: 2, off: 22);
            muted = Muted(muted, code) || IsBrightBlack(codes, i);
            reverse = Turned(reverse, code, on: 7, off: 27);
            i += colon < 0 && code is 38 or 48 or 58 ? ColorLength(codes, i + 1) : 0;
        }

        return (dim, muted, reverse);
    }

    // why: Antigravity draws its empty-box placeholder in bright black (SGR 90) rather than SGR 2 dim
    private static bool Muted(bool was, int code) =>
        code == 90 || (was && code is not (0 or (>= 30 and <= 39) or (>= 91 and <= 97)));

    // why: `rex capture` writes the same bright black as number 8 of the 256 colors (38;5;8 or 38:5:8)
    private static bool IsBrightBlack(string[] codes, int at) =>
        codes[at..] is ["38:5:8", ..] or ["38", "5", "8", ..];

    // why: `rex capture` can write blanks as a move to the right, also the one behind the prompt mark; no move is wider than a screen
    private static int Blanks(string columns) => Math.Clamp(Number(columns), 1, MaxColumns);

    private static int Number(string code)
    {
        if (code.Length == 0)
        {
            return 0;
        }

        return int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1;
    }

    private static bool Turned(bool was, int code, int on, int off) => code == on || (was && code != off && code != 0);

    // why: a color's own numbers follow it (38;5;2 or 38;2;1;2;3), and a 2 among them doesn't mean dim
    private static int ColorLength(string[] codes, int kind)
    {
        if (kind >= codes.Length)
        {
            return 0;
        }

        return codes[kind] switch { "5" => 2, "2" => 4, _ => 0 };
    }

    // a style, a move to the right, any other CSI sequence, a string such as a link's address, or a short escape
    [GeneratedRegex(
        "\u001b(?:\\[(?<sgr>[0-9;:]*)m|\\[(?<right>[0-9]*)C|\\[[ -?]*[@-~]"
        + "|[\\]P_^X][^\u0007\u001b]*(?:\u0007|\u001b\\\\)|[ -/]*[0-~])",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex Escape { get; }
}
