using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Health;

/// <summary>
/// The pure half of a Tier-2 self-heal draft (Boards spec PR 9 item 3, REQ-13): which failures are expected refusals and get
/// no draft, the file name (a hash of the scrubbed text, so one failure gives one file) and the draft's text.
/// </summary>
public static partial class SelfHealDraft
{
    /// <summary>The policy refusals Sindri gives on purpose. A failure that names one is not a fault, so it gets no draft.</summary>
    public static IReadOnlyList<string> ExpectedRefusals { get; } =
    [
        "SND-AUTH-002", "SND-BOARD-003", "SND-SETUP-009", "SND-WT-004", "SND-QUOTA-001",
        "SND-REMOTE-001", "SND-REMOTE-002", "SND-REMOTE-003", "SND-REMOTE-004", "SND-REMOTE-024",
    ];

    /// <summary>The first expected refusal code the failure names, or null when it names none.</summary>
    /// <param name="failure">The failure text.</param>
    /// <returns>The code, or null.</returns>
    public static string? ExpectedRefusal(string failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return Codes.Matches(failure).Select(static m => m.Value).FirstOrDefault(static c => ExpectedRefusals.Contains(c, StringComparer.Ordinal));
    }

    /// <summary>The draft's file name: the SHA-256 of the scrubbed text (line ends and trailing blanks evened out), then '.md'.</summary>
    /// <param name="scrubbed">The scrubbed failure text.</param>
    /// <returns>The file name.</returns>
    public static string Name(string scrubbed) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Normal(scrubbed)))) + ".md";

    /// <summary>Whether a file in the drafts folder is a draft: <see cref="Name"/>'s shape, 64 lower-case hex digits then '.md'. A half-written '.tmp-' file and anything a person put there are not.</summary>
    /// <param name="fileName">The file's name, without its folder.</param>
    /// <returns>True for a draft.</returns>
    public static bool IsName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return DraftName.IsMatch(fileName);
    }

    /// <summary>The draft's Markdown: a title, a line saying it was never posted, then the scrubbed failure in a fence it can't close.</summary>
    /// <param name="scrubbed">The scrubbed failure text.</param>
    /// <returns>The draft's text.</returns>
    public static string Body(string scrubbed)
    {
        var text = Normal(scrubbed);
        var fence = new string('`', Math.Max(3, LongestTickRun(text) + 1));
        return string.Join('\n',
            "# Sindri self-heal could not fix this",
            string.Empty,
            "Local draft only: nothing posted it. Read it, then file it by hand if it is a real bug.",
            "Secrets were scrubbed with Aw.Redaction before this file was written.",
            string.Empty,
            fence,
            text,
            fence,
            string.Empty);
    }

    private static string Normal(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(static l => l.TrimEnd());
        return string.Join('\n', lines).Trim('\n');
    }

    private static int LongestTickRun(string text)
    {
        int longest = 0, run = 0;
        foreach (var c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }

    [GeneratedRegex("\\bSND-[A-Z]+-[0-9]{3}\\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Codes { get; }

    [GeneratedRegex("\\A[0-9a-f]{64}\\.md\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DraftName { get; }
}
