using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>
/// Sanitizes pane header titles, lanes, and badges in the Live Wall (boards spec PR 12):
/// strips ANSI escape sequences (CSI/OSC) and Unicode bidirectional override/isolate controls
/// (<c lang="text">U+202A</c>–<c lang="text">U+202E</c>, <c lang="text">U+2066</c>–<c lang="text">U+2069</c>, <c lang="text">U+200E</c>, <c lang="text">U+200F</c>, <c lang="text">U+061C</c>)
/// plus C0/DEL control characters so untrusted session titles cannot spoof or break the 340 px header.
/// </summary>
internal static partial class WallSanitizer
{
    /// <summary>Returns a clean single-line header string with ANSI escapes and bidi controls removed.</summary>
    internal static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var noAnsi = OscEscape.Replace(CsiEscape.Replace(text, string.Empty), string.Empty);
        var sb = new StringBuilder(noAnsi.Length);
        foreach (var ch in noAnsi)
        {
            if (IsForbidden(ch))
            {
                continue;
            }

            _ = sb.Append(ch is '\r' or '\n' or '\t' ? ' ' : ch);
        }

        return sb.ToString().Trim();
    }

    private static bool IsForbidden(char ch) =>
        ch is (>= '\u202A' and <= '\u202E')
        or (>= '\u2066' and <= '\u2069')
        or '\u200E' or '\u200F' or '\u061C'
        or '\x1B' or '\x7F'
        or (< ' ' and not ('\r' or '\n' or '\t'));

    [GeneratedRegex(@"\x1B\[[0-?]*[ -/]*[@-~]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CsiEscape { get; }

    [GeneratedRegex(@"\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OscEscape { get; }
}
