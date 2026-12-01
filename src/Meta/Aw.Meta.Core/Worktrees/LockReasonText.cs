using System.Globalization;
using System.Text;

namespace Aw.Meta.Core.Worktrees;

/// <summary>
/// How a worktree lock's reason is printed. worktree-keep refuses a line break, any control character, U+2028 and U+2029 in a reason,
/// but a lock set by hand with "git worktree lock --reason" can hold them all, and the decoded text would reach the terminal and the
/// running log as it is. Every line that prints a reason read back from git goes through <see cref="OneLine"/>.
/// </summary>
public static class LockReasonText
{
    /// <summary>
    /// The reason on one line with no control character: a line break becomes one space, a tab "\t", any other control character "\xNN",
    /// and the line separator U+2028 and the paragraph separator U+2029 "\u2028" and "\u2029" (a terminal breaks the line at both).
    /// </summary>
    /// <param name="reason">The reason as git stores it.</param>
    /// <returns>The text to print.</returns>
    public static string OneLine(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        // Trim only spaces and tabs around a line break: StringSplitOptions.TrimEntries also trims U+0085, U+2028 and U+2029 (they
        // are white space), which would drop a trailing one before it is escaped.
        var joined = string.Join(' ', reason.Split(['\r', '\n']).Select(part => part.Trim(' ', '\t')).Where(part => part.Length > 0));
        if (!joined.Any(Escaped))
        {
            return joined;
        }

        var text = new StringBuilder(joined.Length + 8);
        foreach (var c in joined)
        {
            _ = c == '\t' ? text.Append(@"\t")
                : char.IsControl(c) ? text.Append(CultureInfo.InvariantCulture, $@"\x{(int)c:X2}")
                : Escaped(c) ? text.Append(CultureInfo.InvariantCulture, $@"\u{(int)c:X4}")
                : text.Append(c);
        }

        return text.ToString();
    }

    private static bool Escaped(char c) => char.IsControl(c) || c is '\u2028' or '\u2029';
}
