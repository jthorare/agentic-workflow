using System.Globalization;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>
/// Reads the added lines out of a zero-context unified diff made with <see cref="GitArgs"/>. A '--- ' or '+++ ' line is a file header only between a 'diff --git' line and that file's first '@@'; inside a hunk the
/// old and new line counts of '@@ -a,b +c,d @@' say how many '-', '+' and ' ' lines are content, whatever text follows the first character (issue 5126).
/// </summary>
internal static class DiffAddedLines
{
    /// <summary>
    /// The git arguments every Sindri reader of this parser runs, followed by the caller's own (issue 5123): the prefixes are pinned so 'diff.noprefix' or 'diff.mnemonicPrefix' can't change the headers, and no
    /// textconv or external driver rewrites the content the scan sees.
    /// </summary>
    internal static string[] GitArgs(params ReadOnlySpan<string> tail) =>
        ["-c", "core.quotepath=false", "diff", "--no-color", "--unified=0", "--no-renames", "--no-ext-diff", "--no-textconv", "--src-prefix=a/", "--dst-prefix=b/", .. tail];

    internal static IReadOnlyList<(string Path, int Line, string Text)> Parse(string diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        var reader = new Reader();
        foreach (var raw in diff.Split('\n'))
        {
            var text = raw.TrimEnd('\r');
            if (!reader.Content(text))
            {
                reader.Structure(text);
            }
        }

        return reader.Added;
    }

    private sealed class Reader
    {
        private string? _path;
        private bool _inHeader;
        private int _line;
        private int _oldLeft;
        private int _newLeft;

        internal List<(string Path, int Line, string Text)> Added { get; } = [];

        // A line inside a hunk while its counts last: true when it was content (or '\ No newline at end of file', which counts on neither side).
        internal bool Content(string text)
        {
            if (_oldLeft == 0 && _newLeft == 0)
            {
                return false;
            }

            var kind = text.Length == 0 ? '\0' : text[0];
            switch (kind)
            {
                case '+' when _newLeft > 0:
                    AddLine(text);
                    return true;
                case '-' when _oldLeft > 0:
                    _oldLeft--;
                    return true;
                case ' ' when _oldLeft > 0 && _newLeft > 0:
                    _oldLeft--;
                    _newLeft--;
                    _line++;
                    return true;
                case '\\':
                    return true;
                default:
                    _oldLeft = _newLeft = 0;   // a line the counts don't allow: the hunk is over, read the line as structure
                    return false;
            }
        }

        private void AddLine(string text)
        {
            _newLeft--;
            if (_path is not null)
            {
                Added.Add((_path, _line, text[1..]));
            }

            _line++;
        }

        internal void Structure(string text)
        {
            if (text.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                _path = null;
                _inHeader = true;
            }
            else if (_inHeader && text.StartsWith("+++ ", StringComparison.Ordinal))
            {
                _path = text.StartsWith("+++ b/", StringComparison.Ordinal) ? text[6..].TrimEnd('\t') : null;   // '+++ /dev/null' is a deleted file
            }
            else if (text.StartsWith("@@ ", StringComparison.Ordinal))
            {
                _inHeader = false;
                (_oldLeft, _line, _newLeft) = Hunk(text);
            }
        }
    }

    // '@@ -a[,b] +c[,d] @@': a missing count is 1, and 0 is allowed.
    private static (int OldCount, int NewStart, int NewCount) Hunk(string hunk)
    {
        var end = hunk.IndexOf(" @@", 3, StringComparison.Ordinal);
        var ranges = (end < 0 ? hunk[3..] : hunk[3..end]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var old = ranges.FirstOrDefault(static r => r.StartsWith('-'));
        var @new = ranges.FirstOrDefault(static r => r.StartsWith('+'));
        var (_, oldCount) = Range(old);
        var (newStart, newCount) = Range(@new);
        return (oldCount, newStart, newCount);
    }

    private static (int Start, int Count) Range(string? range)
    {
        if (range is null)
        {
            return (0, 0);
        }

        var parts = range[1..].Split(',', 2);
        var start = int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 0;
        var count = parts.Length == 1 ? 1 : int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var c) ? c : 0;
        return (start, count);
    }
}
