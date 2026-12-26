using System.Text.Json.Nodes;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Puts a pull request's diff into what one step may hand on (issue 6774): when not all of it fits, code goes in first, then tests, then golden files, and generated and lock files last.</summary>
public static class PrDiff
{
    /// <summary>The characters, as stored JSON, that a step's whole output may use; the engine cuts an output at 64 KB.</summary>
    public const int OutputRoom = 62_000;

    /// <summary>The length of a text as the store writes it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The characters, escapes and quotes counted.</returns>
    public static int Stored(string text) => JsonValue.Create(text).ToJsonString().Length;

    /// <summary>Fills <paramref name="room"/> with whole files' diffs.</summary>
    /// <param name="files">The changed files, in git's order.</param>
    /// <param name="room">The stored characters the diff may use.</param>
    /// <returns>The diff that fits, the files it leaves out (the binary ones too), and the stored size of the whole text diff.</returns>
    public static (string Diff, IReadOnlyList<string> Unread, int Size) Fit(IReadOnlyList<PrFile> files, int room)
    {
        ArgumentNullException.ThrowIfNull(files);
        var diff = new System.Text.StringBuilder();
        var unread = new List<string>();
        var size = 0;
        var left = room;
        foreach (var file in files.OrderBy(static f => Weight(f.Path)))
        {
            var cost = file.Binary || file.Diff.Length == 0 ? 0 : Stored(file.Diff);
            size += cost;
            if (cost > 0 && cost <= left)
            {
                _ = diff.Append(file.Diff).Append('\n');
                left -= cost;
            }
            else
            {
                unread.Add(file.Path);
            }
        }

        return (diff.ToString(), unread, size);
    }

    // 0 code, 1 tests, 2 golden files and fixtures, 3 generated and lock files
    private static int Weight(string path)
    {
        var parts = path.Split('/');
        var name = parts[^1];
        if (IsGenerated(name))
        {
            return 3;
        }

        if (parts.Any(static p => p.Equals("golden", StringComparison.OrdinalIgnoreCase) || p.Equals("goldens", StringComparison.OrdinalIgnoreCase) || p.Equals("fixtures", StringComparison.OrdinalIgnoreCase) || p.Equals("__snapshots__", StringComparison.Ordinal)))
        {
            return 2;
        }

        return IsTest(parts, name) ? 1 : 0;
    }

    private static bool IsGenerated(string name) =>
        name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".lock.json", StringComparison.OrdinalIgnoreCase) || name.Equals("package-lock.json", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".g.cs", StringComparison.Ordinal) || name.EndsWith(".Designer.cs", StringComparison.Ordinal) || name.EndsWith(".min.js", StringComparison.Ordinal);

    private static bool IsTest(string[] parts, string name) =>
        parts.Any(static p => p.Equals("tests", StringComparison.OrdinalIgnoreCase) || p.Equals("test", StringComparison.OrdinalIgnoreCase))
        || name.EndsWith("Tests.cs", StringComparison.Ordinal) || name.Contains(".test.", StringComparison.Ordinal) || name.Contains(".spec.", StringComparison.Ordinal);
}
