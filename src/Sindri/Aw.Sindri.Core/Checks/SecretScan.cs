using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Checks;

/// <summary>
/// The secret scan of staged lines (SND-SCRUB-002) and of pushed commits (SND-SCRUB-007): a line the scrubber would change holds a secret. A hit names the file and line, never the match. A file counts as binary when git
/// calls it binary and one of its added lines holds a NUL byte; its lines go through the fixed-prefix rules only, so byte noise that reads like a URL with a password doesn't refuse a font or an image. Neither
/// sign is enough alone: a plain-text file marked 'binary' in .gitattributes has no NUL, and a text file with a stray NUL after git's first 8000 bytes is text to git. Both get every rule.
/// A private key in its file shape (a BEGIN line, base64 lines, an END line) matches no rule line by line, so the added lines from a BEGIN line on are also
/// read as one text, for the private-key rule only; the hit is at the BEGIN line (issue 5283).
/// </summary>
public static class SecretScan
{
    private const string PrivateKeyRule = "private-key";

    // Every match of the private-key rule starts here, and none reaches into the next one.
    private const string KeyBegin = "-----BEGIN ";

    /// <summary>The findings for the lines that hold a secret.</summary>
    /// <param name="rule">The rule id to report (SND-SCRUB-002 or SND-SCRUB-007).</param>
    /// <param name="lines">The lines the branch added.</param>
    /// <param name="finder">Recognises secrets (Aw.Redaction's patterns) and names the rule and value of each hit.</param>
    /// <returns>One finding per line with a secret; a key over several lines is one finding, at its BEGIN line.</returns>
    public static IReadOnlyList<RuleFinding> Findings(string rule, IReadOnlyList<AddedLine> lines, ISecretFinder finder)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(finder);
        var binary = lines.Where(static l => l.InBinaryFile && l.Text.Contains('\0', StringComparison.Ordinal)).Select(static l => l.Path).ToHashSet(StringComparer.Ordinal);
        return [.. lines
            .Where((l, at) => HoldsSecret(finder, l.Text, binary.Contains(l.Path)) || StartsPrivateKey(finder, lines, at))
            .Select(l => new RuleFinding(rule, string.Create(CultureInfo.InvariantCulture, $"a secret on an added line of {l.Path}:{l.Line} (remove it and rotate it; nothing is pushed)"), l.Path, l.Line))];
    }

    // A line is clean unless some hit could be a credential: only a secret-assignment to a *SECRET key whose value is shaped like a resource name is a pointer (#2644). A blocked scan fails closed.
    private static bool HoldsSecret(ISecretFinder finder, string text, bool binary)
    {
        var hits = binary ? finder.FindFixedPrefix(text, out var complete) : finder.Find(text, out complete);
        return !complete || hits.Any(static h => !(string.Equals(h.Rule, "secret-assignment", StringComparison.Ordinal) && ResourceName.KeyNamesASecret(h.Key) && ResourceName.Looks(h.Value)));
    }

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

    private static bool HasKeyBegin(AddedLine line) => line.Text.Contains(KeyBegin, StringComparison.Ordinal);

    private static bool IsNextLine(AddedLine line, AddedLine next) => next.Line == line.Line + 1 && string.Equals(next.Path, line.Path, StringComparison.Ordinal);
}
