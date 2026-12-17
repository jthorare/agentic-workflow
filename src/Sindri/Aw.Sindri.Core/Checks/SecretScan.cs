using System.Globalization;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Checks;

/// <summary>
/// The secret scan of staged lines (SND-SCRUB-002) and of pushed commits (SND-SCRUB-007): a line the scrubber would change holds a secret. A hit names the file and line, never the match. A file counts as binary when git
/// calls it binary and one of its added lines holds a NUL byte; its lines go through the fixed-prefix rules only, so byte noise that reads like a URL with a password doesn't refuse a font or an image. Neither
/// sign is enough alone: a plain-text file marked 'binary' in .gitattributes has no NUL, and a text file with a stray NUL after git's first 8000 bytes is text to git. Both get every rule.
/// </summary>
public static class SecretScan
{
    /// <summary>The findings for the lines that hold a secret.</summary>
    /// <param name="rule">The rule id to report (SND-SCRUB-002 or SND-SCRUB-007).</param>
    /// <param name="lines">The lines the branch added.</param>
    /// <param name="finder">Recognises secrets (Aw.Redaction's patterns) and names the rule and value of each hit.</param>
    /// <returns>One finding per line with a secret.</returns>
    public static IReadOnlyList<RuleFinding> Findings(string rule, IReadOnlyList<AddedLine> lines, ISecretFinder finder)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(finder);
        var binary = lines.Where(static l => l.InBinaryFile && l.Text.Contains('\0', StringComparison.Ordinal)).Select(static l => l.Path).ToHashSet(StringComparer.Ordinal);
        return [.. lines
            .Where(l => HoldsSecret(finder, l.Text, binary.Contains(l.Path)))
            .Select(l => new RuleFinding(rule, string.Create(CultureInfo.InvariantCulture, $"a secret on an added line of {l.Path}:{l.Line} (remove it and rotate it; nothing is pushed)"), l.Path, l.Line))];
    }

    // A line is clean unless some hit could be a credential: only a secret-assignment to a *SECRET key whose value is shaped like a resource name is a pointer (#2644). A blocked scan fails closed.
    private static bool HoldsSecret(ISecretFinder finder, string text, bool binary)
    {
        var hits = binary ? finder.FindFixedPrefix(text, out var complete) : finder.Find(text, out complete);
        return !complete || hits.Any(static h => !(string.Equals(h.Rule, "secret-assignment", StringComparison.Ordinal) && ResourceName.KeyNamesASecret(h.Key) && ResourceName.Looks(h.Value)));
    }
}
