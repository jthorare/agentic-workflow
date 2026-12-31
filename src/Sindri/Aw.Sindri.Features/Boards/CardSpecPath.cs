using System.Text.RegularExpressions;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

/// <summary>The spec of a card: a Markdown file in the repo, named by an evidence link of the card.</summary>
internal static partial class CardSpecPath
{
    /// <summary>The output name that means the card's spec.</summary>
    internal const string Output = "spec";

    // why: a segment starts with no dash and is never '.' or '..'; no colon, so a web address is no path; no leading slash, so it stays in the repo
    [GeneratedRegex(@"^((?!\.{1,2}/)[\p{L}\p{N}_.][\p{L}\p{N}_.-]*/)*[\p{L}\p{N}_.][\p{L}\p{N}_.-]*\.md\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Form { get; }

    internal static bool Safe(string path) => Form.IsMatch(path);

    // why: links are oldest first and can't be taken away, so a newer one replaces a spec. Proofs are evidence too, so a path with 'spec' in it goes first
    internal static string? Linked(BoardCardDetail card)
    {
        List<string> paths = [.. card.Links.Where(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Evidence), StringComparison.OrdinalIgnoreCase)).Select(static l => l.Reference).Where(Safe)];
        return paths.FindLast(static p => p.Contains(Output, StringComparison.OrdinalIgnoreCase)) ?? paths.LastOrDefault();
    }
}
