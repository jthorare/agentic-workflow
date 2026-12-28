using System.Globalization;
using System.Text;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>Text that Sindri did not write, such as a pull request's title or an agent's last message, as the app may draw it: nothing in it can hide or reorder what the owner reads.</summary>
internal static class VisibleText
{
    private const int Joiner = 0x200D;
    private const int MaxIndent = 16;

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

        // Normalize standalone control-whitespace (\r, \v, \f, NEL) to \n before UntrustedText.Block so they collapse to spaces instead of being dropped.
        var normalized = text.Replace('\r', '\n').Replace('\v', '\n').Replace('\f', '\n').Replace('\u0085', '\n');
        var plain = UntrustedText.Block(normalized);
        var kept = new StringBuilder(plain.Length);
        var (space, visible) = (false, false);
        for (var i = 0; i < plain.Length; i++)
        {
            _ = Rune.DecodeFromUtf16(plain.AsSpan(i), out var rune, out var length);   // half a surrogate pair reads as U+FFFD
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

    /// <summary>
    /// <see cref="Clean"/> for text of several lines, such as a question that holds a whole plan: each line is cleaned on its own and keeps its leading spaces (at most sixteen, so none can push the text out of sight), and empty lines in a row become one.
    /// </summary>
    /// <param name="text">The text as served.</param>
    /// <returns>The text to draw; empty for null and for text with nothing visible in it.</returns>
    internal static string CleanLines(string? text)
    {
        var lines = new List<string>();
        foreach (var line in (text ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
        {
            var clean = Clean(line);
            if (clean.Length > 0)
            {
                lines.Add(new string(' ', Math.Min(line.Length - line.TrimStart(' ').Length, MaxIndent)) + clean);
            }
            else if (lines is [.., { Length: > 0 }])
            {
                lines.Add(string.Empty);
            }
        }

        return string.Join('\n', lines).TrimEnd('\n');
    }

    // A control character, or a format character (category Cf) other than the joiner: none of them draws anything, and some reorder or hide what is drawn.
    private static bool IsHidden(Rune rune) => Rune.IsControl(rune) || (rune.Value != Joiner && Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format);
}
