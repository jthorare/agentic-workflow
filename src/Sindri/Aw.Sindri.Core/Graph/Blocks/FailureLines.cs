using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Picks from a check's log the few lines that explain its failure: each line that names one with the lines around it, else the last lines.</summary>
internal static partial class FailureLines
{
    private const int Before = 2;
    private const int After = 4;
    private const int MaxLines = 30;
    private const int TailLines = 15;
    private const int MaxLineCharacters = 300;
    private const int MaxCharacters = 3000;

    /// <summary>Reads a log. Colour codes and the timestamp GitHub puts before a line are dropped.</summary>
    /// <param name="log">The log, or its tail. Untrusted text.</param>
    /// <returns>The lines, and whether anything of the log was left out.</returns>
    internal static (string Lines, bool Cut) Pick(string log)
    {
        var all = Noise.Replace(log, string.Empty).ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        var wanted = new SortedSet<int>();
        for (var i = 0; i < all.Length; i++)
        {
            if (Failure.IsMatch(all[i]))
            {
                wanted.UnionWith(Enumerable.Range(Math.Max(0, i - Before), Math.Min(all.Length, i + After + 1) - Math.Max(0, i - Before)));
            }
        }

        // why: the last lines that matched: a run that fails says why near its end, and earlier matches are often retries or warnings
        string[] picked = wanted.Count > 0 ? [.. wanted.TakeLast(MaxLines).Select(i => all[i])] : [.. all.TakeLast(TailLines)];
        var cut = picked.Length < all.Length || picked.Any(static line => line.Length > MaxLineCharacters);
        var text = string.Join('\n', picked.Select(static line => line.Length > MaxLineCharacters ? line[..MaxLineCharacters] + "..." : line));
        return text.Length > MaxCharacters ? (text[^MaxCharacters..], true) : (text, cut);
    }

    [GeneratedRegex(@"\x1b\[[0-9;?]*[ -/]*[@-~]|(?m:^\d{4}-\d\d-\d\dT[\d:.]+Z )", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Noise { get; }

    [GeneratedRegex(@"##\[error\]|\berror\b|\bfail(ed|s|ure)?\b|^not ok\b|\bexception\b|\bassert|\bexpected\b|^Traceback|\bpanic\b|\btimed out\b", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Failure { get; }
}
