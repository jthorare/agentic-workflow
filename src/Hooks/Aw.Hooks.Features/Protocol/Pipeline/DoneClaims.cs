using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Protocol.Pipeline;

/// <summary>
/// Tells an assertion of completion from any other use of a claim word, for done-gate. Code fences and table rows are ignored, and so are markdown marks.
/// A question is no claim, but ends at its own '?'. A negation cancels a claim only when it stands before it in the same clause; bare commas don't split.
/// </summary>
internal static partial class DoneClaims
{
    private const string Blank = "[^\\p{L}']";
    private const string Word = "(done|complete|completed|finished|merged|shipped|ready for review)";

    private const string Pair = "(((is|are|was|were|all|everything|now)|(it's|it is))\\s+(now\\s+)?" + Word
        + "|(i|we)('ve|\\s+have)?\\s+(finished|completed|shipped|merged)"
        + "|(has|have)\\s+been\\s+(merged|shipped|completed|finished)"
        + "|(i|we)('m|\\s+am|'re|\\s+are)\\s+(all\\s+|now\\s+)?(done|finished))";

    private const string Terse = "\\p{L}+\\s+(complete|completed|finished|merged|shipped|ready for review)(\\s*,|[.!;:]?\\s*\\z)";

    internal static bool In(string text)
    {
        var fenced = false;
        foreach (var line in text.Split('\n'))
        {
            var start = line.TrimStart();
            if (start.StartsWith("```", StringComparison.Ordinal))
            {
                fenced = !fenced;
            }
            else if (!fenced && !start.StartsWith('|') && Sentences(line).Any(IsClaim))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] Sentences(string line)
    {
        // Backticks stay, so inline code is no claim.
        var plain = Decoration.Replace(line.ToLowerInvariant(), " ");
        plain = Leading.Replace(plain, "");
        return SentenceEnd.Replace(plain, "$0\n").Split('\n');
    }

    private static bool IsClaim(string sentence)
    {
        if (sentence.TrimEnd().EndsWith('?'))
        {
            return false;
        }

        return ClauseEnd.Split(" " + sentence + " ").Select(static (clause, i) => (Text: " " + clause + " ", First: i == 0)).Any(static c =>
            (c.First && Opening.IsMatch(c.Text)) || Claim.Matches(c.Text).Any(m => !Negation.IsMatch(c.Text[..(m.Index + m.Length)])));
    }

    [GeneratedRegex("[*_#]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Decoration { get; }

    [GeneratedRegex("^[^\\p{L}\\p{Nd}`]*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Leading { get; }

    [GeneratedRegex("[.!?;:]\\s*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex SentenceEnd { get; }

    [GeneratedRegex(",\\s+(?:and|but|so)\\s|\\s+[-\u2014]\\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex ClauseEnd { get; }

    [GeneratedRegex("^\\s*([-*+]|[0-9]+[.)])?\\s*(done|finished|shipped|merged|ready for review)" + Blank,
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 200)]
    private static partial Regex Opening { get; }

    [GeneratedRegex(Blank + "(" + Pair + Blank + "|" + Terse + ")",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 200)]
    private static partial Regex Claim { get; }

    [GeneratedRegex("[^\\p{L}](not|nothing|no|yet|never|none)[^\\p{L}]|n't",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 200)]
    private static partial Regex Negation { get; }
}
