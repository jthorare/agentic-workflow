using System.Text;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// Text another system wrote (a Linear name, description, comment or project update), made safe to draw as plain text: terminal escape sequences go whole
/// (ESC [ … and ESC ] …, so no "[31m" is left behind), every other control character goes, and so do the bidirectional marks and overrides, which can reorder
/// what a line says. Nothing is added and nothing else is touched: a zero-width joiner stays, because an emoji sequence needs it.
/// </summary>
internal static class UntrustedText
{
    private const char Escape = '\u001B';
    private const char Bell = '\u0007';
    private const char CsiC1 = '\u009B';
    private const char OscC1 = '\u009D';
    private const char StC1 = '\u009C';

    /// <summary>One line: the escape sequences, the control characters and the bidirectional marks are dropped; a tab or a line break becomes one space.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The line as plain text.</returns>
    internal static string Line(string text) => Strip(text, keepBreaks: false);

    /// <summary>A block: as <see cref="Line"/>, but line feeds and tabs stay (CRLF becomes LF), so paragraphs keep their shape.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The block as plain text.</returns>
    internal static string Block(string text) => Strip(text, keepBreaks: true);

    private static string Strip(string text, bool keepBreaks)
    {
        var kept = new StringBuilder(text.Length);
        var at = 0;
        while (at < text.Length)
        {
            var after = AfterSequence(text, at);
            if (after > at)
            {
                at = after;
                continue;
            }

            Keep(kept, text, at, keepBreaks);

            at++;
        }

        var plain = kept.ToString();
        return string.Equals(plain, text, StringComparison.Ordinal) ? text : plain;
    }

    // In one line a break stands for the space between two words; a CRLF is one break.
    private static void Keep(StringBuilder kept, string text, int at, bool keepBreaks)
    {
        var c = text[at];
        if (!keepBreaks && c is '\t' or '\n' or '\r')
        {
            if (c != '\r' || at + 1 >= text.Length || text[at + 1] != '\n')
            {
                _ = kept.Append(' ');
            }
        }
        else if (Stays(c, keepBreaks))
        {
            _ = kept.Append(c);
        }
    }

    // Where the escape sequence that starts at this character ends; the same index when none starts here.
    private static int AfterSequence(string text, int at)
    {
        var c = text[at];
        var introduced = c == Escape && at + 1 < text.Length ? text[at + 1] : '\0';
        return c == CsiC1 ? AfterCsi(text, at + 1)
            : c == OscC1 ? AfterOsc(text, at + 1)
            : introduced == '[' ? AfterCsi(text, at + 2)
            : introduced == ']' ? AfterOsc(text, at + 2)
            : at;
    }

    // A control sequence: parameter bytes (0x30 to 0x3F), intermediate bytes (0x20 to 0x2F), then one final byte (0x40 to 0x7E). One cut short ends where the first other character is, which stays.
    private static int AfterCsi(string text, int at)
    {
        while (at < text.Length && text[at] is >= ' ' and <= '?')
        {
            at++;
        }

        return at < text.Length && text[at] is >= '@' and <= '~' ? at + 1 : at;
    }

    // An operating system command (a title, a hyperlink): up to BEL or the string terminator (ESC \, or its one-byte form); one never ended stops at the line's end.
    private static int AfterOsc(string text, int at)
    {
        while (at < text.Length && text[at] is not ('\n' or '\r'))
        {
            var c = text[at];
            if (c is Bell or StC1)
            {
                return at + 1;
            }

            if (c == Escape)
            {
                return at + 1 < text.Length && text[at + 1] == '\\' ? at + 2 : at;
            }

            at++;
        }

        return at;
    }

    private static bool Stays(char c, bool keepBreaks) =>
        c switch
        {
            '\n' or '\t' => keepBreaks,
            '\u061C' or '\u200E' or '\u200F' => false,
            >= '\u202A' and <= '\u202E' => false,
            >= '\u2066' and <= '\u2069' => false,
            _ => !char.IsControl(c),
        };
}
