using System.Globalization;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>
/// Reads the added lines out of a zero-context unified diff made with <see cref="GitArgs"/>. A '--- ' or '+++ ' line is a file header only between a 'diff --git' line and that file's first '@@'; inside a hunk the
/// old and new line counts of '@@ -a,b +c,d @@' say how many '-', '+' and ' ' lines are content, whatever text follows the first character (issue 5126). An added line it can't place in a file fails the
/// parse, so a header shape it doesn't know never becomes a scan that passes (issue 5190). So does a hunk that ends before every added line its header counts has come, an added line outside every hunk, and a
/// hunk header whose numbers it can't read: no added line is dropped while the parse succeeds.
/// </summary>
internal static class DiffAddedLines
{
    // What an error names in place of a file header when the diff gave none.
    private const string NoHeader = "no '+++' line";

    /// <summary>
    /// The git arguments every Sindri reader of this parser runs, followed by the caller's own (issue 5123): the prefixes are pinned so 'diff.noprefix' or 'diff.mnemonicPrefix' can't change the headers, and no
    /// textconv or external driver rewrites the content the scan sees. '--text' gives the lines of a file git calls binary (a NUL byte, or the 'binary' or '-diff' attribute) and '--no-relative' keeps
    /// 'diff.relative' from cutting the diff to the caller's subfolder and its paths to that folder (issue 5190). '--inter-hunk-context=0' keeps 'diff.interHunkContext' from fusing two hunks around the lines
    /// between them, and 'diff.suppressBlankEmpty=false' keeps a blank context line one space long: with both keys set a hunk held an empty line the parser read as the hunk's end.
    /// </summary>
    internal static string[] GitArgs(params ReadOnlySpan<string> tail) =>
        [
            "-c", "core.quotepath=false", "-c", "diff.suppressBlankEmpty=false", "diff", "--no-color", "--unified=0", "--inter-hunk-context=0", "--no-renames", "--no-ext-diff", "--no-textconv", "--text",
            "--no-relative", "--src-prefix=a/", "--dst-prefix=b/", .. tail,
        ];

    /// <summary>The git arguments that list what git itself calls binary, for <see cref="BinaryPaths"/>: the pins of <see cref="GitArgs"/> that pick the files and paths, and no '--text', which would make every file text.</summary>
    internal static string[] BinaryArgs(params ReadOnlySpan<string> tail) =>
        ["diff", "--numstat", "-z", "--no-color", "--no-renames", "--no-ext-diff", "--no-textconv", "--no-relative", .. tail];

    /// <summary>
    /// The paths git calls binary in the output of <see cref="BinaryArgs"/>: '-' for both counts, then the raw path. Anything else is left out, so its file gets every rule. So is a path that isn't UTF-8: two
    /// such names can read as the same text here.
    /// </summary>
    internal static HashSet<string> BinaryPaths(string numstat)
    {
        ArgumentNullException.ThrowIfNull(numstat);
        const string Binary = "-\t-\t";
        return numstat.Split('\0').Where(static r => r.StartsWith(Binary, StringComparison.Ordinal) && !r.Contains('\uFFFD', StringComparison.Ordinal)).Select(static r => r[Binary.Length..])
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The added lines of <paramref name="diff"/>, or <paramref name="unplaced"/> when the parser can't account for one: an added line with no file header it can read, a hunk that ends with added lines still
    /// to come, an added line outside every hunk, or a hunk header whose numbers don't parse. The error names the diff line and the file header, never content.
    /// </summary>
    internal static Result<IReadOnlyList<(string Path, int Line, string Text)>> Parse(string diff, ErrorDefinition unplaced)
    {
        ArgumentNullException.ThrowIfNull(diff);
        ArgumentNullException.ThrowIfNull(unplaced);
        var reader = new Reader();
        var number = 0;
        foreach (var raw in diff.Split('\n'))
        {
            number++;
            var text = raw.TrimEnd('\r');
            if (!reader.Content(text))
            {
                reader.Structure(text);
            }

            if (reader.Fault is { } fault)
            {
                return unplaced.With(string.Create(CultureInfo.InvariantCulture, $"diff line {number} {fault}"));
            }
        }

        return reader.Owed > 0
            ? unplaced.With(string.Create(CultureInfo.InvariantCulture, $"the diff ends inside a hunk with {reader.Owed} added line(s) still to come ({reader.Header ?? NoHeader})"))
            : reader.Added;
    }

    private sealed class Reader
    {
        private string? _path;
        private bool _inHeader;
        private int _line;
        private int _oldLeft;

        internal List<(string Path, int Line, string Text)> Added { get; } = [];

        // What went wrong on the line just read, worded to follow 'diff line N'; null while every added line is accounted for. It never holds content.
        internal string? Fault { get; private set; }

        // The added lines the current hunk's header counts and that have not come yet.
        internal int Owed { get; private set; }

        // The current file's '+++' line, or null before one.
        internal string? Header { get; private set; }

        // A line inside a hunk while its counts last: true when it was content (or '\ No newline at end of file', which counts on neither side).
        internal bool Content(string text)
        {
            if (_oldLeft == 0 && Owed == 0)
            {
                return false;
            }

            switch (Kind(text))
            {
                case '+' when Owed > 0:
                    AddLine(text);
                    return true;
                case '-' when _oldLeft > 0:
                    _oldLeft--;
                    return true;
                case ' ' when _oldLeft > 0 && Owed > 0:
                    _oldLeft--;
                    Owed--;
                    _line++;
                    return true;
                case '\\':
                    return true;
                default:
                    EndHunk();
                    return false;
            }
        }

        // The line's first character, or NUL for an empty line.
        private static char Kind(string text) => text.Length == 0 ? '\0' : text[0];

        // A line the counts don't allow (an empty line, a header, a context line with one side used up): the hunk is over. Added lines it still owed would be dropped, so that fails the parse.
        private void EndHunk()
        {
            if (Owed > 0)
            {
                Fault = string.Create(CultureInfo.InvariantCulture, $"ends a hunk with {Owed} added line(s) still to come ({Header ?? NoHeader})");
            }

            _oldLeft = Owed = 0;
        }

        private void AddLine(string text)
        {
            Owed--;
            if (_path is null)
            {
                Fault = $"adds a line with no file: the file header before it is missing or has a shape the parser doesn't read ({Header ?? NoHeader})";
            }
            else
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
                Header = null;
                _inHeader = true;
            }
            else if (_inHeader && text.StartsWith("+++ ", StringComparison.Ordinal))
            {
                Header = text;
                _path = NewPath(text[4..]);   // null for '+++ /dev/null', a deleted file, which has no added line
            }
            else if (text.StartsWith("@@ ", StringComparison.Ordinal))
            {
                StartHunk(text);
            }
            else if (text.StartsWith('+'))
            {
                // No header line but '+++ ' starts with '+', so this is an added line no hunk counts.
                Fault = $"is an added line outside every hunk ({Header ?? NoHeader})";
            }
        }

        // A count read as 0 would drop the hunk's lines, so a header that doesn't parse fails. The fault leaves the header out: git prints a line of the file after the second '@@'.
        private void StartHunk(string text)
        {
            _inHeader = false;
            if (Hunk(text) is { } hunk)
            {
                (_oldLeft, _line, Owed) = hunk;
            }
            else
            {
                Fault = $"is a hunk header whose line numbers the parser can't read ({Header ?? NoHeader})";
            }
        }
    }

