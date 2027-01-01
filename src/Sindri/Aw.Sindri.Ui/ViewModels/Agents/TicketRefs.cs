using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>Reads the work a text names: a GitHub issue or pull request (URL, 'owner/name#N', '#N', 'GH-N') or a tracker key.</summary>
internal static partial class TicketRefs
{
    [GeneratedRegex(
        @"https://github\.com/(?<repo>[\w.-]+/[\w.-]+)/(?:issues|pull)/(?<number>[0-9]{1,9})(?!\w)"
        + @"|(?<![\w/.-])(?<repo>[\w.-]+/[\w.-]+)#(?<number>[0-9]{1,9})(?!\w)"
        + @"|(?<![\w/#&.-])(?:#|GH-)(?<number>[0-9]{1,9})(?!\w)"
        + @"|(?<![\w-])(?!GH-)(?<key>[A-Z][A-Z0-9]{1,9}-[0-9]{1,9})(?![\w-])",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex Reference { get; }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]{1,9}-[0-9]{1,9}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Key { get; }

    /// <summary>True when the whole text is one tracker key, in any case.</summary>
    /// <param name="text">The text.</param>
    /// <returns>True for a key.</returns>
    internal static bool IsKey(string text) => Key.IsMatch(text);

    /// <summary>The references in <paramref name="text"/>, each once, in order.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The references.</returns>
    internal static IReadOnlyList<TicketRef> Find(string text) =>
        [.. Reference.Matches(text).Select(Read).Distinct()];

    private static TicketRef Read(Match match) => match.Groups["key"].Success
        ? new TicketRef(Repo: null, 0, match.Groups["key"].Value)
        : new TicketRef(match.Groups["repo"].Success ? match.Groups["repo"].Value : null, int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture), Key: null);
}
