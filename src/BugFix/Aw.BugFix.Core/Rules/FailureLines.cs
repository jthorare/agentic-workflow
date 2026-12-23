using System.Text.RegularExpressions;

namespace Aw.BugFix.Core.Rules;

/// <summary>What a failing run's log says about the failure: the lines judge is shown, and what recover compares.</summary>
public static partial class FailureLines
{
    private static readonly string[] _words = ["fail", "error", "exception", "assert", "expected", "not ok", "panic", "cannot", "not found"];

    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Colour { get; }

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:?\d{2})?|\b\d{1,2}:\d{2}:\d{2}(?:\.\d+)?\b|\b\d+(?:\.\d+)?(?:\s?(?:ms|µs|ns|milliseconds?|seconds?|secs?|minutes?|mins?)|s|m|(?<=\.\d+)\s?s)\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Time { get; }

    /// <summary>The lines of <paramref name="log"/> that name a failure.</summary>
    /// <param name="log">The run's log.</param>
    /// <returns>The lines, in order; empty when none does.</returns>
    public static IReadOnlyList<string> Of(string log) =>
        [.. log.Split('\n').Where(static l => _words.Any(w => l.Contains(w, StringComparison.OrdinalIgnoreCase))).Select(static l => l.TrimEnd('\r'))];

    /// <summary>
    /// Whether two failing runs failed the same way: every line of their logs, with each run's checkout path and timings
    /// blanked, is the same, in any order (parallel tests don't keep one). Not only the failure lines: a missing tool can
    /// print a line none of the words match, beside the same failure line.
    /// </summary>
    /// <param name="before">The first run's log.</param>
    /// <param name="beforeCheckout">The checkout the first run executed in.</param>
    /// <param name="after">The second run's log.</param>
    /// <param name="afterCheckout">The checkout the second run executed in.</param>
    /// <returns>True when they match.</returns>
    public static bool Same(string before, string beforeCheckout, string after, string afterCheckout) =>
        Comparable(before, beforeCheckout).SequenceEqual(Comparable(after, afterCheckout), StringComparer.Ordinal);

    private static IEnumerable<string> Comparable(string log, string checkout) =>
        log.Split('\n')
            .Select(line => Normalized(line, checkout))
            .Where(static l => l.Length > 0)
            .Order(StringComparer.Ordinal);

    // macOS names one directory /var/... and /private/var/...: both forms go, the longer first.
    private static string Normalized(string line, string checkout)
    {
        var bare = checkout.StartsWith("/private/", StringComparison.Ordinal) ? checkout["/private".Length..] : checkout;
        if (bare.Length > 1)
        {
            line = line.Replace("/private" + bare, "<checkout>", StringComparison.Ordinal).Replace(bare, "<checkout>", StringComparison.Ordinal);
        }

        return Time.Replace(Colour.Replace(line, string.Empty), "<time>").Trim();
    }
}