    // The path of a '+++ ' header: 'b/<path>', or git's C-quoted '"b/<path>"' for a name with '"', '\\', a tab or a newline. Null for any other shape.
    private static string? NewPath(string name)
    {
        if (name.StartsWith('"'))
        {
            var unquoted = Unquote(name);
            return unquoted is not null && unquoted.StartsWith("b/", StringComparison.Ordinal) ? unquoted[2..] : null;
        }

        return name.StartsWith("b/", StringComparison.Ordinal) ? name[2..].TrimEnd('\t') : null;
    }

    // Git's C quoting (quote.c): '\"', '\\', '\a \b \f \n \r \t \v', and '\NNN' octal bytes; the bytes are UTF-8. Null when the quotes don't close or an escape is unknown.
    private static string? Unquote(string quoted)
    {
        var raw = Encoding.UTF8.GetBytes(quoted);   // every escape is ASCII, so walking the UTF-8 bytes keeps a raw non-ASCII name whole
        var bytes = new List<byte>(raw.Length);
        for (var i = 1; i < raw.Length; i++)
        {
            switch (raw[i])
            {
                case (byte)'"':
                    return Encoding.UTF8.GetString([.. bytes]);
                case (byte)'\\':
                    if (Escape(raw, ref i) is not { } escaped)
                    {
                        return null;
                    }

                    bytes.Add(escaped);
                    break;
                default:
                    bytes.Add(raw[i]);
                    break;
            }
        }

        return null;
    }

    // The byte of the escape whose backslash is at raw[i], moving i to its last character; null for an unknown or cut-off escape.
    private static byte? Escape(byte[] raw, ref int i)
    {
        if (i + 3 < raw.Length && IsOctal(raw[i + 1]) && IsOctal(raw[i + 2]) && IsOctal(raw[i + 3]))
        {
            i += 3;
            return (byte)(((raw[i - 2] - '0') << 6) | ((raw[i - 1] - '0') << 3) | (raw[i] - '0'));
        }

        if (i + 1 >= raw.Length)
        {
            return null;
        }

        i++;
        return Escaped(raw[i]);
    }

    private static byte? Escaped(byte escape) => escape switch
    {
        (byte)'"' => (byte)'"',
        (byte)'\\' => (byte)'\\',
        (byte)'a' => 0x07,
        (byte)'b' => 0x08,
        (byte)'f' => 0x0C,
        (byte)'n' => 0x0A,
        (byte)'r' => 0x0D,
        (byte)'t' => 0x09,
        (byte)'v' => 0x0B,
        _ => null,
    };

    private static bool IsOctal(byte c) => c is >= (byte)'0' and <= (byte)'7';

    // '@@ -a[,b] +c[,d] @@': a missing count is 1, and 0 is allowed. Null when a side is missing or a number doesn't parse.
    private static (int OldCount, int NewStart, int NewCount)? Hunk(string hunk)
    {
        var end = hunk.IndexOf(" @@", 3, StringComparison.Ordinal);
        var ranges = (end < 0 ? hunk[3..] : hunk[3..end]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var old = Range(ranges.FirstOrDefault(static r => r.StartsWith('-')));
        var @new = Range(ranges.FirstOrDefault(static r => r.StartsWith('+')));
        return old is { } o && @new is { } n ? (o.Count, n.Start, n.Count) : null;
    }

    private static (int Start, int Count)? Range(string? range)
    {
        if (range is null)
        {
            return null;
        }

        var parts = range[1..].Split(',', 2);
        var start = Number(parts[0]);
        var count = parts.Length == 1 ? 1 : Number(parts[1]);
        return start is { } s && count is { } c ? (s, c) : null;
    }

    private static int? Number(string digits) => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}
