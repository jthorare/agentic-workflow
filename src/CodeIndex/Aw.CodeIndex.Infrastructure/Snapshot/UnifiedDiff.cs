using System.Globalization;
using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Infrastructure.Snapshot;

/// <summary>Reads 'git diff --unified=0' output into changed files: each file's head path and the head lines its hunks add. A quoted path (one git had to escape) and a binary file are left out.</summary>
internal static class UnifiedDiff
{
    /// <summary>Parses the diff.</summary>
    /// <param name="diff">git's output.</param>
    /// <returns>The changed files in path order.</returns>
    internal static IReadOnlyList<ChangedFile> Parse(string diff)
    {
        var files = new List<ChangedFile>();
        string? path = null;
        var deleted = false;
        var added = new List<int>();
        foreach (var line in diff.Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                Flush(files, path, deleted, added);
                (path, deleted, added) = (null, false, []);
            }
            else if (line.StartsWith("--- a/", StringComparison.Ordinal))
            {
                path ??= line[6..];
            }
            else if (line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                deleted = string.Equals(line, "+++ /dev/null", StringComparison.Ordinal);
                path = line.StartsWith("+++ b/", StringComparison.Ordinal) ? line[6..] : path;
            }
            else if (line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                added.AddRange(Hunk(line));
            }
        }

        Flush(files, path, deleted, added);
        return [.. files.OrderBy(f => f.Path, StringComparer.Ordinal)];
    }

    private static void Flush(List<ChangedFile> files, string? path, bool deleted, List<int> added)
    {
        if (path is not null)
        {
            files.Add(new ChangedFile(path, deleted, deleted ? [] : added));
        }
    }

    /// <summary>The head lines one '@@ -a,b +c,d @@' header adds: c to c+d-1 (d defaults to 1; 0 adds none).</summary>
    private static IEnumerable<int> Hunk(string header)
    {
        var plus = header.IndexOf(" +", StringComparison.Ordinal);
        var end = plus < 0 ? -1 : header.IndexOf(' ', plus + 2);
        if (end < 0)
        {
            return [];
        }

        var range = header[(plus + 2)..end].Split(',');
        var start = int.Parse(range[0], NumberStyles.None, CultureInfo.InvariantCulture);
        var count = range.Length > 1 ? int.Parse(range[1], NumberStyles.None, CultureInfo.InvariantCulture) : 1;
        return Enumerable.Range(start, count);
    }
}
