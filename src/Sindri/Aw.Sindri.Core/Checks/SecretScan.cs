using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Checks;

/// <summary>
/// The staged secret scan (SND-SCRUB-002): a line the scrubber would change holds a secret. A hit names the file and line, never the match. A file counts as binary when git
/// calls it binary and one of its added lines holds a NUL byte; its lines go through the fixed-prefix rules only, so byte noise that reads like a URL with a password doesn't refuse a font or an image. Neither
/// sign is enough alone: a plain-text file marked 'binary' in .gitattributes has no NUL, and a text file with a stray NUL after git's first 8000 bytes is text to git. Both get every rule.
/// A private key in its file shape (a BEGIN line, base64 lines, an END line) matches no rule line by line, so the added lines from a BEGIN line on are also
/// read as one text, for the private-key rule only; the hit is at the BEGIN line (issue 5283).
/// A name whose value is on the next added line matches no rule line by line either, so a line that ends in ':' or '='
/// is also read with the next one, for the secret-assignment rule only; the hit is at the name (issue 5375).
/// </summary>
public static partial class SecretScan
{
    private const string AssignmentRule = "secret-assignment";

    private const string PrivateKeyRule = "private-key";

    // Every match of the private-key rule starts here, and none reaches into the next one.
    private const string KeyBegin = "-----BEGIN ";

    /// <summary>The findings for the lines that hold a secret.</summary>
    /// <param name="rule">The rule id to report (SND-SCRUB-002).</param>
    /// <param name="lines">The lines the branch added.</param>
    /// <param name="finder">Recognises secrets (Aw.Redaction's patterns) and names the rule and value of each hit.</param>
    /// <returns>One finding per line with a secret; a key over several lines is one finding, at its BEGIN line, and a value below its name is one, at the name.</returns>
    public static IReadOnlyList<RuleFinding> Findings(string rule, IReadOnlyList<AddedLine> lines, ISecretFinder finder)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(finder);
        var binary = lines.Where(static l => l.InBinaryFile && l.Text.Contains('\0', StringComparison.Ordinal)).Select(static l => l.Path).ToHashSet(StringComparer.Ordinal);
        return [.. lines
            .Where((l, at) => HoldsSecret(finder, l.Text, binary.Contains(l.Path)) || StartsPrivateKey(finder, lines, at) || (!binary.Contains(l.Path) && NamesTheNextLine(finder, lines, at)))
            .Select(l => new RuleFinding(rule, string.Create(CultureInfo.InvariantCulture, $"a secret on an added line of {l.Path}:{l.Line} (remove it and rotate it; nothing is pushed)"), l.Path, l.Line))];
    }

    // A line is clean unless some hit could be a credential: only a secret-assignment to a *SECRET key whose value is shaped like a resource name is a pointer (#2644). A blocked scan fails closed.
    private static bool HoldsSecret(ISecretFinder finder, string text, bool binary)
    {
        var hits = binary ? finder.FindFixedPrefix(text, out var complete) : finder.Find(text, out complete);
        return !complete || hits.Any(static h => !IsPointer(h));
    }

    private static bool IsAssignment(SecretHit hit) => string.Equals(hit.Rule, AssignmentRule, StringComparison.Ordinal);

    private static bool IsPointer(SecretHit hit) => IsAssignment(hit) && ResourceName.KeyNamesASecret(hit.Key) && ResourceName.Looks(hit.Value);

    // True when the line is a BEGIN line and the added lines right after it in the file complete a private key. The text stops before the next BEGIN line, so no line is joined twice and the scan stays linear
    // in the size of the diff. A blocked scan fails closed.
    private static bool StartsPrivateKey(ISecretFinder finder, IReadOnlyList<AddedLine> lines, int at)
    {
        if (!HasKeyBegin(lines[at]))
        {
            return false;
        }

        var text = new StringBuilder(lines[at].Text);
        var next = at + 1;
        while (next < lines.Count && IsNextLine(lines[next - 1], lines[next]) && !HasKeyBegin(lines[next]))
        {
            _ = text.Append('\n').Append(lines[next].Text);
            next++;
        }

        if (next == at + 1)
        {
            return false;   // nothing to join: the line was scanned alone
        }

        var hits = finder.FindFixedPrefix(text.ToString(), out var complete);
        return !complete || hits.Any(static h => string.Equals(h.Rule, PrivateKeyRule, StringComparison.Ordinal));
    }

    // True when the line ends in a secret's name and the added line right after it in the file holds the value. A next line that is a setting of its own (an empty API_KEY= above PORT=...) is no value, and one
    // that holds a secret by itself has its own finding. A blocked scan fails closed.
    private static bool NamesTheNextLine(ISecretFinder finder, IReadOnlyList<AddedLine> lines, int at)
    {
        if (at + 1 == lines.Count || !EndsInSeparator(lines[at]) || !IsNextLine(lines[at], lines[at + 1]))
        {
            return false;
        }

        var next = lines[at + 1].Text;
        var hits = finder.Find(string.Concat(lines[at].Text, "\n", next), out var complete);
        return !complete || (hits.Any(static h => IsAssignment(h) && !IsPointer(h)) && !Setting.IsMatch(next) && !HoldsSecret(finder, next, binary: false));
    }

    private static bool EndsInSeparator(AddedLine line) => line.Text.AsSpan().TrimEnd() is [.., ':' or '='];

    // 'name = value', 'name: value', 'name:' or an empty 'UPPER_NAME='. The '=' padding that ends a base64 value is none of them.
    [GeneratedRegex("^\\s*(?:[A-Za-z0-9_.-]+\\s*(?:=\\s*[^=\\s#]|:(?:\\s|$))|[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+\\s*=)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Setting { get; }

    private static bool HasKeyBegin(AddedLine line) => line.Text.Contains(KeyBegin, StringComparison.Ordinal);

    private static bool IsNextLine(AddedLine line, AddedLine next) => next.Line == line.Line + 1 && string.Equals(next.Path, line.Path, StringComparison.Ordinal);
}
