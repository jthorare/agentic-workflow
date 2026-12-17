using System.Globalization;
using System.Text;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// What the board does to text and links it did not write (boards spec D14): a PR's title and author come from GitHub, so a title is drawn without
/// terminal escape sequences, control characters, direction overrides (which could reorder what the owner reads) or other invisible characters, and a link is opened only when it is https.
/// </summary>
internal static class BoardText
{
    private const char Escape = '\u001b';
    private const char Bell = '\u0007';
    private const char Csi = '\u009b';
    private const int Joiner = 0x200D;

    /// <summary>
    /// The text without ANSI escape sequences, control characters and Unicode format characters (direction controls, zero-width characters, tag characters); runs of white space
    /// become one space. The zero-width joiner stays, because a joined emoji needs it.
    /// </summary>
    /// <param name="text">The text as served.</param>
    /// <returns>The text to draw; empty for null and for text with nothing visible in it.</returns>
    internal static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var kept = new StringBuilder(text.Length);
        var (space, visible) = (false, false);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is Escape or Csi)
            {
                i = SkipSequence(text, i);
                continue;
            }

            _ = Rune.DecodeFromUtf16(text.AsSpan(i), out var rune, out var length);   // half a surrogate pair reads as U+FFFD
            i += length - 1;
            if (Rune.IsWhiteSpace(rune))
            {
                space = kept.Length > 0;
                continue;
            }

            if (IsHidden(rune))
            {
                continue;
            }

            _ = kept.Append(space ? " " : string.Empty).Append(rune.ToString());
            visible |= rune.Value != Joiner;
            space = false;
        }

        return visible ? kept.ToString() : string.Empty;
    }

    /// <summary>The link as one the app may open: absolute and https.</summary>
    /// <param name="url">The link as served.</param>
    /// <returns>The link, or null when it is missing, relative or of any other scheme (http, file, javascript, a custom app scheme).</returns>
    internal static Uri? HttpsLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var link) && string.Equals(link.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && link.Host.Length > 0 ? link : null;

    // The index of the last character of the escape sequence that starts at 'start': CSI (ESC [ … final byte, or the one-character C1 form),
    // OSC (ESC ] … BEL or ESC \), or ESC and the one character after it. A sequence the text ends inside takes the rest of the text.
    private static int SkipSequence(string text, int start)
    {
        var i = start;
        if (text[i] == Escape)
        {
            if (++i >= text.Length)
            {
                return text.Length - 1;
            }

            if (text[i] == ']')
            {
                return SkipOsc(text, i + 1);
            }

            if (text[i] != '[')
            {
                return i;
            }
        }

        for (i++; i < text.Length; i++)
        {
            if (text[i] is >= '@' and <= '~')
            {
                return i;
            }
        }

        return text.Length - 1;
    }

    private static int SkipOsc(string text, int from)
    {
        for (var i = from; i < text.Length; i++)
        {
            if (text[i] == Bell)
            {
                return i;
            }

            if (text[i] == Escape)
            {
                return i + 1 < text.Length && text[i + 1] == '\\' ? i + 1 : i;
            }
        }

        return text.Length - 1;
    }

    // A control character, or a format character (category Cf) other than the joiner: none of them draws anything, and some reorder or hide what is drawn.
    private static bool IsHidden(Rune rune) => Rune.IsControl(rune) || (rune.Value != Joiner && Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format);
}
