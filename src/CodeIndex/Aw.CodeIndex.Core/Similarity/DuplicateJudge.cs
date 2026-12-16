using System.Globalization;
using System.Text;
using Aw.CodeIndex.Core.Facade;

namespace Aw.CodeIndex.Core.Similarity;

/// <summary>
/// The duplicate check's decisions (issue 4928). The shape hash and the MinHash blank every identifier, so two methods that call
/// different things can share a shape; the names a symbol calls or reads as members ('x.Name', 'Name(') tell them apart. A match whose
/// called names overlap under <see cref="OverlapFloor"/> is no duplicate; the rest get a severity from the similarity, the overlap and the size.
/// </summary>
public static class DuplicateJudge
{
    /// <summary>The fewest shared called names (Jaccard) a match needs at all.</summary>
    public const double OverlapFloor = 0.25;

    private const int NonTrivialTokens = 50;

    // Words a C-like or scripting language writes before '(' that are not calls.
    private static readonly HashSet<string> _notCalls = new(StringComparer.Ordinal)
    {
        "if", "for", "foreach", "while", "switch", "catch", "using", "lock", "return", "typeof", "nameof", "sizeof", "default", "new",
        "await", "when", "fixed", "checked", "unchecked", "function", "def", "elif", "and", "or", "not", "in", "is", "throw", "yield",
    };

    /// <summary>The names a token list calls or reads as members: an identifier before '(' or after '.', but not the symbol's own name and not a keyword.</summary>
    /// <param name="tokens">The symbol's tokens from <see cref="CloneTokenizer"/>, identifiers as written.</param>
    /// <param name="ownName">The symbol's simple name.</param>
    /// <returns>The distinct names.</returns>
    public static IReadOnlySet<string> CalledNames(IReadOnlyList<string> tokens, string ownName)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var called = (i + 1 < tokens.Count && tokens[i + 1] == "(") || (i > 0 && tokens[i - 1] == ".");
            if (called && IsName(token) && !_notCalls.Contains(token) && !string.Equals(token, ownName, StringComparison.Ordinal))
            {
                _ = names.Add(token);
            }
        }

        return names;
    }

    /// <summary>The Jaccard overlap of two name sets; two empty sets (pure arithmetic) overlap fully.</summary>
    /// <param name="left">One set.</param>
    /// <param name="right">The other.</param>
    /// <returns>0 to 1.</returns>
    public static double Overlap(IReadOnlySet<string> left, IReadOnlySet<string> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Count == 0 && right.Count == 0)
        {
            return 1;
        }

        var shared = left.Count(right.Contains);
        return shared / (double)(left.Count + right.Count - shared);
    }

    /// <summary>The severity of a match, or null when it is no duplicate (the called names overlap under <see cref="OverlapFloor"/>).</summary>
    /// <param name="kind">Logic or test; a test is never blocking.</param>
    /// <param name="similarity">The structural similarity, 1 for the same shape.</param>
    /// <param name="overlap">The called-name overlap.</param>
    /// <param name="tokens">The new symbol's token count.</param>
    /// <returns>Blocking for a near-exact non-trivial logic repeat that calls the same things, issue for a close one, else suggestion.</returns>
    public static DuplicateSeverity? Severity(DuplicateKind kind, double similarity, double overlap, int tokens)
    {
        if (overlap < OverlapFloor)
        {
            return null;
        }

        var close = similarity >= 0.95 && overlap >= 0.6 && tokens >= NonTrivialTokens;
        if (close)
        {
            return kind == DuplicateKind.Logic ? DuplicateSeverity.Blocking : DuplicateSeverity.Issue;
        }

        return kind == DuplicateKind.Logic && similarity >= 0.9 && overlap >= 0.4 ? DuplicateSeverity.Issue : DuplicateSeverity.Suggestion;
    }

    /// <summary>The finding key 'dup-&lt;new&gt;-matches-&lt;existing&gt;' in kebab case, with '-2', '-3' when the answer already holds it.</summary>
    /// <param name="newName">The new symbol's simple name.</param>
    /// <param name="existingName">The existing symbol's simple name.</param>
    /// <param name="taken">The keys the answer already holds; the new key is added.</param>
    /// <returns>The key.</returns>
    public static string Slug(string newName, string existingName, ISet<string> taken)
    {
        ArgumentNullException.ThrowIfNull(taken);
        var key = $"dup-{Kebab(newName)}-matches-{Kebab(existingName)}";
        var unique = key;
        for (var n = 2; !taken.Add(unique); n++)
        {
            unique = key + "-" + n.ToString(CultureInfo.InvariantCulture);
        }

        return unique;
    }

    /// <summary>'ParseHTTPHeader2' becomes 'parse-http-header2'; anything but letters and digits becomes one '-'.</summary>
    /// <param name="name">A name.</param>
    /// <returns>The kebab-case form; 'symbol' when nothing is left.</returns>
    public static string Kebab(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var text = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (!char.IsAsciiLetterOrDigit(c))
            {
                Dash(text);
                continue;
            }

            if (char.IsAsciiLetterUpper(c) && i > 0 && WordStarts(name, i))
            {
                Dash(text);
            }

            _ = text.Append(char.ToLowerInvariant(c));
        }

        var kebab = text.ToString().Trim('-');
        return kebab.Length == 0 ? "symbol" : kebab;
    }

    // An upper-case letter starts a word after a lower-case letter or digit, or before a lower-case one that follows an upper-case run ('HTTPHeader').
    private static bool WordStarts(string name, int i)
        => char.IsAsciiLetterLower(name[i - 1]) || char.IsAsciiDigit(name[i - 1])
            || (char.IsAsciiLetterUpper(name[i - 1]) && i + 1 < name.Length && char.IsAsciiLetterLower(name[i + 1]));

    private static void Dash(StringBuilder text)
    {
        if (text.Length > 0 && text[^1] != '-')
        {
            _ = text.Append('-');
        }
    }

    private static bool IsName(string token) => token.Length > 0 && (char.IsLetter(token[0]) || token[0] == '_');
}
