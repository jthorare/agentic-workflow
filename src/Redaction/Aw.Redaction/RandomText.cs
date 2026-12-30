using System.Text.RegularExpressions;

namespace Aw.Redaction;

// A value that a program made and no person wrote: a session id, a signed token. It has letters and digits that take turns often, which
// names, paths, word lists and commit hashes of one case rarely do.
internal static partial class RandomText
{
    public static string TakeOut(string text) => Run.Replace(text, static m => Is(m.ValueSpan) ? ScrubResult.SecretFieldText : m.Value);

    // why: a commit hash and a UUID are what a fault report is about, and both are hex digits in one case
    private static bool Is(ReadOnlySpan<char> run) =>
        !EndsInUuid(run) && Turns(run) >= 6 && (run.ContainsAnyInRange('g', 'z') || run.ContainsAnyInRange('G', 'Z') || (run.ContainsAnyInRange('a', 'f') && run.ContainsAnyInRange('A', 'F')));

    private static bool EndsInUuid(ReadOnlySpan<char> run) =>
        run.Length >= 36 && (run.Length == 36 || run[^37] == '-') && Guid.TryParseExact(run[^36..], "D", out _);

    // how often a letter and a digit stand side by side; "release-2026-12-28" has none, so a slug with a date stays
    private static int Turns(ReadOnlySpan<char> run)
    {
        var turns = 0;
        for (var i = 1; i < run.Length; i++)
        {
            if (char.IsAsciiLetterOrDigit(run[i - 1]) && char.IsAsciiLetterOrDigit(run[i]) && char.IsAsciiDigit(run[i - 1]) != char.IsAsciiDigit(run[i]))
            {
                turns++;
            }
        }

        return turns;
    }

    [GeneratedRegex("(?<![A-Za-z0-9_+-])[A-Za-z0-9_+-]{24,}={0,2}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Run { get; }
}
