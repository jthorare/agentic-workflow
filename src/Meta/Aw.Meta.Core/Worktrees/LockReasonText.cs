using System.Globalization;
using System.Text;

namespace Aw.Meta.Core.Worktrees;

/// <summary>
/// How a worktree lock's reason is printed. worktree-keep refuses a line break and any control character in a reason, but a lock set by
/// hand with "git worktree lock --reason" can hold both, and the decoded text would reach the terminal and the running log as it is.
/// </summary>
public static class LockReasonText
{
    /// <summary>The reason on one line with no control character: a line break becomes one space, a tab "\t", any other control character "\xNN".</summary>
    /// <param name="reason">The reason as git stores it.</param>
    /// <returns>The text to print.</returns>
    public static string OneLine(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        var joined = string.Join(' ', reason.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (!joined.Any(char.IsControl))
        {
            return joined;
        }

        var text = new StringBuilder(joined.Length + 8);
        foreach (var c in joined)
        {
            _ = c == '\t' ? text.Append(@"\t")
                : char.IsControl(c) ? text.Append(CultureInfo.InvariantCulture, $@"\x{(int)c:X2}")
                : text.Append(c);
        }

        return text.ToString();
    }
}
